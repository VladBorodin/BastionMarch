using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;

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
        CoordinatorRejected,
        WrongStage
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

    public enum TechnicalBattleWeaponWorkKind
    {
        Preparation,
        Reload
    }

    /// <summary>One resolved work step. A committed step need not finish the mount's cycle.</summary>
    public sealed class TechnicalBattleWeaponWorkResult
    {
        public Guid OrderId { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public bool WasCommitted { get; }
        public WeaponMountPreparationFailureReason? PreparationFailureReason { get; }
        public WeaponMountReloadFailureReason? ReloadFailureReason { get; }
        public OrderPhaseAssessmentFailureReason AssessmentFailureReason { get; }

        internal TechnicalBattleWeaponWorkResult(PhaseResolutionResult phase, OrderPhaseJournalEntry entry)
        {
            OrderId = entry.OrderId;
            TurnNumber = phase.TurnNumber;
            ActionPhase = phase.ActionPhase;
            WasCommitted = entry.WasCommitted;
            PreparationFailureReason = entry.WeaponPreparationFailureReason;
            ReloadFailureReason = entry.WeaponReloadFailureReason;
            AssessmentFailureReason = entry.AssessmentFailureReason;
        }
    }

    /// <summary>Own one-phase reservation. Result remains null until its phase resolves.</summary>
    public sealed class TechnicalBattleWeaponWorkState
    {
        public Guid OrderId { get; }
        public Guid SourceParticipantId { get; }
        public Guid ModuleId { get; }
        public string MountKey { get; }
        public Guid BrigadeId { get; }
        public int ActionPhase { get; }
        public TechnicalBattleWeaponWorkKind Kind { get; }
        public BattleAimTarget Target { get; }
        public TechnicalBattleWeaponWorkResult Result { get; }

        internal TechnicalBattleWeaponWorkState(Guid sourceParticipantId, ITurnOrder order, PhaseReservation reservation,
            TechnicalBattleWeaponWorkResult result)
        {
            Result = result;
            OrderId = order.OrderId;
            SourceParticipantId = sourceParticipantId;
            BrigadeId = reservation.BrigadeId;
            ActionPhase = reservation.ActionPhase;
            if (order is PrepareWeaponMountOrder prepare)
            {
                Kind = TechnicalBattleWeaponWorkKind.Preparation;
                ModuleId = prepare.ModuleId;
                MountKey = prepare.MountKey;
                Target = prepare.Target;
            }
            else if (order is ReloadWeaponMountOrder reload)
            {
                Kind = TechnicalBattleWeaponWorkKind.Reload;
                ModuleId = reload.ModuleId;
                MountKey = reload.MountKey;
            }
            else
                throw new ArgumentException("Expected a weapon-work order.", nameof(order));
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

        internal IReadOnlyList<TechnicalBattleWeaponWorkState> CaptureWork(
            IReadOnlyDictionary<Guid, TechnicalBattleWeaponWorkResult> results)
        {
            if (!_coordinator.TryGetLocalSession(_mapping.Participant.Id, out var session))
                return Array.AsReadOnly(Array.Empty<TechnicalBattleWeaponWorkState>());
            bool planning = session.Cycle.Stage == TurnStage.Planning;
            var orders = planning ? session.Draft.Orders : session.ConfirmedPlan?.Orders;
            var reservations = planning ? session.Draft.PhaseReservations : session.ConfirmedPlan?.PhaseReservations;
            if (orders == null || reservations == null)
                return Array.AsReadOnly(Array.Empty<TechnicalBattleWeaponWorkState>());
            var work = orders.Where(item => item is PrepareWeaponMountOrder || item is ReloadWeaponMountOrder)
                .ToDictionary(item => item.OrderId);
            return Array.AsReadOnly(reservations.Where(item => work.ContainsKey(item.OrderId))
                .Select(item =>
                {
                    results.TryGetValue(item.OrderId, out var result);
                    return new TechnicalBattleWeaponWorkState(_mapping.Participant.Id, work[item.OrderId], item, result);
                })
                .OrderBy(item => item.ActionPhase).ThenBy(item => item.OrderId).ToArray());
        }

        private TechnicalBattlePlanningFailure ValidateMount(TechnicalBattleScenarioSnapshot snapshot,
            Guid sourceId, Guid moduleId, string mountKey, int actionPhase,
            out OwnedBattleBastionState own, out OwnedWeaponPresentationState weapon)
        {
            own = null;
            weapon = null;
            if (actionPhase <= 0 || actionPhase > snapshot.Owned.Phase.ActionPhaseCount)
                return TechnicalBattlePlanningFailure.InvalidPhase;
            if (sourceId != _mapping.Participant.Id ||
                !snapshot.Owned.TryGetBastion(sourceId, out own) || own.SideId != _sideId ||
                !own.WeaponRoster.TryGetWeapon(moduleId, mountKey, out weapon))
                return TechnicalBattlePlanningFailure.SourceUnavailable;
            return TechnicalBattlePlanningFailure.None;
        }

        private static bool SameMount(Guid moduleId, string mountKey, OwnedWeaponPresentationState weapon) =>
            moduleId == weapon.ModuleId && string.Equals(mountKey, weapon.MountKey, StringComparison.Ordinal);

        private TechnicalBattlePlanningFailure CheckConflicts(TechnicalBattleScenarioSnapshot snapshot,
            OwnedBattleBastionState own, OwnedWeaponPresentationState weapon, int actionPhase, Guid? brigadeId)
        {
            if (_pending.Any(entry => entry.Order.ActionPhase == actionPhase &&
                    SameMount(entry.Order.Resources.WeaponModuleId, entry.Order.Resources.MountKey, weapon)) ||
                snapshot.OwnWeaponWork.Any(work => work.ActionPhase == actionPhase &&
                    SameMount(work.ModuleId, work.MountKey, weapon)))
                return TechnicalBattlePlanningFailure.DuplicateMount;
            if (brigadeId.HasValue && (_pending.Any(entry => entry.Order.ActionPhase == actionPhase &&
                    entry.Order.Resources.BrigadeId == brigadeId) ||
                own.BrigadeTasks.Tasks.Any(item => item.BrigadeId == brigadeId.Value &&
                    item.ScheduledActions.Any(action => action.ReservedPhases.Contains(actionPhase)))))
                return TechnicalBattlePlanningFailure.DuplicateBrigade;
            return TechnicalBattlePlanningFailure.None;
        }

        internal TechnicalBattlePlanningFailure QueuePreparation(TechnicalBattleScenarioSnapshot snapshot,
            TechnicalBattleAimDraft draft, int actionPhase, Guid brigadeId)
        {
            if (draft == null)
                return TechnicalBattlePlanningFailure.AimUnavailable;
            var check = ValidateMount(snapshot, draft.SourceParticipantId, draft.WeaponModuleId, draft.MountKey,
                actionPhase, out var own, out var weapon);
            if (check != TechnicalBattlePlanningFailure.None)
                return check;
            var readiness = TechnicalBattleWeaponReadinessState.Assess(snapshot.Owned, own.ParticipantId,
                snapshot.Intel, weapon, draft);
            if (readiness == null || (readiness.Aim != TechnicalBattleAimCheck.Compatible &&
                readiness.Aim != TechnicalBattleAimCheck.NeedsPreparation))
                return TechnicalBattlePlanningFailure.AimUnavailable;

            return QueueWork(snapshot, own, weapon, actionPhase, brigadeId, draft.Target, reload: false);
        }

        internal TechnicalBattlePlanningFailure QueueReload(TechnicalBattleScenarioSnapshot snapshot,
            Guid sourceId, Guid moduleId, string mountKey, int actionPhase, Guid brigadeId)
        {
            var check = ValidateMount(snapshot, sourceId, moduleId, mountKey, actionPhase, out var own, out var weapon);
            return check != TechnicalBattlePlanningFailure.None ? check :
                QueueWork(snapshot, own, weapon, actionPhase, brigadeId, null, reload: true);
        }

        private TechnicalBattlePlanningFailure QueueWork(TechnicalBattleScenarioSnapshot snapshot,
            OwnedBattleBastionState own, OwnedWeaponPresentationState weapon, int actionPhase,
            Guid brigadeId, BattleAimTarget target, bool reload)
        {
            if (!own.Bastion.Brigades.Any(item => item.BrigadeId == brigadeId))
                return TechnicalBattlePlanningFailure.CrewAssignmentMismatch;
            var check = CheckConflicts(snapshot, own, weapon, actionPhase, brigadeId);
            if (check != TechnicalBattlePlanningFailure.None)
                return check;
            if (!_coordinator.TryGetLocalSession(own.ParticipantId, out var session))
                return TechnicalBattlePlanningFailure.SourceUnavailable;

            bool registered = reload
                ? session.TryPlanWeaponReload(brigadeId, weapon.ModuleId, weapon.MountKey, actionPhase).IsSuccess
                : session.TryPlanWeaponPreparation(brigadeId, weapon.ModuleId, weapon.MountKey, actionPhase, target).IsSuccess;
            return registered ? TechnicalBattlePlanningFailure.None : TechnicalBattlePlanningFailure.CoordinatorRejected;
        }

        internal TechnicalBattlePlanningFailure CancelWork(Guid orderId) =>
            _coordinator.TryGetLocalSession(_mapping.Participant.Id, out var session) && session.TryCancelWeaponWork(orderId)
                ? TechnicalBattlePlanningFailure.None : TechnicalBattlePlanningFailure.OrderNotFound;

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
            var conflict = CheckConflicts(snapshot, own, weapon, actionPhase, brigadeId);
            if (conflict != TechnicalBattlePlanningFailure.None)
                return conflict;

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
