using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Read-only admission for this chassis. March, radio, an immediate shot and
    /// sustained firing are independent capabilities. Field recovery is a separate drill.
    /// </summary>
    public sealed class FirstMarchReadiness
    {
        private static readonly BrigadeWorkProfileCatalog Profiles = InitialBrigadeWorkProfiles.CreateCatalog();
        private readonly Dictionary<Guid, decimal> _driveOutput = new();
        public BastionDesignReport Design { get; }
        public bool CanMarch { get; }
        public bool CanCommunicate { get; }
        public bool CanFire { get; }
        public bool CanSustainFire { get; }
        public bool Automatic { get; }
        public bool HasPower { get; }
        public bool HasAir { get; }
        public bool HasFuel { get; }
        public int FuelPerPhase { get; }
        public bool HasCommand { get; }
        public bool HasHelm { get; }
        public bool HasTraction { get; }
        public int AirCapacity { get; }
        public int Personnel { get; }
        public decimal AvailableHorsePower { get; }

        /// <summary>Contribution at assessment time. Absent or disconnected drives contribute zero.</summary>
        public decimal DriveHorsePower(ModuleInstance drive) =>
            drive != null && _driveOutput.TryGetValue(drive.Id, out var output) ? output : 0m;

        internal static bool Intact(ModuleInstance module) => module != null &&
            module.ControlState == ModuleControlState.Friendly &&
            (module.TechnicalState == ModuleTechnicalState.Operational ||
             module.TechnicalState == ModuleTechnicalState.Damaged);

        internal FirstMarchReadiness(FirstMarchBattery battery, bool withdrawal = false)
        {
            var hull = battery.Hull;
            var posts = new List<BastionPostRequirement>();
            void RequirePost(ModuleInstance module, WorkType duty)
            {
                if (module == null || module.WorkingBrigadeIds.Count == 0)
                    posts.Add(new BastionPostRequirement(module?.Id ?? Guid.Empty, Guid.Empty, duty));
                else
                    foreach (var id in module.WorkingBrigadeIds.OrderBy(id => id))
                        posts.Add(new BastionPostRequirement(module.Id, id, duty));
            }
            RequirePost(battery.Headquarters, WorkType.Command);
            RequirePost(battery.Helm, WorkType.Driving);
            RequirePost(battery.Generator, WorkType.Engineering);
            var mission = new BastionMission(battery.Headquarters?.Id ?? Guid.Empty,
                posts: posts, requireMovement: true, grossMassKg: battery.LoadedMassKg,
                kilogramsPerHorsePower: FirstMarchBattery.KilogramsPerHorsePower);
            Design = BastionDesignValidator.Assess(hull, mission, battery.Catalog);

            bool Online(ModuleInstance module) => Intact(module) && Design.Power.Allocations.Any(a =>
                a.ModuleId == module.Id && a.EffectiveMode == ModulePowerMode.Active);
            bool Staffed(ModuleInstance module, WorkType duty) => Online(module) &&
                hull.CalculateModuleWorkEfficiency(module.Id, Profiles).Get(duty).IsMinimumMet;

            FuelPerPhase = withdrawal ? battery.WithdrawalFuelPerTurn : battery.FuelPerTurn;
            HasFuel = Intact(battery.Fuel) && battery.FuelUnits >= FuelPerPhase;
            HasPower = HasFuel && Online(battery.Fuel) && Staffed(battery.Generator, WorkType.Engineering);
            HasCommand = HasPower && Staffed(battery.Headquarters, WorkType.Command);
            HasHelm = HasPower && Staffed(battery.Helm, WorkType.Driving);
            CanCommunicate = HasPower && Staffed(battery.Radio, WorkType.Communications);
            Personnel = hull.CalculateCrewRosterSummary().TotalPersonnel;
            if (HasPower && Online(battery.Vent))
                AirCapacity = battery.Vent.Definition.GetFeatures<VentilationFeatureDefinition>()
                    .Single().SupportedPersonnelCapacity;
            HasAir = AirCapacity > 0 && Personnel <= AirCapacity;

            // This exercise cuts a critically damaged engine out of the transmission.
            // Older combat rules permit it to keep a fraction of its output.
            if (HasPower)
                foreach (var drive in battery.Drives)
                {
                    var engine = drive.Definition.GetFeatures<PropulsionFeatureDefinition>().Single();
                    if (!Online(drive) || !hull.HasRunningGear(drive.Id, engine.RunningGear.Kind))
                        continue;
                    var work = hull.CalculateModuleWorkEfficiency(drive.Id, Profiles);
                    var operation = ModuleOperationalEfficiencyCalculator.Calculate(drive, work, ModulePowerMode.Active);
                    decimal output = engine.HorsePower * Math.Min(1m, (decimal)operation.OverallEfficiencyRatio);
                    _driveOutput.Add(drive.Id, output);
                    AvailableHorsePower += output;
                }
            HasTraction = AvailableHorsePower * FirstMarchBattery.KilogramsPerHorsePower >= battery.LoadedMassKg;
            CanMarch = Design.CanDeploy && HasCommand && HasHelm && HasTraction && HasAir && Intact(battery.Shaft);

            // One relay cabinet controls one gun. It replaces the operators for this
            // readiness check only. No fictional brigade or free reload is created.
            Automatic = HasPower && Online(battery.Automation) && Online(battery.Gun);
            if (!HasCommand || !Online(battery.Gun) || (!Automatic && !Staffed(battery.Gun, WorkType.Gunnery)))
                return;

            bool CanSupply(int salvos)
            {
                var order = new BastionFireRequirement(battery.Gun.Id, "projectile", Guid.Empty, salvos,
                    battery.Package, battery.Line);
                bool supplied = true;
                BastionFireValidator.Assess(hull, new[] { order }, Math.Max(0L, Design.Power.PowerReserve),
                    (_, _) => supplied = false);
                return supplied;
            }

            CanSustainFire = Staffed(battery.Store, WorkType.Logistics) && CanSupply(5);
            CanFire = battery.Gun.TryGetWeaponMount("projectile", out var gun) &&
                gun.Magazine.RemainingRounds >= gun.Magazine.Definition.DefaultRoundsPerAction && CanSupply(1);
        }
    }
}
