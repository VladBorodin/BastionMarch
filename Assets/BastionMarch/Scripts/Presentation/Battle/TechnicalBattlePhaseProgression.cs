using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Presentation.Battle
{
    public enum TechnicalBattleFireOutcome
    {
        Fired,
        Skipped
    }

    /// <summary>Only the result of an own confirmed order. No authoritative
    /// location, travel, impact, target state or failure details are disclosed.</summary>
    public sealed class TechnicalBattleFireOutcomeState
    {
        public Guid OrderId { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public TechnicalBattleFireOutcome Outcome { get; }

        internal TechnicalBattleFireOutcomeState(BattleFireOrder order, TechnicalBattleFireOutcome outcome)
        {
            OrderId = order.OrderId;
            TurnNumber = order.TurnNumber;
            ActionPhase = order.ActionPhase;
            Outcome = outcome;
        }
    }

    internal sealed class TechnicalBattlePhaseProgression
    {
        private readonly BattleTurnCoordinator _coordinator;
        private readonly Guid _ownParticipantId;
        private readonly List<TechnicalBattleFireOutcomeState> _outcomes = new();

        internal TechnicalBattlePhaseProgression(BattleTurnCoordinator coordinator, Guid ownParticipantId)
        {
            _coordinator = coordinator;
            _ownParticipantId = ownParticipantId;
        }

        internal IReadOnlyList<TechnicalBattleFireOutcomeState> Capture() =>
            Array.AsReadOnly(_outcomes.ToArray());

        internal TechnicalBattlePlanningFailure Advance(BattleTimeSnapshot time)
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

            var fired = result.FireExecutions.Select(item => item.OrderId).ToHashSet();
            var skipped = (result.FireAssessment?.FailedOrders ?? Array.Empty<BattleFireReadinessResult>())
                .Where(item => item.FailedOrderId.HasValue).Select(item => item.FailedOrderId.Value).ToHashSet();
            foreach (var entry in entries.Where(item => item.Order.SourceParticipantId == _ownParticipantId))
            {
                if (fired.Contains(entry.Order.OrderId))
                    _outcomes.Add(new TechnicalBattleFireOutcomeState(entry.Order, TechnicalBattleFireOutcome.Fired));
                else if (skipped.Contains(entry.Order.OrderId))
                    _outcomes.Add(new TechnicalBattleFireOutcomeState(entry.Order, TechnicalBattleFireOutcome.Skipped));
            }
            return TechnicalBattlePlanningFailure.None;
        }

        internal void BeginNextTurn(BattleTimeSnapshot time)
        {
            _coordinator.BeginNextTurn(time);
            _outcomes.Clear();
        }
    }
}
