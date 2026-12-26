using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Read-only tasks for one local session at its current boundary.
    /// No pathfinding, reservation creation or execution is performed here.
    /// </summary>
    public sealed class BrigadeTaskRosterPresentationState
    {
        public Guid BastionId { get; }
        public int TurnNumber { get; }
        public TurnStage Stage { get; }
        public int? CurrentActionPhase { get; }
        public IReadOnlyList<BrigadeTaskPresentationState> Tasks { get; }

        private BrigadeTaskRosterPresentationState(BastionTurnSession session,
            List<BrigadeTaskPresentationState> tasks)
        {
            BastionId = session.Bastion.Id;
            TurnNumber = session.Cycle.TurnNumber;
            Stage = session.Cycle.Stage;
            CurrentActionPhase = session.Cycle.CurrentActionPhase;
            Tasks = tasks.AsReadOnly();
        }

        public bool TryGetTask(Guid brigadeId, out BrigadeTaskPresentationState task)
        {
            task = Tasks.FirstOrDefault(item => item.BrigadeId == brigadeId);
            return task != null;
        }

        /// <summary>Capture for a standalone session at a completed boundary.</summary>
        public static BrigadeTaskRosterPresentationState Capture(BastionTurnSession session)
        {
            if (session == null)
                throw new ArgumentNullException(nameof(session));
            return Capture(session, BastionPresentationStateFactory.Capture(session.Bastion));
        }

        internal static BrigadeTaskRosterPresentationState Capture(BastionTurnSession session,
            BastionPresentationState bastionState)
        {
            if (session == null)
                throw new ArgumentNullException(nameof(session));
            if (bastionState == null || bastionState.BastionId != session.Bastion.Id)
                throw new ArgumentException("Task capture requires the session's bastion snapshot.", nameof(bastionState));

            var actionsByBrigade = CaptureScheduledActions(session);
            var tasks = new List<BrigadeTaskPresentationState>();
            foreach (var brigade in bastionState.Brigades)
            {
                BrigadeTraversalPosition? actual = GetPosition(brigade);
                session.TryGetRoutePlan(brigade.BrigadeId, out var modulePlan);
                session.TryGetTraversalRoutePlan(brigade.BrigadeId, out var traversalPlan);
                if (modulePlan?.IsActive == true && traversalPlan?.IsActive == true)
                    throw new InvalidOperationException("Brigade has two active route owners.");

                // LadderRoutePlan is a view of TraversalRoutePlan, not an
                // additional route. Only the authoritative plan is captured.
                var module = modulePlan == null ? null : BrigadeRouteProgressPresentationState.Capture(
                    modulePlan, actual, brigade.HasVisibleRepresentative);
                var traversal = traversalPlan == null ? null : BrigadeRouteProgressPresentationState.Capture(
                    traversalPlan, actual, brigade.HasVisibleRepresentative);
                actionsByBrigade.TryGetValue(brigade.BrigadeId, out var actions);
                tasks.Add(new BrigadeTaskPresentationState(brigade, actual, module, traversal,
                    actions == null ? (IEnumerable<BrigadeScheduledActionState>)Array.Empty<BrigadeScheduledActionState>() : actions));
            }
            return new BrigadeTaskRosterPresentationState(session, tasks);
        }

        private static BrigadeTraversalPosition? GetPosition(BrigadePresentationState brigade)
        {
            if (brigade.CurrentModuleId.HasValue)
                return BrigadeTraversalPosition.InModule(brigade.CurrentModuleId.Value);
            if (brigade.LadderLanding.HasValue)
                return BrigadeTraversalPosition.OnLadder(brigade.LadderLanding.Value);
            if (brigade.EmptyCompartment.HasValue)
                return BrigadeTraversalPosition.InEmptyCompartment(brigade.EmptyCompartment.Value);
            return null;
        }

        private static Dictionary<Guid, List<BrigadeScheduledActionState>> CaptureScheduledActions(BastionTurnSession session)
        {
            var result = new Dictionary<Guid, List<BrigadeScheduledActionState>>();
            var stage = session.Cycle.Stage;
            if (stage == TurnStage.TurnEnd)
                return result;

            bool confirmed = stage == TurnStage.ActionResolution;
            if (confirmed && session.ConfirmedPlan == null)
                throw new InvalidOperationException("Confirmed plan is missing.");
            IReadOnlyList<ITurnOrder> orders = confirmed ? session.ConfirmedPlan.Orders : session.Draft.Orders;
            IReadOnlyList<PhaseReservation> reservations = confirmed
                ? session.ConfirmedPlan.PhaseReservations : session.Draft.PhaseReservations;
            int firstPhase = confirmed ? session.Cycle.CurrentActionPhase.Value : 1;
            var orderById = orders.ToDictionary(item => item.OrderId);

            foreach (var group in reservations.Where(item => item.ActionPhase >= firstPhase)
                .GroupBy(item => (item.BrigadeId, item.OrderId))
                .OrderBy(item => item.Min(reservation => reservation.ActionPhase)).ThenBy(item => item.Key.OrderId))
            {
                if (!orderById.TryGetValue(group.Key.OrderId, out var order))
                    throw new InvalidOperationException("Reservation has no order.");
                session.ExecutionRegistry.TryGet(order.OrderId, out var execution);
                if (execution?.IsTerminal == true)
                    continue;

                if (!result.TryGetValue(group.Key.BrigadeId, out var list))
                {
                    list = new List<BrigadeScheduledActionState>();
                    result.Add(group.Key.BrigadeId, list);
                }
                list.Add(new BrigadeScheduledActionState(order, execution, confirmed,
                    group.Select(item => item.ActionPhase)));
            }
            return result;
        }
    }
}
