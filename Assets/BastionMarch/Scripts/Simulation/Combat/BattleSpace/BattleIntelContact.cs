using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// A side's observed spatial contact, not a reference to the real participant.
    /// The observed geometry may be unknown. Observation time is supplied by the caller.
    /// </summary>
    public sealed class BattleIntelContact
    {
        public Guid ParticipantId { get; }
        public int Plane { get; }
        public BattlePosition ObservedPosition { get; }
        public BattleGeometry ObservedGeometry { get; }
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }

        public BattleIntelContact(Guid participantId, BattlePosition observedPosition,
            int observedTurnNumber, int observedActionPhase, BattleGeometry observedGeometry = null, int plane = 0)
        {
            if (participantId == Guid.Empty)
                throw new ArgumentException("Contact participant id cannot be empty.", nameof(participantId));

            if (observedTurnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(observedTurnNumber));

            if (observedActionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(observedActionPhase));

            if (plane < 0)
                throw new ArgumentOutOfRangeException(nameof(plane));

            Plane = plane;
            ParticipantId = participantId;
            ObservedPosition = observedPosition;
            ObservedGeometry = observedGeometry;
            ObservedTurnNumber = observedTurnNumber;
            ObservedActionPhase = observedActionPhase;
        }
    }
}
