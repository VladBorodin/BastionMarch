using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Presentation.Battle
{
    public enum TechnicalBattlePlanningFailure
    {
        None,
        StaleSnapshot,
        NotPlanning,
        InvalidPhase,
        AimUnavailable,
        SourceUnavailable,
        CrewAssignmentMismatch,
        ResourceConfigurationUnavailable,
        DuplicateMount,
        DuplicateBrigade,
        OrderNotFound,
        CoordinatorRejected
    }

    /// <summary>One own, explicitly queued intention. No live mapping or
    /// authoritative target resolution is exposed to presentation.</summary>
    public sealed class TechnicalBattlePlannedFireState
    {
        public Guid OrderId { get; }
        public Guid SourceParticipantId { get; }
        public Guid ModuleId { get; }
        public string MountKey { get; }
        public Guid? BrigadeId { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public BattleAimTarget Target { get; }
        // For configured sockets the coordinator ignores this legacy parameter.
        public BattlePosition LocalLaunchPoint { get; }

        internal TechnicalBattlePlannedFireState(BattleFireOrder order)
        {
            OrderId = order.OrderId;
            SourceParticipantId = order.SourceParticipantId;
            ModuleId = order.Resources.WeaponModuleId;
            MountKey = order.Resources.MountKey;
            BrigadeId = order.Resources.BrigadeId;
            TurnNumber = order.TurnNumber;
            ActionPhase = order.ActionPhase;
            Target = order.Target;
            LocalLaunchPoint = order.LocalLaunchPoint;
        }
    }

    /// <summary>Trusted technical scenario adapter. Owns only the editable
    /// fire intentions and one explicit source layout. The coordinator is
    /// the sole authority for confirming the combined local/fire plan.</summary>
    internal sealed class TechnicalBattleFirePlanning
    {
        private readonly BattleTurnCoordinator _coordinator;
        private readonly BastionBattleGridMapping _mapping;
        private readonly Guid _sideId;
        private readonly List<BattleFirePlanEntry> _pending = new();

        internal TechnicalBattleFirePlanning(BattleTurnCoordinator coordinator,
            BastionBattleGridMapping mapping, Guid sideId)
        {
            _coordinator = coordinator;
            _mapping = mapping;
            _sideId = sideId;
        }

        internal IReadOnlyList<TechnicalBattlePlannedFireState> Capture(bool confirmed)
        {
            IEnumerable<BattleFirePlanEntry> entries = confirmed ? _coordinator.ConfirmedFirePlan : _pending;
            return Array.AsReadOnly(entries.Where(entry => entry.Mapping.Participant.SideId == _sideId &&
                    entry.Order.SourceParticipantId == _mapping.Participant.Id)
                .OrderBy(entry => entry.Order.ActionPhase).ThenBy(entry => entry.Order.OrderId)
                .Select(entry => new TechnicalBattlePlannedFireState(entry.Order)).ToArray());
        }

        internal TechnicalBattlePlanningFailure Queue(TechnicalBattleScenarioSnapshot snapshot,
            TechnicalBattleAimDraft draft, int actionPhase, Guid? brigadeId)
        {
            if (actionPhase <= 0 || actionPhase > snapshot.Owned.Phase.ActionPhaseCount)
                return TechnicalBattlePlanningFailure.InvalidPhase;
            if (draft == null)
                return TechnicalBattlePlanningFailure.AimUnavailable;
            if (draft.SourceParticipantId != _mapping.Participant.Id ||
                !snapshot.Owned.TryGetBastion(draft.SourceParticipantId, out var own) ||
                own.SideId != _sideId ||
                !own.WeaponRoster.TryGetWeapon(draft.WeaponModuleId, draft.MountKey, out var weapon))
                return TechnicalBattlePlanningFailure.SourceUnavailable;

            var spatial = TechnicalBattleWeaponSpatialAssessment.Assess(snapshot, own.ParticipantId, weapon, draft);
            if (spatial == null || spatial.Status == TechnicalBattleSpatialStatus.AimUnavailable)
                return TechnicalBattlePlanningFailure.AimUnavailable;
            if (spatial.Status != TechnicalBattleSpatialStatus.Estimated)
                return TechnicalBattlePlanningFailure.SourceUnavailable;

            // Explicit assignment only. Deployment, work capability, existing
            // local reservations and readiness are not guessed here.
            if ((weapon.RequiredGunners > 0) != brigadeId.HasValue ||
                (brigadeId.HasValue && !own.Bastion.Brigades.Any(item => item.BrigadeId == brigadeId.Value)))
                return TechnicalBattlePlanningFailure.CrewAssignmentMismatch;

            // This bridge uses the default action resource request. It does
            // not invent shared capacitor links or a different ammunition load.
            if (weapon.EnergySupplyMode == WeaponEnergySupplyMode.SharedAccumulator ||
                (!weapon.HasMagazine && weapon.EnergyPerShot <= 0))
                return TechnicalBattlePlanningFailure.ResourceConfigurationUnavailable;
            if (_pending.Any(entry => entry.Order.ActionPhase == actionPhase &&
                entry.Order.Resources.WeaponModuleId == weapon.ModuleId &&
                string.Equals(entry.Order.Resources.MountKey, weapon.MountKey, StringComparison.Ordinal)))
                return TechnicalBattlePlanningFailure.DuplicateMount;
            if (brigadeId.HasValue && _pending.Any(entry => entry.Order.ActionPhase == actionPhase &&
                entry.Order.Resources.BrigadeId == brigadeId))
                return TechnicalBattlePlanningFailure.DuplicateBrigade;

            // Nominal range/sector, ammo amount and mount stage are forecasts
            // at capture, not a veto on a future action. The actual preflight
            // will validate them against the authoritative phase.
            var resources = new WeaponActionResourceRequest(Guid.NewGuid(), weapon.ModuleId,
                weapon.MountKey, brigadeId: brigadeId);
            var order = new BattleFireOrder(own.ParticipantId, resources, draft.Target,
                snapshot.Owned.Phase.TurnNumber, actionPhase, spatial.LegacyLocalLaunchPoint.GetValueOrDefault());
            // Use the same mapping instance for every order of this source.
            _pending.Add(new BattleFirePlanEntry(_mapping, order));
            return TechnicalBattlePlanningFailure.None;
        }

        internal TechnicalBattlePlanningFailure Cancel(Guid orderId)
        {
            int index = _pending.FindIndex(entry => entry.Order.OrderId == orderId);
            if (index < 0)
                return TechnicalBattlePlanningFailure.OrderNotFound;
            _pending.RemoveAt(index);
            return TechnicalBattlePlanningFailure.None;
        }

        internal TechnicalBattlePlanningFailure Confirm(BattleTimeSnapshot time)
        {
            // Do not publish a rejected target's authoritative location,
            // failed enemy participant id, or any other hidden detail.
            if (!_coordinator.TryConfirmPlanningWithFire(time, _pending, out _, out _))
                return TechnicalBattlePlanningFailure.CoordinatorRejected;
            _pending.Clear();
            return TechnicalBattlePlanningFailure.None;
        }
    }
}
