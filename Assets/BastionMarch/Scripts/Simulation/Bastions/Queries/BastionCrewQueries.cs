using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions.Queries
{
    // Read-only crew queries. The aggregate supplies lookup access, never its mutable registry.
    internal static class BastionCrewQueries
    {
        internal static ModuleStaffingAssessment CalculateModuleStaffing(
            ModuleInstance module, Func<Guid, Brigade> findBrigade)
        {
            int occupyingBrigadeCount = 0;
            int workingBrigadeCount = 0;

            int totalOccupyingPersonnel = 0;
            int totalWorkingPersonnel = 0;

            long totalExperience = 0;
            long totalMorale = 0;
            long totalFatigue = 0;

            foreach (
                Guid brigadeId
                in module.OccupyingBrigadeIds)
            {
                Brigade brigade = findBrigade(brigadeId);
                if (brigade == null ||
                    brigade.IsDisbanded)
                {
                    continue;
                }

                occupyingBrigadeCount++;
                totalOccupyingPersonnel +=
                    brigade.CurrentPersonnel;
            }

            foreach (
                Guid brigadeId
                in module.WorkingBrigadeIds)
            {
                Brigade brigade = findBrigade(brigadeId);
                if (brigade == null ||
                    brigade.WorkCapablePersonnel == 0)
                {
                    continue;
                }

                workingBrigadeCount++;

                int personnel =
                    brigade.WorkCapablePersonnel;

                totalWorkingPersonnel +=
                    personnel;

                totalExperience +=
                    (long)brigade.Experience *
                    personnel;

                totalMorale +=
                    (long)brigade.Morale *
                    personnel;

                totalFatigue +=
                    (long)brigade.Fatigue *
                    personnel;
            }

            int averageExperience =
                totalWorkingPersonnel > 0
                    ? (int)(
                        totalExperience /
                        totalWorkingPersonnel)
                    : 0;

            int averageMorale =
                totalWorkingPersonnel > 0
                    ? (int)(
                        totalMorale /
                        totalWorkingPersonnel)
                    : 0;

            int averageFatigue =
                totalWorkingPersonnel > 0
                    ? (int)(
                        totalFatigue /
                        totalWorkingPersonnel)
                    : 0;

            CrewRequirement requirement =
                module.Definition.CrewRequirement;

            return new ModuleStaffingAssessment(
                moduleId: module.Id,
                occupyingBrigadeCount:
                    occupyingBrigadeCount,
                workingBrigadeCount:
                    workingBrigadeCount,
                totalOccupyingPersonnel:
                    totalOccupyingPersonnel,
                totalWorkingPersonnel:
                    totalWorkingPersonnel,
                minimumPersonnel:
                    requirement.MinimumPersonnel,
                optimalPersonnel:
                    requirement.OptimalPersonnel,
                maximumUsefulPersonnel:
                    requirement.MaximumUsefulPersonnel,
                averageExperience:
                    averageExperience,
                averageMorale:
                    averageMorale,
                averageFatigue:
                    averageFatigue);
        }

        internal static BastionCrewRosterSummary CalculateCrewRosterSummary(IEnumerable<Brigade> brigades)
        {
            IEnumerable<BrigadeTypePersonnelSummary> summaries =
                brigades
                    .Where(brigade => !brigade.IsDisbanded)
                    .GroupBy(brigade => brigade.Type)
                    .OrderBy(group => group.Key)
                    .Select(group =>
                        new BrigadeTypePersonnelSummary(
                            brigadeType: group.Key,
                            brigadeCount: group.Count(),
                            personnel: group.Sum(
                                brigade => brigade.CurrentPersonnel)));

            return new BastionCrewRosterSummary(summaries);
        }

        internal static ModuleWorkEfficiencyAssessment CalculateModuleWorkEfficiency(
            ModuleInstance module, Func<Guid, Brigade> findBrigade,
            BrigadeWorkProfileCatalog profileCatalog)
        {
            List<Brigade> workingBrigades =
                module.WorkingBrigadeIds
                    .Select(findBrigade)
                    .Where(brigade =>
                        brigade != null &&
                        !brigade.IsDisbanded)
                    .ToList();

            int totalOccupyingPersonnel =
                module.OccupyingBrigadeIds
                    .Select(findBrigade)
                    .Where(brigade =>
                        brigade != null &&
                        !brigade.IsDisbanded)
                    .Sum(brigade =>
                        brigade.CurrentPersonnel);

            return ModuleWorkEfficiencyCalculator.Calculate(
                module,
                workingBrigades,
                totalOccupyingPersonnel,
                profileCatalog);
        }

        internal static ModuleOperationalAssessment CalculateModuleOperationalAssessment(
            ModuleInstance module, Func<Guid, Brigade> findBrigade,
            BrigadeWorkProfileCatalog profileCatalog)
        {
            ModuleWorkEfficiencyAssessment workEfficiency =
                CalculateModuleWorkEfficiency(
                    module,
                    findBrigade,
                    profileCatalog);

            return ModuleOperationalEfficiencyCalculator.Calculate(
                module,
                workEfficiency);
        }
    }
}
