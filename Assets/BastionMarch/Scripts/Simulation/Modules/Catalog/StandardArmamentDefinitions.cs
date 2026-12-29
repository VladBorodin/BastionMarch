using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Modules.Catalog
{
    /// <summary>
    /// Бортовые установки и снабжение. Навесное оборудование, запас пакетов
    /// и маршрут подачи задаёт чертёж конкретного бастиона.
    /// </summary>
    public static class StandardArmamentDefinitions
    {
        private const string ProjectileCompatibility = "projectile.standard";
        private const string ProjectileFeedFormat = "feed.projectile.standard";
        private const int PackageRounds = 8;
        private const int CrewSize = 3;

        public static ModuleDefinition CreateProjectilePlatform()
        {
            var mount = new WeaponMountFeatureDefinition(
                mountKey: "projectile",
                weaponTypeId: "weapon.projectile.standard",
                deliveryMode: WeaponDeliveryMode.DirectProjectile,
                requiredGunners: CrewSize,
                preparationPhases: 1,
                aimingPhases: 1,
                reloadPhases: 2,
                cooldownPhases: 0,
                energyPerShot: 0,
                magazine: new WeaponMagazineDefinition(ProjectileCompatibility, ProjectileFeedFormat,
                    capacityRounds: PackageRounds, defaultRoundsPerAction: 2),
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 150m, 30m),
                impactProfile: new WeaponImpactProfile(2, 0, 0),
                aimSector: new WeaponAimSector(0m, 45m),
                accuracyProfile: new WeaponAccuracyProfile(0m));

            return CreatePlatform(ModuleDefinitionIds.ProjectileWeaponPlatform,
                ModuleLocalizationKeys.ProjectileWeaponPlatformName, mount);
        }

        public static ModuleDefinition CreateBeamPlatform()
        {
            var mount = new WeaponMountFeatureDefinition(
                mountKey: "beam",
                weaponTypeId: "weapon.beam.standard",
                deliveryMode: WeaponDeliveryMode.InstantBeam,
                requiredGunners: CrewSize,
                preparationPhases: 1,
                aimingPhases: 1,
                reloadPhases: 0,
                cooldownPhases: 2,
                energyPerShot: 1,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 150m),
                impactProfile: new WeaponImpactProfile(0, 0, 2),
                aimSector: new WeaponAimSector(0m, 45m),
                accuracyProfile: new WeaponAccuracyProfile(0m));

            return CreatePlatform(ModuleDefinitionIds.BeamWeaponPlatform,
                ModuleLocalizationKeys.BeamWeaponPlatformName, mount);
        }

        // The station supplies the roof connection and crew access. It cannot itself fire.
        public static ModuleDefinition CreateCrewedTurretStation() =>
            CreateStation(ModuleDefinitionIds.CrewedTurretStation, ModuleLocalizationKeys.CrewedTurretStationName,
                CrewSize, new ExteriorSocketFeatureDefinition("turret", ExteriorSocketFunction.WeaponMount,
                    default, GridDirection.Up),
                new ExteriorSocketFeatureDefinition("ladder", ExteriorSocketFunction.InfantryHatch,
                    default, GridDirection.Up));

        public static AmmoPackageDefinition CreateProjectilePackage()
        {
            // Снаряд переопределяет только доставку. Воздействие и точность даёт установка.
            var round = new AmmunitionDefinition("ammunition.projectile.standard", ProjectileCompatibility,
                volumePerRoundUnits: 1m, massPerRoundGrams: 1, costPerRound: 0,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 110m, 30m));
            return new AmmoPackageDefinition("package.projectile.standard", round,
                roundsPerPackage: PackageRounds, packageVolumeUnits: 8, fullPackageMassGrams: 8,
                fullPackageCost: 0, feedFormatId: ProjectileFeedFormat);
        }

        private static ModuleDefinition CreatePlatform(string id, string nameKey, WeaponMountFeatureDefinition mount)
        {
            var socket = new ExteriorSocketFeatureDefinition("front", ExteriorSocketFunction.WeaponMount,
                default, GridDirection.Right, mount.MountKey, new ExteriorWeaponLaunchAnchor(1.5m, 0.5m));
            return CreateStation(id, nameKey, mount.RequiredGunners, mount, socket);
        }

        private static ModuleDefinition CreateStation(string id, string nameKey, int gunners,
            params IModuleFeatureDefinition[] features)
        {
            var jobs = new CrewRequirement(new[]
            {
                new ModuleWorkRequirement(WorkType.Gunnery, 1, gunners, gunners)
            });

            // Масса, цена и тепло пока сохраняют контрольные значения чертежей 8×2.
            return new ModuleDefinition(id, nameKey, ModuleCategory.Combat, ModuleType.WeaponPlatform,
                new GridSize(1, 1), massKg: 0, cost: 0, maxDurability: 100,
                damagedDurabilityThreshold: 60, criticalDurabilityThreshold: 25,
                idlePowerConsumption: 0, activePowerConsumption: 0, heatGeneration: 0,
                crewRequirement: jobs, features: features);
        }
    }
}
