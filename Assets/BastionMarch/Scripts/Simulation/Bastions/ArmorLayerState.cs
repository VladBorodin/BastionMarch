using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Immutable integrity snapshot of a single protective layer.
    /// The caller owns its placement and replaces the snapshot on damage.
    /// Integrity loss is already resolved; this class does not consume an
    /// impact profile, decide penetration, create a breach or restore armor.</summary>
    public sealed class ArmorLayerState
    {
        public ArmorLayerDefinition Definition { get; }
        public long CurrentIntegrity { get; }
        public bool IsDestroyed => CurrentIntegrity == 0;
        public bool IsIntact => CurrentIntegrity == Definition.MaximumIntegrity;

        public ArmorLayerState(ArmorLayerDefinition definition)
            : this(definition, (definition ?? throw new ArgumentNullException(nameof(definition))).MaximumIntegrity)
        {
        }

        public ArmorLayerState(ArmorLayerDefinition definition, long currentIntegrity)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            if (currentIntegrity < 0 || currentIntegrity > definition.MaximumIntegrity)
                throw new ArgumentOutOfRangeException(nameof(currentIntegrity));
            CurrentIntegrity = currentIntegrity;
        }

        public ArmorLayerState WithIntegrityDamage(long amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount == 0 || IsDestroyed)
                return this;

            // Clamp before subtraction; even a maximum-sized loss is safe.
            long remaining = CurrentIntegrity - Math.Min(amount, CurrentIntegrity);
            return new ArmorLayerState(Definition, remaining);
        }
    }
}
