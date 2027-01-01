using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Modules.Features
{
    /// <summary>One field per module; local modes share an explicit emitter anchor.</summary>
    public sealed class ShieldModuleFeatureDefinition : IModuleFeatureDefinition
    {
        // A zero cost denotes an unsupported footprint in both construction
        // catalogues. The mode selected in combat never changes this price.
        public static int InstallationCost(long cells) => cells switch
        {
            1 => 3, 2 => 4, 4 => 6, _ => 0
        };

        public ShieldFieldDefinition Field { get; }
        public bool SupportsGlobal { get; }
        public GridPosition? LocalEmitterOffset { get; }
        public int SetupActionPhases { get; }
        public long ActivationCharge { get; }
        public int ReconfigurationLossPercent { get; }
        // Round up fractional charge units without overflowing even for long.MaxValue.
        public long ReconfigurationChargeLoss => Field.MaxCharge / 100 * ReconfigurationLossPercent +
            (Field.MaxCharge % 100 * ReconfigurationLossPercent + 99) / 100;
        public bool SupportsLocal => LocalEmitterOffset.HasValue;

        public ShieldModuleFeatureDefinition(ShieldFieldDefinition field, bool supportsGlobal,
            GridPosition? localEmitterOffset, int setupActionPhases, long activationCharge,
            int reconfigurationLossPercent = 25)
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
            if (reconfigurationLossPercent < 0 || reconfigurationLossPercent > 100)
                throw new ArgumentOutOfRangeException(nameof(reconfigurationLossPercent));
            ReconfigurationLossPercent = reconfigurationLossPercent;
            SupportsGlobal = supportsGlobal;
            LocalEmitterOffset = localEmitterOffset;
            SetupActionPhases = setupActionPhases;
            ActivationCharge = activationCharge;
        }
    }
}
