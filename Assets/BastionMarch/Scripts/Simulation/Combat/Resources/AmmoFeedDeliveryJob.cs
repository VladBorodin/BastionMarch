using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// A time-consuming request to deliver one full package. While active, the
    /// package remains physically stored at the source. It is not duplicated,
    /// nor is it represented as an already in-transit physical entity.
    /// Only AmmoFeedDeliveryManager may advance or finalize the request.
    /// </summary>
    public sealed class AmmoFeedDeliveryJob
    {
        public Guid JobId { get; }
        public AmmoFeedLineState Line { get; }
        public AmmoPackageDefinition Package { get; }
        public AmmoStorageState Source { get; }
        public WeaponMagazineState Destination { get; }
        public int RequiredPhases { get; }
        public int CompletedPhases { get; private set; }
        public bool IsActive { get; private set; } = true;
        public bool IsDelivered { get; private set; }
        public bool IsCancelled { get; private set; }

        internal int LastAttemptTurn { get; private set; }
        internal int LastAttemptPhase { get; private set; }

        internal AmmoFeedDeliveryJob(
            Guid jobId,
            AmmoFeedLineState line,
            AmmoPackageDefinition package,
            AmmoStorageState source,
            WeaponMagazineState destination,
            int requiredPhases)
        {
            JobId = jobId;
            Line = line;
            Package = package;
            Source = source;
            Destination = destination;
            RequiredPhases = requiredPhases;
        }

        internal void MarkAttempt(int turn, int phase)
        {
            LastAttemptTurn = turn;
            LastAttemptPhase = phase;
        }

        internal void MarkProgress() => CompletedPhases++;

        internal void MarkDelivered()
        {
            CompletedPhases++;
            IsDelivered = true;
            IsActive = false;
        }

        internal void MarkCancelled()
        {
            IsCancelled = true;
            IsActive = false;
        }
    }
}
