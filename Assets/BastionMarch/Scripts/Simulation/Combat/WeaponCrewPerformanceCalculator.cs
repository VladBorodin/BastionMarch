using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    internal static class WeaponCrewPerformanceCalculator
    {
        internal const decimal MinimumWorkUnits = 0.01m;
        internal const decimal MaximumWorkUnits = 1.25m;

        internal static double Calculate(
            Bastion bastion,
            ModuleInstance module,
            WeaponMountState mount,
            Brigade brigade,
            int affinity)
        {
            int requiredGunners = mount.Definition.RequiredGunners;

            if (requiredGunners == 0)
                return 1.0;

            if (brigade.IsDisbanded)
                throw new InvalidOperationException("Disbanded brigade cannot operate a weapon.");

            if (brigade.WorkCapablePersonnel == 0)
                return 0.0;

            double effectivePersonnel = ModuleWorkEfficiencyCalculator.CalculateBrigadeContribution(brigade, affinity);

            // Cap the working pool, not the living occupants. This retains
            // the average contribution of capable crew without double-counting injuries.
            double usefulPersonnelRatio = Math.Min(1.0, requiredGunners / (double)brigade.WorkCapablePersonnel);

            effectivePersonnel *= usefulPersonnelRatio;

            var staffing = bastion.CalculateModuleStaffing(module.Id);

            double overcrowdingMultiplier = ModuleWorkEfficiencyCalculator.CalculateOvercrowdingMultiplier(
                staffing.TotalOccupyingPersonnel,
                module.Definition.CrewRequirement.MaximumUsefulPersonnel);

            var workAssessment = new ModuleWorkTypeAssessment(
                WorkType.Gunnery,
                effectivePersonnel,
                minimumPersonnel: 0,
                optimalPersonnel: requiredGunners,
                maximumUsefulPersonnel: requiredGunners);

            return workAssessment.EfficiencyRatio * overcrowdingMultiplier;
        }

        internal static decimal CalculateWorkUnits(
            Bastion bastion,
            ModuleInstance module,
            WeaponMountState mount,
            Brigade brigade,
            BrigadeWorkProfileCatalog profiles)
        {
            if (mount.Definition.RequiredGunners == 0)
                return 1m;

            var profile = profiles.GetRequired(brigade.Type);

            int affinity = profile.GetEfficiencyPercent(WorkType.Gunnery);

            double performance = Calculate(bastion, module, mount, brigade, affinity);

            decimal workUnits = (decimal)performance;

            return Math.Max(MinimumWorkUnits, Math.Min(MaximumWorkUnits, workUnits));
        }
    }
}