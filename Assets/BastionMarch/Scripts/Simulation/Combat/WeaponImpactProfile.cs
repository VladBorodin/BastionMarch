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
        // Explicit game-space radius. Missing is not a default or a zero-size effect.
        public decimal? ExplosiveRadius { get; }
        // Optional explicit accounting metadata, not an additional effect.
        public BattleInteriorEffectBudget InteriorEffectBudget { get; }

        public WeaponImpactProfile(long kineticUnits, long explosiveUnits, long thermalUnits,
            decimal? explosiveRadius = null, BattleInteriorEffectBudget interiorEffectBudget = null)
        {
            if (kineticUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(kineticUnits));
            if (explosiveUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(explosiveUnits));
            if (thermalUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(thermalUnits));
            if (kineticUnits == 0 && explosiveUnits == 0 && thermalUnits == 0)
                throw new ArgumentException("At least one game effect component must be positive.");
            if (explosiveRadius.HasValue && explosiveRadius.Value <= 0m)
                throw new ArgumentOutOfRangeException(nameof(explosiveRadius));
            if (explosiveRadius.HasValue && explosiveUnits == 0L)
                throw new ArgumentException("An explosive radius requires an explosive component.", nameof(explosiveRadius));

            if (interiorEffectBudget != null && (explosiveUnits == 0L ||
                interiorEffectBudget.TotalUnits != explosiveUnits))
                throw new ArgumentException("Interior allocation must match a positive area budget.", nameof(interiorEffectBudget));

            KineticUnits = kineticUnits;
            ExplosiveUnits = explosiveUnits;
            ThermalUnits = thermalUnits;
            ExplosiveRadius = explosiveRadius;
            InteriorEffectBudget = interiorEffectBudget;
        }
    }
}
