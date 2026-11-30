using System;

namespace BastionMarch.Simulation.Modules.Features
{
    /// <summary>
    /// Immutable design of one installed energy accumulator.
    /// A battery and a pulse capacitor differ by their numeric characteristics,
    /// rather than by a special inheritance hierarchy.
    /// Energy units are NOT continuous power units.
    /// </summary>
    public sealed class EnergyAccumulatorFeatureDefinition : IModuleFeatureDefinition
    {
        public string AccumulatorKey { get; }
        public long CapacityEnergyUnits { get; }
        public long MaxChargeUnitsPerPhase { get; }
        public long MaxDischargeUnitsPerAction { get; }

        public EnergyAccumulatorFeatureDefinition(
            string accumulatorKey,
            long capacityEnergyUnits,
            long maxChargeUnitsPerPhase,
            long maxDischargeUnitsPerAction)
        {
            if (string.IsNullOrWhiteSpace(accumulatorKey))
                throw new ArgumentException(
                    "Accumulator key is required.", nameof(accumulatorKey));
            if (capacityEnergyUnits <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacityEnergyUnits));
            if (maxChargeUnitsPerPhase <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxChargeUnitsPerPhase));
            if (maxDischargeUnitsPerAction <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxDischargeUnitsPerAction));

            AccumulatorKey = accumulatorKey;
            CapacityEnergyUnits = capacityEnergyUnits;
            MaxChargeUnitsPerPhase = maxChargeUnitsPerPhase;
            MaxDischargeUnitsPerAction = maxDischargeUnitsPerAction;
        }
    }
}
