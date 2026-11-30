using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Immutable, full physical supply package: shell, magazine, belt box or canister.
    /// A box of 2000 rounds is ONE package, not 2000 warehouse entries.
    /// </summary>
    public sealed class AmmoPackageDefinition
    {
        public string Id { get; }
        public AmmunitionDefinition Ammunition { get; }
        public int RoundsPerPackage { get; }
        public int PackageVolumeUnits { get; }
        public long FullPackageMassGrams { get; }
        public long FullPackageCost { get; }
        public string FeedFormatId { get; }

        public AmmoPackageDefinition(
            string id,
            AmmunitionDefinition ammunition,
            int roundsPerPackage,
            int packageVolumeUnits,
            long fullPackageMassGrams,
            long fullPackageCost,
            string feedFormatId)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Package id is required.", nameof(id));
            Ammunition = ammunition ??
                throw new ArgumentNullException(nameof(ammunition));
            if (roundsPerPackage <= 0)
                throw new ArgumentOutOfRangeException(nameof(roundsPerPackage));
            if (packageVolumeUnits <= 0)
                throw new ArgumentOutOfRangeException(nameof(packageVolumeUnits));
            if (fullPackageMassGrams <= 0)
                throw new ArgumentOutOfRangeException(nameof(fullPackageMassGrams));
            if (fullPackageCost < 0)
                throw new ArgumentOutOfRangeException(nameof(fullPackageCost));
            if (string.IsNullOrWhiteSpace(feedFormatId))
                throw new ArgumentException("Feed format id is required.", nameof(feedFormatId));

            // Avoid overflowing decimal multiplication for pathological input values.
            if (ammunition.VolumePerRoundUnits >
                (decimal)packageVolumeUnits / roundsPerPackage)
            {
                throw new ArgumentException(
                    "Package volume cannot be smaller than its ammunition volume.",
                    nameof(packageVolumeUnits));
            }

            if (fullPackageMassGrams <
                (long)ammunition.MassPerRoundGrams * roundsPerPackage)
            {
                throw new ArgumentException(
                    "Full package mass cannot be smaller than its ammunition mass.",
                    nameof(fullPackageMassGrams));
            }

            Id = id;
            Ammunition = ammunition;
            RoundsPerPackage = roundsPerPackage;
            PackageVolumeUnits = packageVolumeUnits;
            FullPackageMassGrams = fullPackageMassGrams;
            FullPackageCost = fullPackageCost;
            FeedFormatId = feedFormatId;
        }
    }
}
