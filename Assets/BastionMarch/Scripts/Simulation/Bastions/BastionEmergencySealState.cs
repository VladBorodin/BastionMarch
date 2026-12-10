using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Immutable local temporary repair. Integrity is a gameplay
    /// quantity, not armor resistance, atmospheric pressure or a material model.</summary>
    public sealed class BastionEmergencySealState
    {
        public long MaxIntegrity { get; }
        public long CurrentIntegrity { get; }
        public bool IsDestroyed => CurrentIntegrity == 0;

        internal BastionEmergencySealState(long maxIntegrity)
            : this(maxIntegrity, maxIntegrity)
        {
        }

        private BastionEmergencySealState(long maxIntegrity, long currentIntegrity)
        {
            if (maxIntegrity <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxIntegrity));
            if (currentIntegrity < 0 || currentIntegrity > maxIntegrity)
                throw new ArgumentOutOfRangeException(nameof(currentIntegrity));
            MaxIntegrity = maxIntegrity;
            CurrentIntegrity = currentIntegrity;
        }

        internal BastionEmergencySealState WithIntegrityDamage(long amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount == 0 || IsDestroyed)
                return this;
            return new BastionEmergencySealState(MaxIntegrity,
                CurrentIntegrity - Math.Min(CurrentIntegrity, amount));
        }
    }
}
