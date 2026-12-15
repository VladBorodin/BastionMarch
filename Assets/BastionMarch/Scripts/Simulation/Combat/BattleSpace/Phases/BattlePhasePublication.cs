using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // A coherent publication of the last successful phase and persistent history.
    // The coordinator replaces this reference only after all world operations
    // and clock transitions succeed. This is not a world rollback mechanism.
    internal sealed class BattlePhasePublication
    {
        internal static readonly BattlePhasePublication Empty = new BattlePhasePublication(
            Array.Empty<BattleFireExecutionRecord>(), Array.Empty<BattleDirectProjectileFlight>(), null);

        internal IReadOnlyList<BattleFireExecutionRecord> FireJournal { get; }
        internal IReadOnlyList<BattleDirectProjectileFlight> ActiveDirectFlights { get; }
        internal BattleSpatialPhaseResult Result { get; }

        internal IReadOnlyList<BattleDirectFlightStep> LastDirectFlightSteps =>
            Result?.DirectFlightSteps ?? Array.Empty<BattleDirectFlightStep>();
        internal IReadOnlyList<BattleInstantBeamStep> LastInstantBeamSteps =>
            Result?.InstantBeamSteps ?? Array.Empty<BattleInstantBeamStep>();
        internal IReadOnlyList<BattleEnvelopeContactResult> LastEnvelopeContacts =>
            Result?.EnvelopeContacts ?? Array.Empty<BattleEnvelopeContactResult>();
        internal IReadOnlyList<BattleDeliveryContactOrder> LastDeliveryContactOrders =>
            Result?.DeliveryContactOrders ?? Array.Empty<BattleDeliveryContactOrder>();
        internal IReadOnlyList<BattleDeliveryImpactResolution> LastDeliveryImpactResolutions =>
            Result?.DeliveryImpactResolutions ?? Array.Empty<BattleDeliveryImpactResolution>();
        internal IReadOnlyList<BattleInteriorEntryAssessment> LastInteriorEntryAssessments =>
            Result?.InteriorEntryAssessments ?? Array.Empty<BattleInteriorEntryAssessment>();
        internal IReadOnlyList<BattleTerminalBeamModuleEffectResolution> LastTerminalBeamModuleEffects =>
            Result?.TerminalBeamModuleEffects ?? Array.Empty<BattleTerminalBeamModuleEffectResolution>();
        internal IReadOnlyList<BattleInteriorAreaPlan> LastInteriorAreaPlans =>
            Result?.InteriorAreaPlans ?? Array.Empty<BattleInteriorAreaPlan>();
        internal IReadOnlyList<BattleInteriorAreaProtectionResolution> LastInteriorAreaProtectionResolutions =>
            Result?.InteriorAreaProtectionResolutions ?? Array.Empty<BattleInteriorAreaProtectionResolution>();
        internal IReadOnlyList<BattleAreaEffectGeometry> LastAreaEffectGeometries =>
            Result?.AreaEffectGeometries ?? Array.Empty<BattleAreaEffectGeometry>();
        internal IReadOnlyList<BattleAreaPropagationPlan> LastAreaPropagationPlans =>
            Result?.AreaPropagationPlans ?? Array.Empty<BattleAreaPropagationPlan>();
        internal IReadOnlyList<BattleAreaProtectionResolution> LastAreaProtectionResolutions =>
            Result?.AreaProtectionResolutions ?? Array.Empty<BattleAreaProtectionResolution>();

        private BattlePhasePublication(IReadOnlyList<BattleFireExecutionRecord> journal,
            IReadOnlyList<BattleDirectProjectileFlight> flights, BattleSpatialPhaseResult result)
        {
            FireJournal = journal;
            ActiveDirectFlights = flights;
            Result = result;
        }

        // Prepare history before completing local phases, at the same boundary
        // as the former coordinator code. No reference is published here.
        internal (IReadOnlyList<BattleDirectProjectileFlight> Flights,
            IReadOnlyList<BattleFireExecutionRecord> Journal) PrepareHistory(
            BattleDeliveryStep.Result delivery, IReadOnlyList<BattleFireExecutionRecord> executions)
        {
            var nextFlights = Array.AsReadOnly(delivery.Flights.Where(item => item.IsActive)
                .Select(item => item.After).ToArray());
            var nextJournal = executions.Count == 0 ? FireJournal : Array.AsReadOnly(FireJournal.Concat(executions).ToArray());
            return (nextFlights, nextJournal);
        }

        // Invoked only after final roster, local and shared clocks, alignment,
        // and entered-phase shield orders have been committed by the owner.
        internal static BattlePhasePublication Create(BattleSpace space, BattleMovementResult movement,
            BattleRosterChangeResult roster, IEnumerable<BattleExternalEncounterResult> encounterResults,
            BattleFirePhaseResult fire, IReadOnlyList<BattleFireExecutionRecord> executions,
            BattleDeliveryStep.Result delivery, IEnumerable<BattleBrigadeTransferOutcome> transferOutcomes,
            (IReadOnlyList<BattleDirectProjectileFlight> Flights, IReadOnlyList<BattleFireExecutionRecord> Journal) history)
        {
            var result = new BattleSpatialPhaseResult(space, movement, roster, externalEncounters: encounterResults.ToArray(),
                fireAssessment: fire, fireExecutions: executions.ToArray(), directFlightSteps: delivery.Flights,
                instantBeamSteps: delivery.Beams, envelopeContacts: delivery.EnvelopeContacts, deliveryContactOrders: delivery.ContactOrders,
                deliveryImpactResolutions: delivery.ImpactResolutions, areaEffectGeometries: delivery.AreaEffectGeometries,
                areaPropagationPlans: delivery.AreaPropagationPlans, areaProtectionResolutions: delivery.AreaProtectionResolutions,
                interiorEntryAssessments: delivery.InteriorEntries, interiorAreaPlans: delivery.InteriorAreaPlans,
                interiorAreaProtectionResolutions: delivery.InteriorAreaProtectionResolutions,
                terminalBeamModuleEffects: delivery.TerminalBeamModuleEffects, transferOutcomes: transferOutcomes.ToArray());
            return new BattlePhasePublication(history.Journal, history.Flights, result);
        }
    }
}
