using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>Temporary repair integrity, independent of the armor layers.</summary>
    public sealed class EmergencySealPresentationState
    {
        public long MaximumIntegrity { get; }
        public long CurrentIntegrity { get; }
        public bool IsDestroyed => CurrentIntegrity == 0;

        internal EmergencySealPresentationState(BastionEmergencySealState seal)
        {
            if (seal == null)
                throw new ArgumentNullException(nameof(seal));
            MaximumIntegrity = seal.MaxIntegrity;
            CurrentIntegrity = seal.CurrentIntegrity;
        }
    }
}
