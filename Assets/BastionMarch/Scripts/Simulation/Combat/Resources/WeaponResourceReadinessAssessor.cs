using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Legacy local resource assessment.
    /// The caller supplies an already validated accumulator.
    /// </summary>
    public static class WeaponResourceReadinessAssessor
    {
        public static WeaponResourceReadinessFailureReason Assess(
            WeaponMountState mount,
            EnergyAccumulatorState accumulator = null,
            int? requestedRounds = null)
        {
            var reason = AssessMountAndAmmunition(
                mount, requestedRounds);

            if (reason != WeaponResourceReadinessFailureReason.None)
                return reason;

            long energyNeeded = mount.Definition.EnergyPerShot;

            if (energyNeeded > 0)
            {
                if (accumulator == null)
                {
                    return WeaponResourceReadinessFailureReason
                        .EnergySourceMissing;
                }

                if (energyNeeded >
                    accumulator.Definition.MaxDischargeUnitsPerAction)
                {
                    return WeaponResourceReadinessFailureReason
                        .DischargeLimitExceeded;
                }

                if (energyNeeded > accumulator.StoredEnergyUnits)
                {
                    return WeaponResourceReadinessFailureReason
                        .InsufficientEnergy;
                }
            }

            return WeaponResourceReadinessFailureReason.None;
        }

        internal static WeaponResourceReadinessFailureReason
            AssessMountAndAmmunition(
                WeaponMountState mount,
                int? requestedRounds)
        {
            ValidateAmmunitionInput(mount, requestedRounds);
            if (!mount.IsReadyToFire)
            {
                return WeaponResourceReadinessFailureReason
                    .WeaponNotReady;
            }

            return AssessAmmunitionCore(mount, requestedRounds);
        }

        /// <summary>
        /// Only the configured ammunition/resource-profile check, independent
        /// of the mount's preparation stage. Does not assess pulse energy,
        /// reserve rounds or imply permission to fire.
        /// </summary>
        public static WeaponResourceReadinessFailureReason AssessAmmunition(
            WeaponMountState mount, int? requestedRounds = null)
        {
            ValidateAmmunitionInput(mount, requestedRounds);
            return AssessAmmunitionCore(mount, requestedRounds);
        }

        private static void ValidateAmmunitionInput(WeaponMountState mount, int? requestedRounds)
        {
            if (mount == null)
                throw new ArgumentNullException(nameof(mount));

            if (requestedRounds.HasValue && requestedRounds.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(requestedRounds));
        }

        private static WeaponResourceReadinessFailureReason AssessAmmunitionCore(
            WeaponMountState mount, int? requestedRounds)
        {
            WeaponMagazineState magazine = mount.Magazine;

            if (magazine == null &&
                mount.Definition.EnergyPerShot == 0)
            {
                return WeaponResourceReadinessFailureReason
                    .ResourceProfileNotConfigured;
            }

            if (magazine == null && requestedRounds.HasValue)
            {
                return WeaponResourceReadinessFailureReason
                    .MagazineNotConfigured;
            }

            if (magazine != null)
            {
                int requiredRounds = requestedRounds ??
                    magazine.Definition.DefaultRoundsPerAction;

                if (!magazine.IsLoaded)
                {
                    return WeaponResourceReadinessFailureReason
                        .MagazineNotLoaded;
                }

                if (!magazine.CanSupplyRounds(requiredRounds))
                {
                    return WeaponResourceReadinessFailureReason
                        .InsufficientRounds;
                }

                var delivery = magazine.InstalledPackage.Ammunition.DeliveryProfile;
                if (delivery != null && delivery.Mode != mount.Definition.DeliveryMode)
                    return WeaponResourceReadinessFailureReason.AmmunitionDeliveryModeMismatch;
            }

            return WeaponResourceReadinessFailureReason.None;
        }
    }
}