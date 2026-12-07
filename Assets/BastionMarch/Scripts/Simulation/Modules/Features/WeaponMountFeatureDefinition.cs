using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Modules.Features
{
    /// <summary>
    /// Неизменяемые характеристики оружейной установки.
    ///
    /// Текущее состояние установки будет храниться
    /// отдельно от определения модуля.
    /// </summary>
    public sealed class WeaponMountFeatureDefinition
        : IModuleFeatureDefinition
    {
        // Уникальное место установки внутри типа модуля.
        public string MountKey { get; }

        // Идентификатор типа оружия.
        public string WeaponTypeId { get; }

        public WeaponDeliveryMode DeliveryMode { get; }

        // Null preserves legacy definitions until their delivery is configured.
        public WeaponDeliveryProfile DeliveryProfile { get; }

        public WeaponImpactProfile ImpactProfile { get; }

        public WeaponAccuracyProfile AccuracyProfile { get; }

        public WeaponAimSector AimSector { get; }
        public WeaponAimModes AimModes { get; }

        public bool SupportsAimKind(BattleAimKind kind)
        {
            switch (kind)
            {
                case BattleAimKind.ParticipantLocalPoint:
                case BattleAimKind.WorldPoint:
                    return (AimModes & WeaponAimModes.Point) != 0;
                case BattleAimKind.WorldArea:
                    return (AimModes & WeaponAimModes.Area) != 0;
                default:
                    return false;
            }
        }

        public int RequiredGunners { get; }

        public int PreparationPhases { get; }

        public int AimingPhases { get; }

        public int ReloadPhases { get; }

        public int CooldownPhases { get; }

        // Импульсный расход, не постоянное питание модуля.
        public int EnergyPerShot { get; }

        // The source is independent of EnergyPerShot (pulse size).
        // Missing optional mode preserves legacy accumulator semantics.
        public WeaponEnergySupplyMode EnergySupplyMode { get; }
        public string EnergyAccumulatorKey { get; }

        // Optional configured ammunition feed; energy-only mounts use null.
        public WeaponMagazineDefinition Magazine { get; }

        // Manual ammunition fallback when mechanized delivery is unavailable.
        // Does not permit manual charging of an energy accumulator.
        public bool CanReloadManually { get; }
        public int ManualReloadPhases { get; }

        public WeaponMountFeatureDefinition(
            string mountKey,
            string weaponTypeId,
            WeaponDeliveryMode deliveryMode,
            int requiredGunners,
            int preparationPhases,
            int aimingPhases,
            int reloadPhases,
            int cooldownPhases,
            int energyPerShot,
            WeaponMagazineDefinition magazine = null,
            bool canReloadManually = false,
            int manualReloadPhases = 0,
            WeaponEnergySupplyMode? energySupplyMode = null,
            string energyAccumulatorKey = null,
            WeaponDeliveryProfile deliveryProfile = null,
            WeaponImpactProfile impactProfile = null,
            WeaponAimSector aimSector = null,
            WeaponAimModes aimModes = WeaponAimModes.PointAndArea,
            WeaponAccuracyProfile accuracyProfile = null)
        {
            if (string.IsNullOrWhiteSpace(mountKey))
                throw new ArgumentException(
                    "Mount key is required.", nameof(mountKey));

            if (string.IsNullOrWhiteSpace(weaponTypeId))
                throw new ArgumentException(
                    "Weapon type id is required.", nameof(weaponTypeId));

            if (!Enum.IsDefined(
                    typeof(WeaponDeliveryMode), deliveryMode))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(deliveryMode));
            }

            if (deliveryProfile != null && deliveryProfile.Mode != deliveryMode)
                throw new ArgumentException("Delivery profile must match the mount delivery mode.", nameof(deliveryProfile));

            if (aimModes == 0 || (aimModes & ~WeaponAimModes.PointAndArea) != 0)
                throw new ArgumentOutOfRangeException(nameof(aimModes));

            if (requiredGunners < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(requiredGunners));

            if (preparationPhases < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(preparationPhases));

            if (aimingPhases < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(aimingPhases));

            if (reloadPhases < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(reloadPhases));

            if (cooldownPhases < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(cooldownPhases));

            if (energyPerShot < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(energyPerShot));

            if (manualReloadPhases < 0)
                throw new ArgumentOutOfRangeException(nameof(manualReloadPhases));

            if (canReloadManually && magazine == null)
                throw new ArgumentException(
                    "Manual ammunition reload requires a magazine profile.",
                    nameof(canReloadManually));

            if (canReloadManually && manualReloadPhases == 0)
                throw new ArgumentOutOfRangeException(nameof(manualReloadPhases));

            if (!canReloadManually && manualReloadPhases != 0)
                throw new ArgumentException(
                    "A manual reload duration requires manual reload capability.",
                    nameof(manualReloadPhases));

            if (energySupplyMode.HasValue &&
                !Enum.IsDefined(typeof(WeaponEnergySupplyMode),
                    energySupplyMode.Value))
            {
                throw new ArgumentOutOfRangeException(nameof(energySupplyMode));
            }

            WeaponEnergySupplyMode resolvedEnergyMode = energySupplyMode ??
                (energyPerShot > 0
                    ? WeaponEnergySupplyMode.LocalAccumulator
                    : WeaponEnergySupplyMode.None);

            if (energyPerShot == 0 &&
                resolvedEnergyMode != WeaponEnergySupplyMode.None)
            {
                throw new ArgumentException(
                    "A pulse-energy supply requires positive EnergyPerShot.",
                    nameof(energySupplyMode));
            }

            if (energyPerShot > 0 &&
                resolvedEnergyMode == WeaponEnergySupplyMode.None)
            {
                throw new ArgumentException(
                    "A weapon with pulse demand requires an energy source.",
                    nameof(energySupplyMode));
            }

            if (energyAccumulatorKey != null &&
                string.IsNullOrWhiteSpace(energyAccumulatorKey))
            {
                throw new ArgumentException(
                    "An accumulator key cannot be blank.",
                    nameof(energyAccumulatorKey));
            }

            if (resolvedEnergyMode != WeaponEnergySupplyMode.LocalAccumulator &&
                resolvedEnergyMode != WeaponEnergySupplyMode.SharedAccumulator &&
                energyAccumulatorKey != null)
            {
                throw new ArgumentException(
                    "Only accumulator-powered weapons can bind an accumulator.",
                    nameof(energyAccumulatorKey));
            }

            // Explicit new capacitor definitions must choose the matching
            // accumulator. Unbound legacy definitions remain valid for the
            // original WeaponResourceReadinessAssessor API.
            if ((energySupplyMode == WeaponEnergySupplyMode.LocalAccumulator ||
                 energySupplyMode == WeaponEnergySupplyMode.SharedAccumulator) &&
                energyAccumulatorKey == null)
            {
                throw new ArgumentException(
                    "An explicit local accumulator mode requires its key.",
                    nameof(energyAccumulatorKey));
            }

            MountKey = mountKey;
            WeaponTypeId = weaponTypeId;
            DeliveryMode = deliveryMode;
            DeliveryProfile = deliveryProfile;
            ImpactProfile = impactProfile;
            AccuracyProfile = accuracyProfile;
            AimSector = aimSector;
            AimModes = aimModes;
            RequiredGunners = requiredGunners;
            PreparationPhases = preparationPhases;
            AimingPhases = aimingPhases;
            ReloadPhases = reloadPhases;
            CooldownPhases = cooldownPhases;
            EnergyPerShot = energyPerShot;
            Magazine = magazine;
            CanReloadManually = canReloadManually;
            ManualReloadPhases = manualReloadPhases;
            EnergySupplyMode = resolvedEnergyMode;
            EnergyAccumulatorKey = energyAccumulatorKey;
        }
    }
}
