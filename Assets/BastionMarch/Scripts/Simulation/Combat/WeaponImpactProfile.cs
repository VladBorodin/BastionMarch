using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable, abstract game effect components. Values describe one round,
    /// or one action for ammunition-free weapons. They are not damage results,
    /// physical energy, penetration or resource costs.
    /// </summary>
    public sealed class WeaponImpactProfile
    {
        public long KineticUnits { get; }
        public long ExplosiveUnits { get; }
        public long ThermalUnits { get; }

        public WeaponImpactProfile(long kineticUnits, long explosiveUnits, long thermalUnits)
        {
            if (kineticUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(kineticUnits));
            if (explosiveUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(explosiveUnits));
            if (thermalUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(thermalUnits));
            if (kineticUnits == 0 && explosiveUnits == 0 && thermalUnits == 0)
                throw new ArgumentException("At least one game effect component must be positive.");

            KineticUnits = kineticUnits;
            ExplosiveUnits = explosiveUnits;
            ThermalUnits = thermalUnits;
        }
    }
}
