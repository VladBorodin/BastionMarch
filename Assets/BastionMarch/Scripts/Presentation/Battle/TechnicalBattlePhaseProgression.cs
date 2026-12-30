using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Power;
using FireReason = BastionMarch.Presentation.Battle.TechnicalBattleFireFailureReason;

namespace BastionMarch.Presentation.Battle
{
    public enum TechnicalBattleFireOutcome
    {
        Fired,
        Skipped
    }

    // Disclosed categories only. Never retain a live assessment or a resolved target.
    public enum TechnicalBattleFireFailureReason
    {
        None,
        WeaponNotReady,
        WeaponUnavailable,
        CriticalDamage,
        MagazineNotLoaded,
        InsufficientRounds,
        IncompatibleAmmunition,
        GridInactive,
        InsufficientGridEnergy,
        InsufficientCharge,
        SharedGridShortage,
        SharedChargeShortage,
        EnergySourceUnavailable,
        CapacitorDisconnected,
        CrewUnavailable,
        CrewDisbanded,
        CrewNotDeployed,
        CrewInOtherModule,
        NoCapablePersonnel,
        AimTargetMismatch,
        OutOfRange,
        OutsideSector,
        LaunchUnavailable,
        NoFiringSolution,
        Unspecified
    }

    /// <summary>Immutable outcome of one own confirmed order in the resolved phase.</summary>
    public sealed class TechnicalBattleFireOutcomeState
    {
        public Guid OrderId { get; }
        public Guid SourceParticipantId { get; }
        public Guid ModuleId { get; }
        public string MountKey { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public TechnicalBattleFireOutcome Outcome { get; }
        public TechnicalBattleFireFailureReason FailureReason { get; }

        internal TechnicalBattleFireOutcomeState(BattleFireOrder order, BattleFireReadinessResult failure = null)
        {
            OrderId = order.OrderId;
            SourceParticipantId = order.SourceParticipantId;
            ModuleId = order.Resources.WeaponModuleId;
            MountKey = order.Resources.MountKey;
            TurnNumber = order.TurnNumber;
            ActionPhase = order.ActionPhase;
            Outcome = failure == null ? TechnicalBattleFireOutcome.Fired : TechnicalBattleFireOutcome.Skipped;
            FailureReason = failure == null ? FireReason.None : ProjectFailure(order, failure);
        }

        private static TechnicalBattleFireFailureReason ProjectFailure(BattleFireOrder order,
            BattleFireReadinessResult failure)
        {
            switch (failure.FailureReason)
            {
                case BattleFireReadinessFailureReason.AimTargetMismatch:
                    return FireReason.AimTargetMismatch;
                case BattleFireReadinessFailureReason.CrewNotReady:
                    return failure.CrewFailureReason switch
                    {
                        WeaponActionCrewFailureReason.BrigadeDisbanded => FireReason.CrewDisbanded,
                        WeaponActionCrewFailureReason.BrigadeNotDeployed => FireReason.CrewNotDeployed,
                        WeaponActionCrewFailureReason.BrigadeInOtherModule => FireReason.CrewInOtherModule,
                        WeaponActionCrewFailureReason.InsufficientPersonnel => FireReason.NoCapablePersonnel,
                        _ => FireReason.CrewUnavailable
                    };
                case BattleFireReadinessFailureReason.ResourcesNotReady:
                    return ProjectResourceFailure(failure);
                case BattleFireReadinessFailureReason.SpatialRejected:
                    // Own mount/anchor checks precede target resolution in BattleFireOrderAssessor.
                    var spatial = failure.SpatialFailure?.FailureReason;
                    if (spatial is BattleFireOrderFailureReason.SourceModuleNotFound or BattleFireOrderFailureReason.MountNotFound)
                        return FireReason.WeaponUnavailable;
                    if (spatial is BattleFireOrderFailureReason.WeaponExteriorConnectionUnavailable or
                        BattleFireOrderFailureReason.WeaponLaunchAnchorUnavailable)
                        return FireReason.LaunchUnavailable;
                    // Range, sector and loss of a tracked contact could reveal its true pose or existence.
                    if (order.Target.Kind == BattleAimKind.ParticipantLocalPoint)
                        return FireReason.NoFiringSolution;
                    return spatial switch
                    {
                        BattleFireOrderFailureReason.TargetOutOfRange => FireReason.OutOfRange,
                        BattleFireOrderFailureReason.TargetOutsideAimSector => FireReason.OutsideSector,
                        BattleFireOrderFailureReason.WeaponPathObstructed or
                        BattleFireOrderFailureReason.WeaponPathUnsupported or
                        BattleFireOrderFailureReason.WeaponPathGeometryInvalid => FireReason.LaunchUnavailable,
                        _ => FireReason.NoFiringSolution
                    };
                default:
                    return FireReason.Unspecified;
            }
        }

        private static TechnicalBattleFireFailureReason ProjectResourceFailure(BattleFireReadinessResult failure)
        {
            // Collective failures are attached to the rejected order by the coordinator.
            // There need not be an individual ResourceFailure in this case.
            if (failure.ResourceBatchFailureReason == WeaponActionResourceBatchFailureReason.DirectGridBatchRejected &&
                failure.DirectGridFailureReason == WeaponDirectGridAllocationFailureReason.InsufficientEnergy)
                return FireReason.SharedGridShortage;
            if (failure.ResourceBatchFailureReason == WeaponActionResourceBatchFailureReason.ResourceBatchRejected &&
                failure.ResourceSpendFailureReason == CombatResourceBatchFailureReason.InsufficientEnergy)
                return FireReason.SharedChargeShortage;

            var resource = failure.ResourceFailure;
            if (resource?.DirectGridFailureReason == WeaponDirectGridAllocationFailureReason.GridNotActive)
                return FireReason.GridInactive;
            if (resource?.DirectGridFailureReason == WeaponDirectGridAllocationFailureReason.InsufficientEnergy)
                return FireReason.InsufficientGridEnergy;
            if (resource?.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.InsufficientEnergy)
                return FireReason.InsufficientCharge;
            if (resource?.CapacitorFailureReason == WeaponCapacitorAllocationFailureReason.SharedConnectionBroken)
                return FireReason.CapacitorDisconnected;
            if (resource?.CapacitorFailureReason is WeaponCapacitorAllocationFailureReason.SourceModuleMissing or
                WeaponCapacitorAllocationFailureReason.SourceModuleUnavailable)
                return FireReason.EnergySourceUnavailable;
            return resource?.ResourceFailureReason switch
            {
                WeaponResourceReadinessFailureReason.WeaponNotReady => FireReason.WeaponNotReady,
                WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage => FireReason.CriticalDamage,
                WeaponResourceReadinessFailureReason.WeaponModuleUnavailable or
                WeaponResourceReadinessFailureReason.WeaponModuleMissing or
                WeaponResourceReadinessFailureReason.MountMissing => FireReason.WeaponUnavailable,
                WeaponResourceReadinessFailureReason.MagazineNotLoaded => FireReason.MagazineNotLoaded,
                WeaponResourceReadinessFailureReason.InsufficientRounds => FireReason.InsufficientRounds,
                WeaponResourceReadinessFailureReason.AmmunitionDeliveryModeMismatch => FireReason.IncompatibleAmmunition,
                _ => FireReason.Unspecified
            };
        }
    }

    internal sealed class TechnicalBattlePhaseProgression
    {
        private readonly BattleTurnCoordinator _coordinator;
        private readonly Guid _ownParticipantId;
        private readonly bool _discloseDeliveries;
        private readonly List<TechnicalBattleFireOutcomeState> _outcomes = new();
        private readonly Dictionary<Guid, TechnicalBattleWeaponWorkResult> _workResults = new();

        internal IReadOnlyDictionary<Guid, TechnicalBattleWeaponWorkResult> WorkResults => _workResults;

        // The last observed step survives planning, including a change of turn.
        // It is replaced only by the next successfully resolved common phase.
        internal TechnicalBattleDeliveryFrame LastDelivery { get; private set; }
        internal IReadOnlyList<TechnicalBattleDeliveryContact> ContactHistory { get; private set; }
            = Array.Empty<TechnicalBattleDeliveryContact>();

        internal TechnicalBattlePhaseProgression(BattleTurnCoordinator coordinator, Guid ownParticipantId,
            bool discloseDeliveries = false)
        {
            _coordinator = coordinator;
            _ownParticipantId = ownParticipantId;
            _discloseDeliveries = discloseDeliveries;
        }

        internal IReadOnlyList<TechnicalBattleFireOutcomeState> Capture() =>
            Array.AsReadOnly(_outcomes.ToArray());

        internal TechnicalBattlePlanningFailure Advance(BattleTimeSnapshot time,
            IReadOnlyList<TechnicalBattleWeaponWorkState> work)
        {
            if (_coordinator.ConfirmedFirePlan == null)
                return TechnicalBattlePlanningFailure.CoordinatorRejected;
            var entries = _coordinator.ConfirmedFirePlan
                .Where(item => item.Order.ActionPhase == time.CurrentActionPhase).ToArray();
            var budgets = new Dictionary<Guid, PhaseGridEnergyBudget>();
            // The coordinator owns canonical budget creation and reuses it
            // during phase execution, even for an ammunition-only source.
            foreach (var sourceId in entries.Select(item => item.Order.SourceParticipantId).Distinct())
            {
                if (!_coordinator.TryOpenPhaseGridEnergyBudget(time, sourceId, out var budget))
                    return TechnicalBattlePlanningFailure.CoordinatorRejected;
                budgets.Add(sourceId, budget);
            }
            var sources = _coordinator.CreateConfirmedFireSources(time, budgets);
            var result = _coordinator.TryResolveSpatialPhaseWithFire(time, Array.Empty<BattleMoveRequest>(),
                Array.Empty<BattleParticipant>(), Array.Empty<Guid>(), Array.Empty<BattleBrigadeTransferRequest>(),
                Array.Empty<BattleExternalEncounterRequest>(), sources);
            if (!result.IsSuccess)
                return TechnicalBattlePlanningFailure.CoordinatorRejected;

            if (_discloseDeliveries)
            {
                LastDelivery = TechnicalBattleDeliveryFrame.FromOpenRange(time, result, _ownParticipantId);
                // Publish once, after acceptance. Previously captured snapshots
                // retain the exact prefix they were originally allowed to read.
                if (LastDelivery != null && LastDelivery.Contacts.Count > 0)
                    ContactHistory = Array.AsReadOnly(ContactHistory.Concat(LastDelivery.Contacts).ToArray());
            }
            RecordWeaponWork(time, work);
            var fired = result.FireExecutions.Select(item => item.OrderId).ToHashSet();
            var skipped = (result.FireAssessment?.FailedOrders ?? Array.Empty<BattleFireReadinessResult>())
                .Where(item => item.FailedOrderId.HasValue).ToDictionary(item => item.FailedOrderId.Value);
            foreach (var entry in entries.Where(item => item.Order.SourceParticipantId == _ownParticipantId))
            {
                if (fired.Contains(entry.Order.OrderId))
                    _outcomes.Add(new TechnicalBattleFireOutcomeState(entry.Order));
                else if (skipped.TryGetValue(entry.Order.OrderId, out var failure))
                    _outcomes.Add(new TechnicalBattleFireOutcomeState(entry.Order, failure));
            }
            return TechnicalBattlePlanningFailure.None;
        }

        private void RecordWeaponWork(BattleTimeSnapshot time, IReadOnlyList<TechnicalBattleWeaponWorkState> work)
        {
            // The local journal is replaced on the next phase. Only copy results for
            // own confirmed weapon reservations from the boundary we just resolved.
            if (work.Count == 0 || !_coordinator.TryGetLocalSession(_ownParticipantId, out var session))
                return;
            var phase = session.LastPhaseResult;
            if (phase == null || phase.TurnNumber != time.TurnNumber || phase.ActionPhase != time.CurrentActionPhase)
                return;

            var ids = work.Where(item => item.SourceParticipantId == _ownParticipantId &&
                item.ActionPhase == phase.ActionPhase).Select(item => item.OrderId).ToHashSet();
            foreach (var entry in phase.OrderEntries)
                if (ids.Contains(entry.OrderId))
                    _workResults.Add(entry.OrderId, new TechnicalBattleWeaponWorkResult(phase, entry));
        }

        internal void BeginNextTurn(BattleTimeSnapshot time)
        {
            _coordinator.BeginNextTurn(time);
            _outcomes.Clear();
            _workResults.Clear();
        }
    }
}
