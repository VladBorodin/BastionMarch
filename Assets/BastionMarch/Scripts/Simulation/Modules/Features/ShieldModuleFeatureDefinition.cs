using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Modules.Features
{
    /// <summary>One field per module; local modes share an explicit emitter anchor.</summary>
    public sealed class ShieldModuleFeatureDefinition : IModuleFeatureDefinition
    {
        public ShieldFieldDefinition Field { get; }
        public bool SupportsGlobal { get; }
        public GridPosition? LocalEmitterOffset { get; }
        public int SetupActionPhases { get; }
        public long ActivationCharge { get; }
        public bool SupportsLocal => LocalEmitterOffset.HasValue;

        public ShieldModuleFeatureDefinition(ShieldFieldDefinition field, bool supportsGlobal,
            GridPosition? localEmitterOffset, int setupActionPhases, long activationCharge)
        {
            Field = field ?? throw new ArgumentNullException(nameof(field));
            if (!supportsGlobal && !localEmitterOffset.HasValue)
                throw new ArgumentException("At least one shield mode is required.");
            if (localEmitterOffset.HasValue &&
                (localEmitterOffset.Value.X < 0 || localEmitterOffset.Value.Deck < 0))
                throw new ArgumentOutOfRangeException(nameof(localEmitterOffset));
            if (setupActionPhases <= 0)
                throw new ArgumentOutOfRangeException(nameof(setupActionPhases));
            if (activationCharge <= 0 || activationCharge > field.MaxCharge)
                throw new ArgumentOutOfRangeException(nameof(activationCharge));
            SupportsGlobal = supportsGlobal;
            LocalEmitterOffset = localEmitterOffset;
            SetupActionPhases = setupActionPhases;
            ActivationCharge = activationCharge;
        }
    }
}
