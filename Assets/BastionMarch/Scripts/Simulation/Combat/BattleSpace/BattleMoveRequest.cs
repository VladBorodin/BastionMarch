using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Signed local longitudinal displacement and world vertical displacement.
    /// Positive longitudinal means forward, negative means reverse.
    /// </summary>
    public sealed class BattleMoveRequest
    {
        public Guid ParticipantId { get; }
        public decimal LongitudinalDelta { get; }
        public decimal VerticalDelta { get; }

        public BattleMoveRequest(Guid participantId, decimal longitudinalDelta, decimal verticalDelta = 0m)
        {
            if (participantId == Guid.Empty)
                throw new ArgumentException("Participant id cannot be empty.", nameof(participantId));

            if (longitudinalDelta == 0m && verticalDelta == 0m)
                throw new ArgumentException("Movement request must contain displacement.");

            ParticipantId = participantId;
            LongitudinalDelta = longitudinalDelta;
            VerticalDelta = verticalDelta;
        }
    }
}
