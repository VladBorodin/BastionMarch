using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>One disclosed threat observation, not an active-flight roster or forecast.</summary>
    public sealed class ObservedBattleThreatState
    {
        public Guid TrackId { get; }
        public BattleIntelCombatLocation Location { get; }
        public BattleIntelCombatSource Source { get; }
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }
        public BattleContactFreshness Freshness { get; }

        internal ObservedBattleThreatState(BattleIntelThreatObservation observation,
            int referenceTurnNumber, int referenceActionPhase)
        {
            TrackId = observation.TrackId;
            Location = observation.Location;
            Source = observation.Source;
            ObservedTurnNumber = observation.ObservedTurnNumber;
            ObservedActionPhase = observation.ObservedActionPhase;
            Freshness = ObservedTurnNumber == referenceTurnNumber && ObservedActionPhase == referenceActionPhase
                ? BattleContactFreshness.CurrentAtSnapshot
                : BattleContactFreshness.LastKnown;
        }
    }
}
