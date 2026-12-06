using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// One local, installed ammunition package for a weapon mount.
    /// A 2000-round belt box is one package, with rounds spent from it.
    /// This state does not transfer packages from an AmmoStorageState
    /// and must not be interpreted as a complete fire transaction.
    /// </summary>
    public sealed class WeaponMagazineState
    {
        public WeaponMagazineDefinition Definition { get; }
        public AmmoPackageDefinition InstalledPackage { get; private set; }
        public int RemainingRounds { get; private set; }
        public bool IsLoaded => InstalledPackage != null;
        public bool IsEmpty => !IsLoaded || RemainingRounds == 0;

        public WeaponMagazineState(WeaponMagazineDefinition definition)
        {
            Definition = definition ??
                throw new ArgumentNullException(nameof(definition));
        }

        /// <summary>
        /// Accept a FULL physical package handed over by a future
        /// logistics transaction. Does not withdraw anything from a store.
        /// The supplying subsystem must establish package ownership.
        /// </summary>
        /// <summary>Read-only validation of a full supply package.</summary>
        public bool CanInstallFullPackage(AmmoPackageDefinition package)
        {
            if (package == null)
                throw new ArgumentNullException(nameof(package));

            // An exhausted container is replaced only when a compatible full
            // package is actually installed. Never discard remaining rounds.
            return IsEmpty &&
                string.Equals(
                    package.Ammunition.CompatibilityKey,
                    Definition.CompatibilityKey,
                    StringComparison.Ordinal) &&
                string.Equals(
                    package.FeedFormatId,
                    Definition.FeedFormatId,
                    StringComparison.Ordinal) &&
                package.RoundsPerPackage <= Definition.CapacityRounds;
        }

        public bool TryInstallFullPackage(AmmoPackageDefinition package)
        {
            if (!CanInstallFullPackage(package))
                return false;

            InstalledPackage = package;
            RemainingRounds = package.RoundsPerPackage;
            return true;
        }

        /// <summary>
        /// Read-only ammunition check for one future burst/action.
        /// </summary>
        public bool CanSupplyRounds(int rounds)
        {
            if (rounds <= 0)
                throw new ArgumentOutOfRangeException(nameof(rounds));

            return IsLoaded && rounds <= RemainingRounds;
        }

        /// <summary>
        /// Standalone domain consumption only: no shot or execution tick.
        /// Future fire allocation must commit this together with energy.
        /// </summary>
        public bool TryConsumeRounds(int rounds)
        {
            if (!CanSupplyRounds(rounds))
                return false;

            RemainingRounds -= rounds;
            return true;
        }

        /// <summary>
        /// Remove exhausted container. Partially used packages cannot be
        /// removed/repacked in the first version, preventing free refills.
        /// </summary>
        public bool TryRemoveEmptyPackage()
        {
            if (!IsLoaded || RemainingRounds != 0)
                return false;

            InstalledPackage = null;
            return true;
        }
    }
}
