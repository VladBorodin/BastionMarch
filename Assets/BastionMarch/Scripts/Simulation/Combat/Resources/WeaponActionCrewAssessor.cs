using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Validates crew availability and calculates its performance.
    /// Understaffing reduces efficiency without blocking weapon actions.
    /// </summary>
    internal static class WeaponActionCrewAssessor
    {
        internal static WeaponActionCrewFailureReason Assess(
            Bastion bastion,
            WeaponActionResourceRequest request,
            WeaponMountState mount,
            BrigadeWorkProfileCatalog profiles,
            out int? gunneryEfficiencyPercent,
            out double? crewPerformanceRatio)
        {
            gunneryEfficiencyPercent = null;
            crewPerformanceRatio = null;

            int requiredGunners = mount.Definition.RequiredGunners;

            if (requiredGunners == 0)
            {
                return request.BrigadeId.HasValue
                    ? WeaponActionCrewFailureReason.CrewNotRequired
                    : WeaponActionCrewFailureReason.None;
            }

            if (!request.BrigadeId.HasValue)
                return WeaponActionCrewFailureReason.CrewRequired;

            Guid brigadeId = request.BrigadeId.Value;

            if (!bastion.TryGetBrigade(brigadeId, out var brigade))
                return WeaponActionCrewFailureReason.BrigadeNotFound;

            if (brigade.IsDisbanded)
                return WeaponActionCrewFailureReason.BrigadeDisbanded;

            if (!bastion.TryGetBrigadeLocation(brigadeId, out var location))
                return WeaponActionCrewFailureReason.BrigadeNotDeployed;

            if (location.Id != request.WeaponModuleId)
                return WeaponActionCrewFailureReason.BrigadeInOtherModule;

            var profile = profiles?.All.FirstOrDefault(item => item.BrigadeType == brigade.Type);

            if (profile == null)
                return WeaponActionCrewFailureReason.WorkProfileMissing;

            int affinity = profile.GetEfficiencyPercent(WorkType.Gunnery);

            double effectivePersonnel = ModuleWorkEfficiencyCalculator.CalculateBrigadeContribution(brigade, affinity);

            // Personnel above the nominal gun crew do not increase its output.
            double usefulPersonnelRatio = Math.Min(1.0, requiredGunners / (double)brigade.CurrentPersonnel);

            effectivePersonnel *= usefulPersonnelRatio;

            var staffing = bastion.CalculateModuleStaffing(location.Id);

            double overcrowdingMultiplier = ModuleWorkEfficiencyCalculator.CalculateOvercrowdingMultiplier(
                staffing.TotalOccupyingPersonnel,
                location.Definition.CrewRequirement.MaximumUsefulPersonnel);

            var workAssessment = new ModuleWorkTypeAssessment(
                WorkType.Gunnery,
                effectivePersonnel,
                minimumPersonnel: 0,
                optimalPersonnel: requiredGunners,
                maximumUsefulPersonnel: requiredGunners);

            gunneryEfficiencyPercent = affinity;
            crewPerformanceRatio = workAssessment.EfficiencyRatio * overcrowdingMultiplier;

            return WeaponActionCrewFailureReason.None;
        }
    }
}