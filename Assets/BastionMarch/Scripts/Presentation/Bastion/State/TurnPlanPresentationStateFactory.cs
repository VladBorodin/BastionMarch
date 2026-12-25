using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Presentation.Bastions.State
{
    public static class TurnPlanPresentationStateFactory
    {
        public static TurnPlanPresentationState Capture(
            TurnPlanDraft draft,
            BastionPresentationState bastionState)
        {
            if (draft == null)
                throw new ArgumentNullException(nameof(draft));

            if (bastionState == null)
                throw new ArgumentNullException(nameof(bastionState));

            var orders = draft.Orders.ToDictionary(order => order.OrderId);
            var participants = draft.Participants.ToDictionary(
                participant => participant.BrigadeId);

            var phases = new List<TurnPlanPhasePresentationState>();

            for (int phase = 1; phase <= draft.ActionPhaseCount; phase++)
            {
                var entries = new List<TurnPlanEntryPresentationState>();

                foreach (PhaseReservation reservation in
                         draft.PhaseReservations.Where(
                             item => item.ActionPhase == phase))
                {
                    if (!orders.TryGetValue(
                            reservation.OrderId, out ITurnOrder order))
                    {
                        throw new InvalidOperationException(
                            "Reservation references a missing order.");
                    }

                    if (!participants.TryGetValue(
                            reservation.BrigadeId,
                            out TurnBrigadeParticipant participant))
                    {
                        throw new InvalidOperationException(
                            "Reservation references a missing brigade.");
                    }

                    TurnPlanEntryPresentationState entry;

                    if (order is MoveBrigadeOrder move)
                    {
                        if (!bastionState.TryGetModule(
                                move.TargetModuleId,
                                out ModulePresentationState target))
                        {
                            throw new InvalidOperationException(
                                "Move target is missing from the snapshot.");
                        }

                        entry = new TurnPlanEntryPresentationState(
                            order.OrderId,
                            reservation.BrigadeId,
                            participant.BrigadeNumber,
                            TurnPlanEntryKind.Move,
                            target.NameLocalizationKey,
                            target.Position.X,
                            target.Position.Deck);
                    }
                    else if (order is MoveBrigadeThroughCompartmentOrder compartment)
                    {
                        entry = CaptureAddressedMove(order.OrderId, reservation, participant.BrigadeNumber,
                            compartment.Step.To, compartment.Step.PathCells.Last(), bastionState);
                    }
                    else if (order is MoveBrigadeOnLadderOrder ladder)
                    {
                        var cell = ladder.Step.To.LadderLanding.HasValue
                            ? ladder.Step.Exit.ShaftCell : ladder.Step.Exit.AdjacentCell;
                        entry = CaptureAddressedMove(order.OrderId, reservation, participant.BrigadeNumber,
                            ladder.Step.To, cell, bastionState);
                    }
                    else
                    {
                        entry = new TurnPlanEntryPresentationState(
                            order.OrderId,
                            reservation.BrigadeId,
                            participant.BrigadeNumber,
                            TurnPlanEntryKind.Other);
                    }

                    entries.Add(entry);
                }

                phases.Add(new TurnPlanPhasePresentationState(
                    phase,
                    entries
                        .OrderBy(item => item.BrigadeNumber)
                        .ThenBy(item => item.BrigadeId)
                        .ThenBy(item => item.OrderId)));
            }

            int unscheduledCount = draft.Orders.Count(order =>
                !draft.PhaseReservations.Any(reservation =>
                    reservation.OrderId == order.OrderId));

            return new TurnPlanPresentationState(
                draft.TurnNumber, phases, unscheduledCount);
        }

        private static TurnPlanEntryPresentationState CaptureAddressedMove(Guid orderId,
            PhaseReservation reservation, int brigadeNumber, BrigadeTraversalPosition target,
            GridPosition cell, BastionPresentationState bastionState)
        {
            if (target.EmptyCompartment.HasValue)
                return new TurnPlanEntryPresentationState(orderId, reservation.BrigadeId, brigadeNumber,
                    TurnPlanEntryKind.Move, targetX: target.EmptyCompartment.Value.X,
                    targetDeck: target.EmptyCompartment.Value.Deck, targetIsEmptyCompartment: true);

            var moduleId = target.ModuleId ?? target.LadderLanding?.ShaftModuleId;
            if (!moduleId.HasValue || !bastionState.TryGetModule(moduleId.Value, out var module))
                return new TurnPlanEntryPresentationState(orderId, reservation.BrigadeId, brigadeNumber,
                    TurnPlanEntryKind.Other);

            return new TurnPlanEntryPresentationState(orderId, reservation.BrigadeId, brigadeNumber,
                TurnPlanEntryKind.Move, module.NameLocalizationKey, cell.X, cell.Deck);
        }
    }
}
