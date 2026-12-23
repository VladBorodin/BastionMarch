using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;

namespace BastionMarch.Simulation.Turns
{
    // One session owns the plans and their scheduled-order identities.
    // The existing phase resolver remains the only movement authority.
    internal sealed class SessionLadderRouteSchedule
    {
        private readonly Dictionary<Guid, BrigadeLadderRoutePlan> _plans = new();
        private readonly Dictionary<Guid, MoveBrigadeOnLadderOrder> _scheduledMoves = new();

        internal IReadOnlyList<BrigadeLadderRoutePlan> RoutePlans =>
            _plans.Values.OrderBy(plan => plan.BrigadeId).ToArray();

        internal bool TryGetRoutePlan(Guid brigadeId, out BrigadeLadderRoutePlan plan) =>
            _plans.TryGetValue(brigadeId, out plan);

        internal bool HasActiveRoute(Guid brigadeId) =>
            TryGetRoutePlan(brigadeId, out var plan) && plan.IsActive;

        internal bool TryPlan(Bastion bastion, TurnCycle cycle, TurnPlanDraft draft,
            Guid brigadeId, Guid shaftModuleId, CargoShaftSide side,
            BrigadeTraversalPosition target, int startActionPhase,
            out CargoShaftLadderPhaseRoute route, out int scheduledPhaseCount)
        {
            route = null;
            scheduledPhaseCount = 0;
            if (cycle.Stage != TurnStage.Planning || startActionPhase < 1 ||
                startActionPhase > cycle.ActionPhaseCount ||
                !cycle.ActiveBrigades.Any(item => item.BrigadeId == brigadeId) ||
                !bastion.TryGetBrigade(brigadeId, out var brigade) || brigade.IsDisbanded ||
                !bastion.TryGetBrigadeTraversalPosition(brigadeId, out var source) ||
                HasActiveRoute(brigadeId) ||
                draft.Orders.OfType<IBrigadeScopedOrder>().Any(order => order.BrigadeId == brigadeId) ||
                draft.PhaseReservations.Any(item => item.BrigadeId == brigadeId))
                return false;

            if (!CargoShaftLadderPhaseRouter.TryFind(bastion, shaftModuleId, side, source, target,
                    out var candidate) || candidate.PhaseCount == 0)
                return false;

            var plan = new BrigadeLadderRoutePlan(brigadeId, candidate);
            if (!TryScheduleSteps(bastion, cycle, draft, plan, startActionPhase, out scheduledPhaseCount))
                return false;

            _plans[brigadeId] = plan;
            route = candidate;
            return true;
        }

        internal bool TryCancel(TurnCycle cycle, TurnPlanDraft draft, Guid brigadeId)
        {
            if (cycle.Stage != TurnStage.Planning || !TryGetRoutePlan(brigadeId, out var plan) || !plan.IsActive)
                return false;

            var orders = _scheduledMoves.Values.Where(order => order.BrigadeId == brigadeId).ToArray();
            if (orders.Length == 0 || !draft.TryRemoveExactOrdersWithReservations(orders))
                return false;

            foreach (var order in orders)
                _scheduledMoves.Remove(order.OrderId);

            if (!plan.TryCancel())
                throw new InvalidOperationException("Cancelled ladder plan was not active.");
            return true;
        }

        internal void ValidatePreparedRouteProgress(PhaseResolutionResult result, ConfirmedTurnPlan confirmedPlan)
        {
            foreach (var entry in result.OrderEntries)
            {
                if (!_scheduledMoves.TryGetValue(entry.OrderId, out var move))
                    continue;

                if (!confirmedPlan.Orders.Any(order => ReferenceEquals(order, move)) ||
                    !_plans.TryGetValue(move.BrigadeId, out var plan))
                    throw new InvalidOperationException("Prepared ladder move does not match its confirmed plan.");

                if (entry.WasCommitted && entry.OutcomeKind == OrderExecutionOutcomeKind.Completed &&
                    (!plan.IsActive || !ReferenceEquals(plan.NextStep, move.Step)))
                    throw new InvalidOperationException("Prepared ladder move does not match route progress.");
            }
        }

        internal void ReflectCompletedPhase(Bastion bastion, PhaseResolutionResult result)
        {
            foreach (var entry in result.OrderEntries)
            {
                if (!_scheduledMoves.TryGetValue(entry.OrderId, out var move))
                    continue;

                var plan = _plans[move.BrigadeId];
                if (!entry.WasCommitted || entry.OutcomeKind != OrderExecutionOutcomeKind.Completed)
                {
                    if (plan.IsActive)
                        plan.TryMarkBlocked();
                    continue;
                }

                if (!bastion.TryGetBrigadeTraversalPosition(move.BrigadeId, out var actual) ||
                    !actual.Equals(move.Step.To) || !plan.TryAdvance(move.Step))
                    throw new InvalidOperationException("Committed ladder move does not match actual position or route progress.");
            }
        }

        internal void ScheduleNextTurn(Bastion bastion, TurnCycle cycle, TurnPlanDraft draft)
        {
            _scheduledMoves.Clear();

            foreach (var plan in _plans.Values.Where(item => item.IsActive).OrderBy(item => item.BrigadeId).ToArray())
            {
                if (!TryScheduleSteps(bastion, cycle, draft, plan, 1, out _))
                    plan.TryMarkBlocked();
            }
        }

        private bool TryScheduleSteps(Bastion bastion, TurnCycle cycle, TurnPlanDraft draft,
            BrigadeLadderRoutePlan plan, int firstActionPhase, out int scheduledPhaseCount)
        {
            scheduledPhaseCount = 0;
            if (!plan.IsActive || cycle.Stage != TurnStage.Planning ||
                firstActionPhase < 1 || firstActionPhase > cycle.ActionPhaseCount ||
                !cycle.ActiveBrigades.Any(item => item.BrigadeId == plan.BrigadeId) ||
                !bastion.TryGetBrigadeTraversalPosition(plan.BrigadeId, out var actual) ||
                !actual.Equals(plan.CurrentPosition) ||
                !bastion.AssessCargoShaftLadderMove(plan.BrigadeId, plan.NextStep).IsAllowed ||
                draft.Orders.OfType<IBrigadeScopedOrder>().Any(order => order.BrigadeId == plan.BrigadeId) ||
                draft.PhaseReservations.Any(item => item.BrigadeId == plan.BrigadeId))
                return false;

            int count = Math.Min(plan.RemainingStepCount, cycle.ActionPhaseCount - firstActionPhase + 1);
            var registrations = new List<(ITurnOrder Order, PhaseReservation Reservation)>();
            for (int i = 0; i < count; i++)
            {
                var step = plan.Route.Steps[plan.CompletedStepCount + i];
                var order = new MoveBrigadeOnLadderOrder(Guid.NewGuid(), plan.BrigadeId, step);
                registrations.Add((order, new PhaseReservation(order.OrderId, firstActionPhase + i, plan.BrigadeId)));
            }

            // Do not publish a progress plan or individual order identities
            // until the complete current-turn reservation batch succeeds.
            if (!draft.TryAddOrdersWithReservations(registrations))
                return false;
            foreach (var registration in registrations)
            {
                var order = (MoveBrigadeOnLadderOrder)registration.Order;
                _scheduledMoves.Add(order.OrderId, order);
            }

            scheduledPhaseCount = count;
            return true;
        }
    }
}
