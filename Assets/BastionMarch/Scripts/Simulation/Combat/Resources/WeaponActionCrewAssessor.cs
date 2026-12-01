using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Read-only crew validation for an installed weapon action.
    /// The caller validates weapon identity and module availability.
    /// </summary>
    internal static class WeaponActionCrewAssessor
    {
        internal static WeaponActionCrewFailureReason Assess(
            Bastion bastion,
            WeaponActionResourceRequest request,
            WeaponMountState mount,
            BrigadeWorkProfileCatalog profiles,
            out int? gunneryEfficiencyPercent)
        {
            gunneryEfficiencyPercent = null;

            int requiredGunners = mount.Definition.RequiredGunners;

            if (requiredGunners == 0)
            {
                return request.BrigadeId.HasValue
                    ? WeaponActionCrewFailureReason.CrewNotRequired
                    : WeaponActionCrewFailureReason.None;
            }

            if (!request.BrigadeId.HasValue)
                return WeaponActionCrewFailureReason.CrewRequired;

            var brigadeId = request.BrigadeId.Value;

            if (!bastion.TryGetBrigade(brigadeId, out var brigade))
                return WeaponActionCrewFailureReason.BrigadeNotFound;

            if (brigade.IsDisbanded)
                return WeaponActionCrewFailureReason.BrigadeDisbanded;

            if (!bastion.TryGetBrigadeLocation(brigadeId, out var location))
                return WeaponActionCrewFailureReason.BrigadeNotDeployed;

            if (location.Id != request.WeaponModuleId)
                return WeaponActionCrewFailureReason.BrigadeInOtherModule;

            if (brigade.CurrentPersonnel < requiredGunners)
                return WeaponActionCrewFailureReason.InsufficientPersonnel;

            var profile = profiles?.All.FirstOrDefault(
                item => item.BrigadeType == brigade.Type);

            if (profile == null)
                return WeaponActionCrewFailureReason.WorkProfileMissing;

            int efficiency = profile.GetEfficiencyPercent(WorkType.Gunnery);

            if (efficiency <= 0)
                return WeaponActionCrewFailureReason.InsufficientGunneryAffinity;

            gunneryEfficiencyPercent = efficiency;

            return WeaponActionCrewFailureReason.None;
        }
    }
}