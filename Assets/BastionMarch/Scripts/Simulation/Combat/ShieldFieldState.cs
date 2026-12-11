using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Prototype gameplay charge and conversion rules, independent of
    /// module identity, coverage, maintenance allocation and phase budgets.</summary>
    public sealed class ShieldFieldDefinition
    {
        public long MaxCharge { get; }
        public long MaxRecoveryPerPhase { get; }
        public long EnergyPerChargeUnit { get; }
        public long KineticChargeCost { get; }
        public long ThermalChargeCost { get; }

        public ShieldFieldDefinition(long maxCharge, long maxRecoveryPerPhase,
            long energyPerChargeUnit, long kineticChargeCost, long thermalChargeCost)
        {
            if (maxCharge <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxCharge));
            if (maxRecoveryPerPhase <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxRecoveryPerPhase));
            if (energyPerChargeUnit <= 0)
                throw new ArgumentOutOfRangeException(nameof(energyPerChargeUnit));
            if (thermalChargeCost <= 0)
                throw new ArgumentOutOfRangeException(nameof(thermalChargeCost));
            if (kineticChargeCost <= thermalChargeCost)
                throw new ArgumentOutOfRangeException(nameof(kineticChargeCost));
            MaxCharge = maxCharge;
            MaxRecoveryPerPhase = maxRecoveryPerPhase;
            EnergyPerChargeUnit = energyPerChargeUnit;
            KineticChargeCost = kineticChargeCost;
            ThermalChargeCost = thermalChargeCost;
        }
    }

    /// <summary>Immutable stored field charge. Construction does not grant
    /// free charge; active protection also requires maintenance power.</summary>
    public sealed class ShieldFieldState
    {
        public ShieldFieldDefinition Definition { get; }
        public long CurrentCharge { get; }
        public bool IsDepleted => CurrentCharge == 0;

        public ShieldFieldState(ShieldFieldDefinition definition) : this(definition, 0) { }

        private ShieldFieldState(ShieldFieldDefinition definition, long currentCharge)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            if (currentCharge < 0 || currentCharge > definition.MaxCharge)
                throw new ArgumentOutOfRangeException(nameof(currentCharge));
            CurrentCharge = currentCharge;
        }

        internal ShieldFieldState WithCharge(long charge) => charge == CurrentCharge
            ? this : new ShieldFieldState(Definition, charge);
    }
}
