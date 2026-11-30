using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Mutable stock of FULL supply packages for one installed ammo-storage module.
    /// No supply path, local magazine, reservations or Action Phase throughput yet.
    /// </summary>
    public sealed class AmmoStorageState
    {
        private readonly Dictionary<string, AmmoPackageDefinition> _knownPackages =
            new Dictionary<string, AmmoPackageDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _counts =
            new Dictionary<string, int>(StringComparer.Ordinal);

        public AmmoStorageFeatureDefinition Definition { get; }
        public int CapacityVolumeUnits => Definition.CapacityVolumeUnits;
        public int UsedVolumeUnits { get; private set; }
        public int FreeVolumeUnits => CapacityVolumeUnits - UsedVolumeUnits;

        public IReadOnlyList<string> StoredPackageIds =>
            _counts.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray();

        public AmmoStorageState(AmmoStorageFeatureDefinition definition)
        {
            Definition = definition ??
                throw new ArgumentNullException(nameof(definition));
        }

        public int GetFullPackageCount(string packageId)
        {
            if (string.IsNullOrWhiteSpace(packageId))
                throw new ArgumentException("Package id is required.", nameof(packageId));

            return _counts.TryGetValue(packageId, out int count) ? count : 0;
        }

        /// <summary>
        /// Return the exact registered definition for stocked full packages.
        /// Distinguishes stable identity from a same-ID but different object.
        /// </summary>
        public bool TryGetStoredFullPackage(
            string packageId, out AmmoPackageDefinition package)
        {
            if (string.IsNullOrWhiteSpace(packageId))
                throw new ArgumentException("Package id is required.", nameof(packageId));

            if (_counts.ContainsKey(packageId))
                return _knownPackages.TryGetValue(packageId, out package);

            package = null;
            return false;
        }

        public bool TryStoreFullPackages(AmmoPackageDefinition package, int count)
        {
            if (package == null)
                throw new ArgumentNullException(nameof(package));
            if (count <= 0)
                throw new ArgumentOutOfRangeException(nameof(count));

            // Never silently reinterpret existing stock using another definition
            // with the same stable package id, including after withdrawing all stock.
            if (_knownPackages.TryGetValue(package.Id, out AmmoPackageDefinition known) &&
                !ReferenceEquals(known, package))
            {
                throw new ArgumentException("Conflicting definition for package id.", nameof(package));
            }

            long requiredVolume = (long)package.PackageVolumeUnits * count;
            if (requiredVolume > FreeVolumeUnits)
                return false;

            int existing = GetFullPackageCount(package.Id);
            if (count > int.MaxValue - existing)
                return false;

            _knownPackages[package.Id] = package;
            _counts[package.Id] = existing + count;
            UsedVolumeUnits += (int)requiredVolume;
            return true;
        }

        public bool TryWithdrawFullPackages(string packageId, int count)
        {
            if (string.IsNullOrWhiteSpace(packageId))
                throw new ArgumentException("Package id is required.", nameof(packageId));
            if (count <= 0)
                throw new ArgumentOutOfRangeException(nameof(count));

            if (!_counts.TryGetValue(packageId, out int existing) || existing < count)
                return false;

            int remaining = existing - count;
            if (remaining == 0)
                _counts.Remove(packageId);
            else
                _counts[packageId] = remaining;

            UsedVolumeUnits -= _knownPackages[packageId].PackageVolumeUnits * count;
            return true;
        }
    }
}
