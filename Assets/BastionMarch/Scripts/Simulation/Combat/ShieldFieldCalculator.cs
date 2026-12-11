using System;

namespace BastionMarch.Simulation.Combat
{
    public sealed class ShieldFieldRecoveryResult
    {
        public ShieldFieldState Before { get; }
        public ShieldFieldState After { get; }
        public bool HasMaintenancePower { get; }
        public long AvailableEnergy { get; }
        public long EnergyUsed { get; }
        public long UnusedEnergy => AvailableEnergy - EnergyUsed;
        public long ChargeRestored => After.CurrentCharge - Before.CurrentCharge;

        internal ShieldFieldRecoveryResult(ShieldFieldState before, ShieldFieldState after,
            bool hasMaintenancePower, long availableEnergy, long energyUsed)
        {
            Before = before;
            After = after;
            HasMaintenancePower = hasMaintenancePower;
            AvailableEnergy = availableEnergy;
            EnergyUsed = energyUsed;
        }
    }

    public sealed class ShieldDirectedContactResult
    {
        public ShieldFieldState Before { get; }
        public ShieldFieldState After { get; }
        public bool HasMaintenancePower { get; }
        public bool IsFieldActive => HasMaintenancePower && !Before.IsDepleted;
        public ArmorDirectedImpactKind Kind { get; }
        public long IncomingUnits { get; }
        public long AbsorbedUnits { get; }
        public long ResidualUnits => IncomingUnits - AbsorbedUnits;
        public long ChargeSpent => Before.CurrentCharge - After.CurrentCharge;

        internal ShieldDirectedContactResult(ShieldFieldState before, ShieldFieldState after,
            bool hasMaintenancePower, ArmorDirectedImpactKind kind, long incomingUnits, long absorbedUnits)
        {
            Before = before;
            After = after;
            HasMaintenancePower = hasMaintenancePower;
            Kind = kind;
            IncomingUnits = incomingUnits;
            AbsorbedUnits = absorbedUnits;
        }
    }

    /// <summary>Pure proposals for a single field. The caller establishes
    /// coverage, eligibility and maintenance power. Neither method spends the
    /// shared budget or commits state; a future phase owner must do so once.</summary>
    public static class ShieldFieldCalculator
    {
        public static ShieldFieldRecoveryResult AssessRecovery(ShieldFieldState field,
            bool hasMaintenancePower, long availableEnergy)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));
            if (availableEnergy < 0)
                throw new ArgumentOutOfRangeException(nameof(availableEnergy));
            var definition = field.Definition;
            // Division before multiplication bounds the cost by availableEnergy.
            long restored = hasMaintenancePower ? Math.Min(definition.MaxCharge - field.CurrentCharge,
                Math.Min(definition.MaxRecoveryPerPhase, availableEnergy / definition.EnergyPerChargeUnit)) : 0L;
            long spent = restored * definition.EnergyPerChargeUnit;
            return new ShieldFieldRecoveryResult(field, field.WithCharge(field.CurrentCharge + restored),
                hasMaintenancePower, availableEnergy, spent);
        }

        public static ShieldDirectedContactResult AssessContact(ShieldFieldState field,
            bool hasMaintenancePower, ArmorDirectedImpactKind kind, long incomingUnits)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));
            if (incomingUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingUnits));
            long cost;
            switch (kind)
            {
                case ArmorDirectedImpactKind.Kinetic:
                    cost = field.Definition.KineticChargeCost;
                    break;
                case ArmorDirectedImpactKind.Thermal:
                    cost = field.Definition.ThermalChargeCost;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
            // No power means no interception, but does not refill or erase stored charge.
            // Keep a fractional remainder in integer charge units rather than over-absorb.
            long absorbed = hasMaintenancePower ? Math.Min(incomingUnits, field.CurrentCharge / cost) : 0L;
            long spent = absorbed * cost;
            return new ShieldDirectedContactResult(field, field.WithCharge(field.CurrentCharge - spent),
                hasMaintenancePower, kind, incomingUnits, absorbed);
        }
    }
}
