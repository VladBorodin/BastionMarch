using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Read-only snapshot of a weapon's LOCAL ammunition and pulse-energy
    /// readiness. The provided accumulator is assumed to have a VALID
    /// local connection. Routing, simultaneous allocation and actual firing
    /// are deliberately not implemented here.
    /// </summary>
    public static class WeaponResourceReadinessAssessor
    {
        public static WeaponResourceReadinessFailureReason Assess(
            WeaponMountState mount,
            EnergyAccumulatorState accumulator = null,
            int? requestedRounds = null)
        {
            if (mount == null)
                throw new ArgumentNullException(nameof(mount));

            if (requestedRounds.HasValue && requestedRounds.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(requestedRounds));

            if (!mount.IsReadyToFire)
                return WeaponResourceReadinessFailureReason.WeaponNotReady;

            WeaponMagazineState magazine = mount.Magazine;
            long energyNeeded = mount.Definition.EnergyPerShot;

            if (magazine == null && energyNeeded == 0)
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
            }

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
    }
}
