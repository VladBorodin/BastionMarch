using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Result of advancing one automatic ammunition delivery in a successfully
    /// resolved Bastion Action Phase. This is separate from brigade Order journal
    /// entries: mechanized feed does not occupy a brigade's PhaseReservation.
    /// </summary>
    public sealed class AmmoFeedPhaseEntry
    {
        public Guid JobId { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public AmmoFeedDeliveryResult Result { get; }

        internal AmmoFeedPhaseEntry(
            Guid jobId,
            int turnNumber,
            int actionPhase,
            AmmoFeedDeliveryResult result)
        {
            if (jobId == Guid.Empty)
                throw new ArgumentException("Job id is required.", nameof(jobId));
            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));
            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(actionPhase));

            JobId = jobId;
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;
            Result = result ?? throw new ArgumentNullException(nameof(result));
        }
    }
}
