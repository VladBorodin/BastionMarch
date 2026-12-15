using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Bastions.Queries
{
    // Pure design queries: installed definitions only, including repeated instances.
    internal static class BastionDesignQueries
    {
        internal static BastionDesignStatistics CalculateDesignStatistics(IReadOnlyCollection<ModuleDefinition> definitions)
        {
            long occupiedCellCount = 0;

            long totalMassKg = 0;
            long totalCost = 0;
            long totalMaxDurability = 0;

            long totalIdlePowerConsumption = 0;
            long totalActivePowerConsumption = 0;
            long totalHeatGeneration = 0;

            long minimumPersonnel = 0;
            long optimalPersonnel = 0;
            long maximumUsefulPersonnel = 0;

            long totalHorsePower = 0;

            foreach (ModuleDefinition definition in definitions)
            {
                occupiedCellCount +=
                    definition.Size.CellCount;

                totalMassKg +=
                    definition.MassKg;

                totalCost +=
                    definition.Cost;

                totalMaxDurability +=
                    definition.MaxDurability;

                totalIdlePowerConsumption +=
                    definition.IdlePowerConsumption;

                totalActivePowerConsumption +=
                    definition.ActivePowerConsumption;

                totalHeatGeneration +=
                    definition.HeatGeneration;

                minimumPersonnel +=
                    definition.CrewRequirement.MinimumPersonnel;

                optimalPersonnel +=
                    definition.CrewRequirement.OptimalPersonnel;

                maximumUsefulPersonnel +=
                    definition.CrewRequirement.MaximumUsefulPersonnel;

                IReadOnlyList<PropulsionFeatureDefinition>
                    propulsionFeatures =
                        definition.GetFeatures<
                            PropulsionFeatureDefinition>();

                foreach (
                    PropulsionFeatureDefinition propulsion
                    in propulsionFeatures)
                {
                    totalHorsePower +=
                        propulsion.HorsePower;
                }
            }

            return new BastionDesignStatistics(
                moduleCount: definitions.Count,
                occupiedCellCount: checked((int)occupiedCellCount),
                totalMassKg: totalMassKg,
                totalCost: totalCost,
                totalMaxDurability: totalMaxDurability,
                totalIdlePowerConsumption:
                    totalIdlePowerConsumption,
                totalActivePowerConsumption:
                    totalActivePowerConsumption,
                totalHeatGeneration: totalHeatGeneration,
                minimumPersonnel: checked((int)minimumPersonnel),
                optimalPersonnel: checked((int)optimalPersonnel),
                maximumUsefulPersonnel: checked((int)maximumUsefulPersonnel),
                totalHorsePower: totalHorsePower);
        }

        internal static BastionPowerBalance CalculateDesignPowerBalance(IReadOnlyCollection<ModuleDefinition> definitions)
        {
            long totalPowerGeneration = 0;
            long totalIdlePowerDemand = 0;
            long totalActivePowerDemand = 0;

            foreach (ModuleDefinition definition in definitions)
            {
                totalIdlePowerDemand +=
                    definition.IdlePowerConsumption;

                totalActivePowerDemand +=
                    definition.ActivePowerConsumption;

                IReadOnlyList<PowerGenerationFeatureDefinition>
                    generationFeatures =
                        definition.GetFeatures<
                            PowerGenerationFeatureDefinition>();

                foreach (
                    PowerGenerationFeatureDefinition generation
                    in generationFeatures)
                {
                    totalPowerGeneration +=
                        generation.MaximumPowerOutput;
                }
            }

            return new BastionPowerBalance(
                totalPowerGeneration:
                    totalPowerGeneration,
                totalIdlePowerDemand:
                    totalIdlePowerDemand,
                totalActivePowerDemand:
                    totalActivePowerDemand);
        }

        internal static BastionCrewRequirements CalculateCrewRequirements(IReadOnlyCollection<ModuleDefinition> definitions)
        {
            var totals =
                new Dictionary<
                    WorkType,
                    (long Minimum, long Optimal, long MaximumUseful)>();

            foreach (ModuleDefinition definition in definitions)
            {
                foreach (
                    ModuleWorkRequirement requirement
                    in definition
                        .CrewRequirement
                        .WorkRequirements)
                {
                    if (!totals.TryGetValue(
                            requirement.WorkType,
                            out var current))
                    {
                        current = (0, 0, 0);
                    }

                    totals[requirement.WorkType] =
                    (
                        current.Minimum +
                            requirement.MinimumPersonnel,

                        current.Optimal +
                            requirement.OptimalPersonnel,

                        current.MaximumUseful +
                            requirement.MaximumUsefulPersonnel
                    );
                }
            }

            // Each requirement is non-negative and Minimum <= Optimal <= MaximumUseful.
            // Validate the aggregate before publishing summaries, even across different work types.
            if (totals.Values.Sum(item => item.MaximumUseful) > int.MaxValue)
                throw new OverflowException("Total crew requirements exceed Int32 capacity.");

            IEnumerable<WorkRequirementSummary> summaries =
                totals
                    .OrderBy(pair => pair.Key)
                    .Select(pair =>
                        new WorkRequirementSummary(
                            pair.Key,
                            checked((int)pair.Value.Minimum),
                            checked((int)pair.Value.Optimal),
                            checked((int)pair.Value.MaximumUseful)));

            return new BastionCrewRequirements(summaries);
        }

        internal static BastionCrewCapacity CalculateCrewCapacity(IReadOnlyCollection<ModuleDefinition> definitions)
        {
            long totalBerths = 0;
            long nominalAccommodationCapacity = 0;
            long emergencyAccommodationCapacity = 0;
            long ventilationPersonnelCapacity = 0;

            foreach (ModuleDefinition definition in definitions)
            {
                IReadOnlyList<CrewAccommodationFeatureDefinition>
                    accommodationFeatures =
                        definition.GetFeatures<
                            CrewAccommodationFeatureDefinition>();

                foreach (
                    CrewAccommodationFeatureDefinition accommodation
                    in accommodationFeatures)
                {
                    totalBerths +=
                        accommodation.BerthCount;

                    nominalAccommodationCapacity +=
                        accommodation.NominalPersonnelCapacity;

                    emergencyAccommodationCapacity +=
                        accommodation.EmergencyPersonnelCapacity;
                }

                IReadOnlyList<VentilationFeatureDefinition>
                    ventilationFeatures =
                        definition.GetFeatures<
                            VentilationFeatureDefinition>();

                foreach (
                    VentilationFeatureDefinition ventilation
                    in ventilationFeatures)
                {
                    ventilationPersonnelCapacity +=
                        ventilation.SupportedPersonnelCapacity;
                }
            }

            return new BastionCrewCapacity(
                checked((int)totalBerths),
                checked((int)nominalAccommodationCapacity),
                checked((int)emergencyAccommodationCapacity),
                checked((int)ventilationPersonnelCapacity));
        }
    }
}
