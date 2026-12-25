using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Turns.Resolution
{
    /// <summary>
    /// Проверяет возможность выполнения MoveBrigadeOrder
    /// относительно актуального состояния Bastion.
    ///
    /// Не изменяет мир и execution progress.
    /// </summary>
    public static class MoveBrigadeOrderAssessor
    {
        public static BrigadeMoveAssessment Assess(
            OrderPhaseIntent intent,
            Bastion bastion)
        {
            if (intent == null)
            {
                throw new ArgumentNullException(nameof(intent));
            }

            if (bastion == null)
            {
                throw new ArgumentNullException(nameof(bastion));
            }

            if (intent.Order is MoveBrigadeOnLadderOrder ladder)
            {
                if (intent.ReservedBrigadeCount != 1 || intent.ReservedBrigadeIds[0] != ladder.BrigadeId)
                    throw new ArgumentException("Addressed move requires one reservation for its brigade.", nameof(intent));
                return bastion.AssessCargoShaftLadderMove(ladder.BrigadeId, ladder.Step);
            }

            if (intent.Order is MoveBrigadeThroughCompartmentOrder compartment)
            {
                if (intent.ReservedBrigadeCount != 1 || intent.ReservedBrigadeIds[0] != compartment.BrigadeId)
                    throw new ArgumentException("Addressed move requires one reservation for its brigade.", nameof(intent));
                return bastion.AssessCompartmentMove(compartment.BrigadeId, compartment.Step);
            }

            if (!(intent.Order is MoveBrigadeOrder order))
            {
                throw new ArgumentException(
                    "Intent must contain MoveBrigadeOrder.",
                    nameof(intent));
            }

            if (intent.ReservedBrigadeCount != 1 ||
                intent.ReservedBrigadeIds[0] != order.BrigadeId)
            {
                throw new ArgumentException(
                    "MoveBrigadeOrder requires exactly one " +
                    "reservation for its own brigade.",
                    nameof(intent));
            }

            return bastion.AssessBrigadeMove(
                order.BrigadeId,
                order.SourceModuleId,
                order.TargetModuleId,
                order.PassageId);
        }
    }
}