using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Immutable local ammunition-feed configuration for one weapon type.
    /// A supply package must fit the feed format, ammunition compatibility
    /// and round capacity. This is not a storage-module definition.
    /// </summary>
    public sealed class WeaponMagazineDefinition
    {
        public string CompatibilityKey { get; }
        public string FeedFormatId { get; }
        public int CapacityRounds { get; }
        public int DefaultRoundsPerAction { get; }

        public WeaponMagazineDefinition(
            string compatibilityKey,
            string feedFormatId,
            int capacityRounds,
            int defaultRoundsPerAction)
        {
            if (string.IsNullOrWhiteSpace(compatibilityKey))
                throw new ArgumentException(
                    "Ammunition compatibility key is required.",
                    nameof(compatibilityKey));

            if (string.IsNullOrWhiteSpace(feedFormatId))
                throw new ArgumentException(
                    "Feed format is required.", nameof(feedFormatId));

            if (capacityRounds <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacityRounds));

            if (defaultRoundsPerAction <= 0 ||
                defaultRoundsPerAction > capacityRounds)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(defaultRoundsPerAction));
            }

            CompatibilityKey = compatibilityKey;
            FeedFormatId = feedFormatId;
            CapacityRounds = capacityRounds;
            DefaultRoundsPerAction = defaultRoundsPerAction;
        }
    }
}
