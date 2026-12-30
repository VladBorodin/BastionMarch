using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    public enum MarchChassis { Tracked, Wheeled, Walking, Gravity }

    // Numbering follows the design register. A role can have several implementations,
    // such as four kinds of running gear, or require a group of cooperating modules.
    public enum FirstMarchRole
    {
        Turret = 1, FixedGun, AirDefence, Embrasure, Headquarters, Helm, Radar, Scanner,
        Radio, Generator, Accumulator, Shield, Drive, Fuel, Ammunition, Cargo, Armoury,
        Workshop, Hospital, Ventilation, Quarters, Garage, Hangar, Drones, Shaft
    }

    public enum FirstMarchScope
    {
        Planned,       // No working module in this construction catalog.
        Connection,   // Only the turret's crew station and sockets.
        Station,      // Fitted and reachable. Wider subsystem still pending.
        Assessed      // A capability or constraint checked by this exercise.
    }

    public readonly struct FirstMarchRoleCard
    {
        public FirstMarchRole Role { get; }
        public FirstMarchScope Scope { get; }
        public string DefinitionId { get; }
        public WorkType? Duty { get; }
        public bool RequiredForMarch { get; }

        internal FirstMarchRoleCard(FirstMarchRole role, FirstMarchScope scope = FirstMarchScope.Planned,
            string id = null, WorkType? duty = null, bool required = false)
        {
            Role = role;
            Scope = scope;
            DefinitionId = id;
            Duty = duty;
            RequiredForMarch = required;
        }
    }

    /// <summary>Exercise-local additions. No mutation of the baseline construction catalog.</summary>
    public static class FirstMarchCatalog
    {
        public const string HeadquartersId = "march.headquarters";
        public const string HelmId = "march.helm";
        public const string RadioId = "march.radio";
        public const string GeneratorId = "march.generator";
        public const string VentId = "march.vent";
        public const string FuelId = "march.fuel";
        public const string ShaftId = "march.shaft";
        public const string HospitalId = "march.hospital";
        public const string AutomationId = "march.automation";
        public const string AccessId = "march.access";

        public static IReadOnlyList<FirstMarchRoleCard> Roles { get; } = RolesFor(MarchChassis.Tracked);

        public static string DriveId(MarchChassis chassis) => chassis switch
        {
            MarchChassis.Tracked => ModuleDefinitionIds.TrackedMachineRoom,
            MarchChassis.Wheeled => ModuleDefinitionIds.WheeledMachineRoom,
            MarchChassis.Walking => ModuleDefinitionIds.WalkingMachineRoom,
            MarchChassis.Gravity => ModuleDefinitionIds.GravityMachineRoom,
            _ => throw new ArgumentOutOfRangeException(nameof(chassis))
        };

        public static IReadOnlyList<FirstMarchRoleCard> RolesFor(MarchChassis chassis) => Array.AsReadOnly(new[]
        {
            new FirstMarchRoleCard(FirstMarchRole.Turret, FirstMarchScope.Connection,
                ModuleDefinitionIds.CrewedTurretStation, WorkType.Gunnery),
            new FirstMarchRoleCard(FirstMarchRole.FixedGun, FirstMarchScope.Assessed,
                ModuleDefinitionIds.ProjectileWeaponPlatform, WorkType.Gunnery),
            new FirstMarchRoleCard(FirstMarchRole.AirDefence),
            new FirstMarchRoleCard(FirstMarchRole.Embrasure),
            new FirstMarchRoleCard(FirstMarchRole.Headquarters, FirstMarchScope.Assessed,
                HeadquartersId, WorkType.Command, true),
            new FirstMarchRoleCard(FirstMarchRole.Helm, FirstMarchScope.Assessed,
                HelmId, WorkType.Driving, true),
            new FirstMarchRoleCard(FirstMarchRole.Radar),
            new FirstMarchRoleCard(FirstMarchRole.Scanner),
            new FirstMarchRoleCard(FirstMarchRole.Radio, FirstMarchScope.Assessed, RadioId, WorkType.Communications),
            new FirstMarchRoleCard(FirstMarchRole.Generator, FirstMarchScope.Assessed,
                GeneratorId, WorkType.Engineering, true),
            new FirstMarchRoleCard(FirstMarchRole.Accumulator),
            new FirstMarchRoleCard(FirstMarchRole.Shield),
            new FirstMarchRoleCard(FirstMarchRole.Drive, FirstMarchScope.Assessed,
                DriveId(chassis), WorkType.Mechanical, true),
            new FirstMarchRoleCard(FirstMarchRole.Fuel, FirstMarchScope.Assessed, FuelId, required: true),
            new FirstMarchRoleCard(FirstMarchRole.Ammunition, FirstMarchScope.Assessed,
                ModuleDefinitionIds.StandardAmmoStorage, WorkType.Logistics),
            new FirstMarchRoleCard(FirstMarchRole.Cargo),
            new FirstMarchRoleCard(FirstMarchRole.Armoury),
            new FirstMarchRoleCard(FirstMarchRole.Workshop, FirstMarchScope.Station,
                ModuleDefinitionIds.StandardRepairBay, WorkType.Mechanical),
            new FirstMarchRoleCard(FirstMarchRole.Hospital, FirstMarchScope.Station, HospitalId, WorkType.Medical),
            new FirstMarchRoleCard(FirstMarchRole.Ventilation, FirstMarchScope.Assessed, VentId, required: true),
            new FirstMarchRoleCard(FirstMarchRole.Quarters, FirstMarchScope.Station, ModuleDefinitionIds.StandardCrewQuarters),
            new FirstMarchRoleCard(FirstMarchRole.Garage),
            new FirstMarchRoleCard(FirstMarchRole.Hangar),
            new FirstMarchRoleCard(FirstMarchRole.Drones),
            new FirstMarchRoleCard(FirstMarchRole.Shaft, FirstMarchScope.Assessed, ShaftId, required: true)
        });

        public static ModuleDefinitionCatalog Create()
        {
            var local = new[]
            {
                Room(HeadquartersId, ModuleCategory.Command, ModuleType.CommandPost, 2, 8000, 3,
                    Post(WorkType.Command)),
                Room(HelmId, ModuleCategory.Mobility, ModuleType.CommandPost, 2, 7000, 3,
                    Post(WorkType.Driving)),
                Room(RadioId, ModuleCategory.Command, ModuleType.CommandPost, 1, 6000, 2,
                    Post(WorkType.Communications)),
                Room(HospitalId, ModuleCategory.Medical, ModuleType.MedicalBay, 2, 9000, 3,
                    Post(WorkType.Medical)),
                Room(GeneratorId, ModuleCategory.Power, ModuleType.GeneratorRoom, 2, 24000, 3,
                    Post(WorkType.Engineering, 2, 4, 6), new PowerGenerationFeatureDefinition(80, 30)),
                Room(VentId, ModuleCategory.CrewSupport, ModuleType.Ventilation, 2, 14000, 10,
                    null, new VentilationFeatureDefinition(48, 16, 20)),
                // Fuel transfer pumps use the machinery exclusion zone, without a propulsion feature.
                Room(FuelId, ModuleCategory.Logistics, ModuleType.MachineRoom, 2, 14000, 1),
                Room(AutomationId, ModuleCategory.Combat, ModuleType.CommandPost, 1, 5000, 4),
                Room(AccessId, ModuleCategory.Structure, ModuleType.Corridor, 1, 1000, 0),
                Room(ShaftId, ModuleCategory.Logistics, ModuleType.CargoShaft, 1, 4000, 0)
            };
            return new ModuleDefinitionCatalog(GameModuleDefinitions.CreateCatalog().All.Select(MarchDrive).Concat(local));
        }

        // The second cell houses a control station and transmission, not a second
        // complete engine. Preserve the construction catalog outside these drills.
        private static ModuleDefinition MarchDrive(ModuleDefinition source)
        {
            int consumption = source.Id switch
            {
                ModuleDefinitionIds.WheeledMachineRoom => 16,
                // Three drives plus the generator draw 174 at 8.53 units per
                // phase. This preserves the 882-unit road range of the walker.
                ModuleDefinitionIds.WalkingMachineRoom => 48,
                ModuleDefinitionIds.GravityMachineRoom => 36,
                _ => 0
            };
            if (consumption == 0)
                return source;
            var features = source.Features.Select(feature => feature is PropulsionFeatureDefinition motor
                ? new PropulsionFeatureDefinition(motor.HorsePower, consumption, motor.BaseWearPerTurn, motor.RunningGear)
                : feature);
            return new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.Size.Width == 2 ? 24000 : source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration, source.CrewRequirement, features);
        }

        private static CrewRequirement Post(WorkType work, int minimum = 1, int optimum = 3, int maximum = 4) =>
            new CrewRequirement(new[] { new ModuleWorkRequirement(work, minimum, optimum, maximum) });

        private static ModuleDefinition Room(string id, ModuleCategory category, ModuleType type, int width,
            int massKg, int draw, CrewRequirement job = null, params IModuleFeatureDefinition[] features) =>
            new ModuleDefinition(id, "module." + id, category, type,
                new GridSize(width, type == ModuleType.CargoShaft ? 4 : 1), massKg, massKg / 10,
                100, 60, 25, draw > 0 ? 1 : 0, draw, draw, job ?? new CrewRequirement(0, 0, 0), features);
    }
}
