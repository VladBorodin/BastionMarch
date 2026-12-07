using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Immutable description of one consumable round, not of its transport package.
    /// Volume may be fractional; a belt box still occupies one full package volume.
    /// </summary>
    public sealed class AmmunitionDefinition
    {
        public string Id { get; }
        public string CompatibilityKey { get; }
        public decimal VolumePerRoundUnits { get; }
        public int MassPerRoundGrams { get; }
        public int CostPerRound { get; }

        // Optional delivery override for a compatible weapon.
        public WeaponDeliveryProfile DeliveryProfile { get; }

        public WeaponImpactProfile ImpactProfile { get; }

        public WeaponAccuracyProfile AccuracyProfile { get; }

        public AmmunitionDefinition(
            string id,
            string compatibilityKey,
            decimal volumePerRoundUnits,
            int massPerRoundGrams,
            int costPerRound,
            WeaponDeliveryProfile deliveryProfile = null,
            WeaponImpactProfile impactProfile = null,
            WeaponAccuracyProfile accuracyProfile = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Ammunition id is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(compatibilityKey))
                throw new ArgumentException("Compatibility key is required.", nameof(compatibilityKey));
            if (volumePerRoundUnits <= 0m)
                throw new ArgumentOutOfRangeException(nameof(volumePerRoundUnits));
            if (massPerRoundGrams <= 0)
                throw new ArgumentOutOfRangeException(nameof(massPerRoundGrams));
            if (costPerRound < 0)
                throw new ArgumentOutOfRangeException(nameof(costPerRound));

            Id = id;
            CompatibilityKey = compatibilityKey;
            VolumePerRoundUnits = volumePerRoundUnits;
            MassPerRoundGrams = massPerRoundGrams;
            CostPerRound = costPerRound;
            DeliveryProfile = deliveryProfile;
            ImpactProfile = impactProfile;
            AccuracyProfile = accuracyProfile;
        }
    }
}
