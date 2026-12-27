using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// A disclosed event report. Observation time can differ from occurrence
    /// time. A report at the reference phase is not a request to play an effect.
    /// </summary>
    public sealed class ObservedBattleCombatEventState
    {
        public Guid EventId { get; }
        public BattleIntelCombatEventKind Kind { get; }
        public BattleIntelCombatLocation Location { get; }
        public BattleIntelCombatSource Source { get; }
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }
        public int? OccurredTurnNumber { get; }
        public int? OccurredActionPhase { get; }
        public bool ObservedAtReferencePhase { get; }

        internal ObservedBattleCombatEventState(BattleIntelCombatEventObservation observation,
            int referenceTurnNumber, int referenceActionPhase)
        {
            EventId = observation.EventId;
            Kind = observation.Kind;
            Location = observation.Location;
            Source = observation.Source;
            ObservedTurnNumber = observation.ObservedTurnNumber;
            ObservedActionPhase = observation.ObservedActionPhase;
            OccurredTurnNumber = observation.OccurredTurnNumber;
            OccurredActionPhase = observation.OccurredActionPhase;
            ObservedAtReferencePhase = ObservedTurnNumber == referenceTurnNumber &&
                ObservedActionPhase == referenceActionPhase;
        }
    }
}
