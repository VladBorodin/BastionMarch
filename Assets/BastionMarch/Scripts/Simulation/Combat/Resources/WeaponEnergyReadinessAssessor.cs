using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Checks the energy SOURCE of a mounted weapon without changing the world.
    ///
    /// DirectGrid requires a power-active module AND a pulse grant supplied by
    /// a future real phase allocator. The caller must not invent that grant.
    /// This assessor does not allocate/consume grid energy or reserve anything.
    ///
    /// LocalAccumulator binds by key to an accumulator in the SAME module.
    /// Stored charge can remain available after the grid goes offline; recharge
    /// from a real generator is a separate, not-yet-integrated operation.
    ///
    /// This is NOT a complete fire permission: it does not check crew, ammo,
    /// targeting, damage, pulse contention or commit a weapon attack.
    /// </summary>
    public static class WeaponEnergyReadinessAssessor
    {
        public static WeaponEnergyReadinessFailureReason Assess(
            ModuleInstance weaponModule,
            string mountKey,
            long grantedGridPulseEnergyUnits = 0)
        {
            if (weaponModule == null)
                throw new ArgumentNullException(nameof(weaponModule));
            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException(
                    "Mount key is required.", nameof(mountKey));
            if (grantedGridPulseEnergyUnits < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(grantedGridPulseEnergyUnits));

            if (!weaponModule.TryGetWeaponMount(
                    mountKey, out WeaponMountState mount))
            {
                return WeaponEnergyReadinessFailureReason.MountMissing;
            }

            WeaponMountFeatureDefinition weapon = mount.Definition;
            long pulse = weapon.EnergyPerShot;

            switch (weapon.EnergySupplyMode)
            {
                case WeaponEnergySupplyMode.None:
                    return WeaponEnergyReadinessFailureReason.None;

                case WeaponEnergySupplyMode.DirectGrid:
                    if (weaponModule.EffectivePowerMode != ModulePowerMode.Active)
                    {
                        return WeaponEnergyReadinessFailureReason.GridNotActive;
                    }
                    if (grantedGridPulseEnergyUnits < pulse)
                    {
                        return WeaponEnergyReadinessFailureReason
                            .InsufficientGridPulseGrant;
                    }
                    return WeaponEnergyReadinessFailureReason.None;

                case WeaponEnergySupplyMode.LocalAccumulator:
                    if (string.IsNullOrWhiteSpace(weapon.EnergyAccumulatorKey))
                    {
                        // Older definitions are still usable through the
                        // legacy assessor that accepts an explicit accumulator.
                        return WeaponEnergyReadinessFailureReason
                            .AccumulatorKeyNotConfigured;
                    }
                    if (!weaponModule.TryGetEnergyAccumulator(
                            weapon.EnergyAccumulatorKey,
                            out EnergyAccumulatorState accumulator))
                    {
                        return WeaponEnergyReadinessFailureReason.AccumulatorMissing;
                    }
                    if (pulse > accumulator.Definition.MaxDischargeUnitsPerAction)
                    {
                        return WeaponEnergyReadinessFailureReason
                            .AccumulatorDischargeLimitExceeded;
                    }
                    if (pulse > accumulator.StoredEnergyUnits)
                    {
                        return WeaponEnergyReadinessFailureReason
                            .InsufficientAccumulatorCharge;
                    }
                    return WeaponEnergyReadinessFailureReason.None;

                case WeaponEnergySupplyMode.SharedAccumulator:
                    // A remote source must be checked through an explicit
                    // WeaponCapacitorLink by WeaponCapacitorPulseAllocation.
                    // Do not assume every capacitor room powers every weapon.
                    return WeaponEnergyReadinessFailureReason
                        .SharedAccumulatorConnectionRequired;

                default:
                    throw new InvalidOperationException(
                        "Unsupported weapon energy supply mode.");
            }
        }
    }
}
