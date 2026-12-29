using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Modules.Catalog
{
    /// <summary>First construction catalog. The two generic test engines remain in the legacy catalog.</summary>
    public static class GameModuleDefinitions
    {
        public static ModuleDefinitionCatalog CreateCatalog() => new ModuleDefinitionCatalog(new[]
        {
            InitialModuleDefinitions.CreateStandardGeneratorRoom(),
            InitialModuleDefinitions.CreateStandardRepairBay(),
            InitialModuleDefinitions.CreateStandardAmmoStorage(),
            InitialModuleDefinitions.CreateStandardCrewQuarters(),
            InitialModuleDefinitions.CreateStandardVentilation(),
            CreateTwoDeckShaft(),
            StandardArmamentDefinitions.CreateProjectilePlatform(),
            StandardArmamentDefinitions.CreateBeamPlatform(),
            StandardArmamentDefinitions.CreateCrewedTurretStation(),
            CreateDrive(ModuleDefinitionIds.TrackedMachineRoom, ModuleLocalizationKeys.TrackedDriveMotorName,
                RunningGearProfile.Tracked, "track", 1200),
            CreateDrive(ModuleDefinitionIds.WheeledMachineRoom, ModuleLocalizationKeys.WheeledDriveMotorName,
                RunningGearProfile.Wheeled, "wheel", 900),
            CreateDrive(ModuleDefinitionIds.WalkingMachineRoom, ModuleLocalizationKeys.WalkingDriveMotorName,
                RunningGearProfile.Walking, "leg", 900),
            CreateDrive(ModuleDefinitionIds.GravityMachineRoom, ModuleLocalizationKeys.GravityDriveMotorName,
                RunningGearProfile.Gravity, "gravity", 900)
        });

        // Shaft mass/cost and armament data preserve the reference layout measurements.
        private static ModuleDefinition CreateTwoDeckShaft() => new ModuleDefinition(
            ModuleDefinitionIds.TwoDeckCargoShaft, ModuleLocalizationKeys.CargoShaftName,
            ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 2),
            massKg: 1, cost: 1, maxDurability: 100, damagedDurabilityThreshold: 60,
            criticalDurabilityThreshold: 25, idlePowerConsumption: 0, activePowerConsumption: 0,
            heatGeneration: 0, crewRequirement: new CrewRequirement(0, 0, 0), features: null);

        // Provisional values for comparing layouts. Two cells still mean one motor, crew and connection.
        private static ModuleDefinition CreateDrive(string id, string name, RunningGearProfile gear,
            string socket, int horsePower) => new ModuleDefinition(
                id, name, ModuleCategory.Mobility, ModuleType.MachineRoom, gear.DriveSize,
                massKg: 18000 * gear.DriveSize.CellCount, cost: 1000 * gear.DriveSize.CellCount,
                maxDurability: 100, damagedDurabilityThreshold: 60, criticalDurabilityThreshold: 25,
                idlePowerConsumption: 1, activePowerConsumption: 4, heatGeneration: 12,
                crewRequirement: new CrewRequirement(new[]
                {
                    new ModuleWorkRequirement(WorkType.Mechanical, 2, 3, 4)
                }),
                features: new IModuleFeatureDefinition[]
                {
                    new PropulsionFeatureDefinition(horsePower, 20, 2, gear),
                    new ExteriorSocketFeatureDefinition(socket, ExteriorSocketFunction.RunningGearMount,
                        default, GridDirection.Down)
                });
    }
}
