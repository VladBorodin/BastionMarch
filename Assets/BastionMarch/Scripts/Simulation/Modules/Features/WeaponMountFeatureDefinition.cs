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

        public int RequiredGunners { get; }

        public int PreparationPhases { get; }

        public int AimingPhases { get; }

        public int ReloadPhases { get; }

        public int CooldownPhases { get; }

        // Импульсный расход, не постоянное питание модуля.
        public int EnergyPerShot { get; }

        // Optional configured ammunition feed; energy-only mounts use null.
        public WeaponMagazineDefinition Magazine { get; }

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
            WeaponMagazineDefinition magazine = null)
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

            MountKey = mountKey;
            WeaponTypeId = weaponTypeId;
            DeliveryMode = deliveryMode;
            RequiredGunners = requiredGunners;
            PreparationPhases = preparationPhases;
            AimingPhases = aimingPhases;
            ReloadPhases = reloadPhases;
            CooldownPhases = cooldownPhases;
            EnergyPerShot = energyPerShot;
            Magazine = magazine;
        }
    }
}
