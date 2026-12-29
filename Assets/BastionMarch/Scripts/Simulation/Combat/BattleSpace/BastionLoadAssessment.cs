using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// A construction check using an explicit scenario rating and gross vehicle mass.
    /// No implicit conversion from internal module mass, and no movement/terrain changes.
    /// </summary>
    public sealed class BastionLoadAssessment
    {
        public long GrossMassKg { get; }
        public decimal DesignLimitKg { get; }
        public decimal CurrentLimitKg { get; }
        public bool WithinDesignLimit => GrossMassKg <= DesignLimitKg;
        public bool CanCarryNow => GrossMassKg <= CurrentLimitKg;

        public BastionLoadAssessment(BastionPropulsionAssessment propulsion,
            long grossMassKg, int kilogramsPerHorsePower)
        {
            if (propulsion == null)
                throw new ArgumentNullException(nameof(propulsion));
            if (grossMassKg <= 0)
                throw new ArgumentOutOfRangeException(nameof(grossMassKg));
            if (kilogramsPerHorsePower <= 0)
                throw new ArgumentOutOfRangeException(nameof(kilogramsPerHorsePower));

            GrossMassKg = grossMassKg;
            DesignLimitKg = (decimal)propulsion.ConnectedHorsePower * kilogramsPerHorsePower;
            CurrentLimitKg = Math.Floor(propulsion.AvailableGearHorsePower * kilogramsPerHorsePower);
        }
    }
}
