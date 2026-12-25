using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;

namespace BastionMarch.Simulation.Turns
{
    // One schedule owns both directed ladder and mixed traversal plans.
    // All steps execute through the existing phase resolver and order types.
    internal sealed class SessionLadderRouteSchedule
    {
        private readonly Dictionary<Guid, BrigadeTraversalRoutePlan> _plans = new();
        private readonly Dictionary<Guid, BrigadeLadderRoutePlan> _ladderViews = new();
        private readonly Dictionary<Guid, (ITurnOrder Order, Guid BrigadeId, BrigadeTraversalRouteStep Step)>
            _scheduledMoves = new();

        internal IReadOnlyList<BrigadeLadderRoutePlan> RoutePlans =>
            _ladderViews.Values.OrderBy(plan => plan.BrigadeId).ToArray();

        internal IReadOnlyList<BrigadeTraversalRoutePlan> TraversalRoutePlans =>
            _plans.Values.OrderBy(plan => plan.BrigadeId).ToArray();

        internal bool TryGetRoutePlan(Guid brigadeId, out BrigadeLadderRoutePlan plan) =>
            _ladderViews.TryGetValue(brigadeId, out plan);

        internal bool TryGetTraversalRoutePlan(Guid brigadeId, out BrigadeTraversalRoutePlan plan) =>
            _plans.TryGetValue(brigadeId, out plan);

        internal bool HasActiveRoute(Guid brigadeId) =>
            TryGetTraversalRoutePlan(brigadeId, out var plan) && plan.IsActive;

        internal bool TryPlan(Bastion bastion, TurnCycle cycle, TurnPlanDraft draft,
            Guid brigadeId, Guid shaftModuleId, CargoShaftSide side,
            BrigadeTraversalPosition target, int startActionPhase,
            out CargoShaftLadderPhaseRoute route, out int scheduledPhaseCount)
        {
            route = null;
            scheduledPhaseCount = 0;
            if (!CanStart(bastion, cycle, draft, brigadeId, startActionPhase, out var source) ||
                !CargoShaftLadderPhaseRouter.TryFind(bastion, shaftModuleId, side, source, target,
                    out var candidate) || candidate.PhaseCount == 0)
                return false;

            var view = new BrigadeLadderRoutePlan(brigadeId, candidate);
            if (!TryScheduleSteps(bastion, cycle, draft, view.TraversalPlan, startActionPhase, out scheduledPhaseCount))
                return false;

            _plans[brigadeId] = view.TraversalPlan;
            _ladderViews[brigadeId] = view;
            route = candidate;
            return true;
        }

        internal bool TryPlanTraversal(Bastion bastion, TurnCycle cycle, TurnPlanDraft draft,
            Guid brigadeId, BrigadeTraversalRoute candidate, int startActionPhase, out BrigadeTraversalRoutePlan plan)
        {
            plan = null;
            if (candidate == null || candidate.PhaseCount == 0 ||
                !CanStart(bastion, cycle, draft, brigadeId, startActionPhase, out var source) ||
                !source.Equals(candidate.Source))
                return false;

            var proposed = new BrigadeTraversalRoutePlan(brigadeId, candidate);
            if (!TryScheduleSteps(bastion, cycle, draft, proposed, startActionPhase, out _))
                return false;

            _plans[brigadeId] = proposed;
            _ladderViews.Remove(brigadeId);
            plan = proposed;
            return true;
        }

        private bool CanStart(Bastion bastion, TurnCycle cycle, TurnPlanDraft draft,
            Guid brigadeId, int startActionPhase, out BrigadeTraversalPosition source)
        {
            source = default;
            return cycle.Stage == TurnStage.Planning && startActionPhase >= 1 &&
                startActionPhase <= cycle.ActionPhaseCount &&
                cycle.ActiveBrigades.Any(item => item.BrigadeId == brigadeId) &&
                bastion.TryGetBrigade(brigadeId, out var brigade) && !brigade.IsDisbanded &&
                bastion.TryGetBrigadeTraversalPosition(brigadeId, out source) &&
                !HasActiveRoute(brigadeId) &&
                !draft.Orders.OfType<IBrigadeScopedOrder>().Any(order => order.BrigadeId == brigadeId) &&
                !draft.PhaseReservations.Any(item => item.BrigadeId == brigadeId);
        }

        internal bool TryCancel(TurnCycle cycle, TurnPlanDraft draft, Guid brigadeId)
        {
            if (cycle.Stage != TurnStage.Planning ||
                !TryGetTraversalRoutePlan(brigadeId, out var plan) || !plan.IsActive)
                return false;

            var orders = _scheduledMoves.Values.Where(item => item.BrigadeId == brigadeId)
                .Select(item => item.Order).ToArray();
            if (orders.Length == 0 || !draft.TryRemoveExactOrdersWithReservations(orders))
                return false;

            foreach (var order in orders)
                _scheduledMoves.Remove(order.OrderId);

            if (!plan.TryCancel())
                throw new InvalidOperationException("Cancelled traversal plan was not active.");
            return true;
        }

        internal void ValidatePreparedRouteProgress(PhaseResolutionResult result, ConfirmedTurnPlan confirmedPlan)
        {
            foreach (var entry in result.OrderEntries)
            {
                if (!_scheduledMoves.TryGetValue(entry.OrderId, out var move))
                    continue;

                if (!confirmedPlan.Orders.Any(order => ReferenceEquals(order, move.Order)) ||
                    !_plans.TryGetValue(move.BrigadeId, out var plan))
                    throw new InvalidOperationException("Prepared traversal move does not match its confirmed plan.");

                if (entry.WasCommitted && entry.OutcomeKind == OrderExecutionOutcomeKind.Completed &&
                    (!plan.IsActive || !ReferenceEquals(plan.NextStep, move.Step)))
                    throw new InvalidOperationException("Prepared traversal move does not match route progress.");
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
                    throw new InvalidOperationException("Committed traversal move does not match actual position or route progress.");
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
            BrigadeTraversalRoutePlan plan, int firstActionPhase, out int scheduledPhaseCount)
        {
            scheduledPhaseCount = 0;
            if (!plan.IsActive || cycle.Stage != TurnStage.Planning ||
                firstActionPhase < 1 || firstActionPhase > cycle.ActionPhaseCount ||
                !cycle.ActiveBrigades.Any(item => item.BrigadeId == plan.BrigadeId) ||
                !bastion.TryGetBrigadeTraversalPosition(plan.BrigadeId, out var actual) ||
                !actual.Equals(plan.CurrentPosition) || !AssessFirstStep(bastion, plan) ||
                draft.Orders.OfType<IBrigadeScopedOrder>().Any(order => order.BrigadeId == plan.BrigadeId) ||
                draft.PhaseReservations.Any(item => item.BrigadeId == plan.BrigadeId))
                return false;

            int count = Math.Min(plan.RemainingStepCount, cycle.ActionPhaseCount - firstActionPhase + 1);
            var registrations = new List<(ITurnOrder Order, PhaseReservation Reservation)>();
            for (int i = 0; i < count; i++)
            {
                var step = plan.Route.Steps[plan.CompletedStepCount + i];
                ITurnOrder order;
                if (step.LadderStep != null)
                    order = new MoveBrigadeOnLadderOrder(Guid.NewGuid(), plan.BrigadeId, step.LadderStep);
                else if (step.CompartmentStep != null)
                    order = new MoveBrigadeThroughCompartmentOrder(Guid.NewGuid(), plan.BrigadeId, step.CompartmentStep);
                else
                    order = new MoveBrigadeOrder(Guid.NewGuid(), plan.BrigadeId,
                        step.ModuleStep.FromModuleId, step.ModuleStep.ToModuleId, step.ModuleStep.PassageId);
                registrations.Add((order, new PhaseReservation(order.OrderId, firstActionPhase + i, plan.BrigadeId)));
            }

            // Publish the exact identities only after the entire reservation
            // batch was accepted. Later steps are assessed in their phases.
            if (!draft.TryAddOrdersWithReservations(registrations))
                return false;
            for (int i = 0; i < count; i++)
            {
                var order = registrations[i].Order;
                _scheduledMoves.Add(order.OrderId,
                    (order, plan.BrigadeId, plan.Route.Steps[plan.CompletedStepCount + i]));
            }

            scheduledPhaseCount = count;
            return true;
        }

        private static bool AssessFirstStep(Bastion bastion, BrigadeTraversalRoutePlan plan)
        {
            var step = plan.NextStep;
            if (step.LadderStep != null)
                return bastion.AssessCargoShaftLadderMove(plan.BrigadeId, step.LadderStep).IsAllowed;

            if (step.CompartmentStep != null)
                return bastion.AssessCompartmentMove(plan.BrigadeId, step.CompartmentStep).IsAllowed;

            var module = step.ModuleStep;
            return BrigadeTraversalRouteFinder.IsStepCurrent(bastion, step) &&
                bastion.AssessBrigadeMove(plan.BrigadeId, module.FromModuleId, module.ToModuleId, module.PassageId).IsAllowed;
        }
    }
}
