using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// A disclosed threat track at an observation phase, not a live delivery.
    /// TrackId belongs to the observing side's intel producer. Neither an
    /// omitted track nor an old observation proves termination of a threat.
    /// </summary>
    public sealed class BattleIntelThreatObservation
    {
        public Guid TrackId { get; }
        public BattleIntelCombatLocation Location { get; }
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }
        public BattleIntelCombatSource Source { get; }

        public BattleIntelThreatObservation(Guid trackId, BattleIntelCombatLocation location,
            int observedTurnNumber, int observedActionPhase,
            BattleIntelCombatSource source = BattleIntelCombatSource.Unspecified)
        {
            if (trackId == Guid.Empty)
                throw new ArgumentException("Threat track id cannot be empty.", nameof(trackId));
            if (observedTurnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(observedTurnNumber));
            if (observedActionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(observedActionPhase));
            if (!Enum.IsDefined(typeof(BattleIntelCombatSource), source))
                throw new ArgumentOutOfRangeException(nameof(source));

            TrackId = trackId;
            Location = location;
            ObservedTurnNumber = observedTurnNumber;
            ObservedActionPhase = observedActionPhase;
            Source = source;
        }
    }
}
