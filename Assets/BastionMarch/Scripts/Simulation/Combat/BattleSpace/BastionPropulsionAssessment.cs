using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules.Features;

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
        public decimal AvailableHorsePower { get; }
        public decimal MovementRatio => InstalledHorsePower == 0 ? 0m : Math.Min(1m, AvailableHorsePower / InstalledHorsePower);
        public bool CanMove => AvailableHorsePower > 0m;

        private BastionPropulsionAssessment(long installedHorsePower, decimal availableHorsePower)
        {
            InstalledHorsePower = installedHorsePower;
            AvailableHorsePower = availableHorsePower;
        }

        public static BastionPropulsionAssessment Calculate(Bastion bastion, BrigadeWorkProfileCatalog profiles)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (profiles == null)
                throw new ArgumentNullException(nameof(profiles));

            long installed = 0;
            decimal available = 0m;

            foreach (var module in bastion.Modules.OrderBy(item => item.Id))
            {
                long nominal = module.Definition.GetFeatures<PropulsionFeatureDefinition>()
                    .Sum(feature => (long)feature.HorsePower);

                if (nominal == 0)
                    continue;

                installed = checked(installed + nominal);
                var operational = bastion.CalculateModuleOperationalAssessment(module.Id, profiles);

                if (operational.CanPerformActiveWork)
                    available += nominal * (decimal)operational.OverallEfficiencyRatio;
            }

            return new BastionPropulsionAssessment(installed, available);
        }
    }
}
