using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only current propulsion capacity, using existing module operational assessments.
    /// The movement ratio is a provisional fraction of the configured scenario envelope,
    /// not a conversion from horsepower to speed or a terrain model.
    /// </summary>
    public sealed class BastionPropulsionAssessment
    {
        public long InstalledHorsePower { get; }
        /// <summary>Only drives connected to typed external gear can support a load in the constructor.</summary>
        public long ConnectedHorsePower { get; }
        public decimal AvailableGearHorsePower { get; }
        /// <summary>Combat power also includes independent motors from pre-catalog scenarios.</summary>
        public decimal AvailableHorsePower { get; }
        public decimal MovementRatio => InstalledHorsePower == 0 ? 0m : Math.Min(1m, AvailableHorsePower / InstalledHorsePower);
        public bool CanMove => AvailableHorsePower > 0m;

        private BastionPropulsionAssessment(long installedHorsePower, long connectedHorsePower,
            decimal availableGearHorsePower, decimal independentHorsePower)
        {
            InstalledHorsePower = installedHorsePower;
            ConnectedHorsePower = connectedHorsePower;
            AvailableGearHorsePower = availableGearHorsePower;
            AvailableHorsePower = availableGearHorsePower + independentHorsePower;
        }

        public static BastionPropulsionAssessment Calculate(Bastion bastion, BrigadeWorkProfileCatalog profiles)
        {
            return Calculate(bastion, profiles, null);
        }

        internal static BastionPropulsionAssessment Calculate(Bastion bastion, BrigadeWorkProfileCatalog profiles,
            BastionPowerDistributionResult distribution)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (profiles == null)
                throw new ArgumentNullException(nameof(profiles));

            var allocations = distribution?.Allocations.ToDictionary(item => item.ModuleId);
            long installed = 0;
            long connected = 0;
            decimal availableGear = 0m;
            decimal independent = 0m;

            foreach (var module in bastion.Modules.OrderBy(item => item.Id))
            {
                var motors = module.Definition.GetFeatures<PropulsionFeatureDefinition>();
                if (motors.Count == 0)
                    continue;

                long nominal = motors.Sum(feature => (long)feature.HorsePower);
                installed = checked(installed + nominal);
                var gear = motors[0].RunningGear;
                if (gear != null)
                {
                    if (!bastion.HasRunningGear(module.Id, gear.Kind))
                        continue;
                    connected = checked(connected + nominal);
                }
                ModuleOperationalAssessment operational;

                if (allocations == null)
                {
                    operational = bastion.CalculateModuleOperationalAssessment(module.Id, profiles);
                }
                else
                {
                    allocations.TryGetValue(module.Id, out ModulePowerAllocation allocation);
                    var work = bastion.CalculateModuleWorkEfficiency(module.Id, profiles);
                    operational = ModuleOperationalEfficiencyCalculator.Calculate(module, work,
                        Bastion.ResolveProjectedPowerMode(module, allocation));
                }

                if (operational.CanPerformActiveWork)
                {
                    decimal efficiency = (decimal)operational.OverallEfficiencyRatio;
                    if (gear == null)
                        independent += nominal * efficiency;
                    else
                        availableGear += nominal * Math.Min(1m, efficiency);
                }
            }

            return new BastionPropulsionAssessment(installed, connected, availableGear, independent);
        }
    }
}
