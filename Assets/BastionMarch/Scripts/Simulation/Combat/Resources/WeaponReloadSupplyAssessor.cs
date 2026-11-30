using System;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Chooses the configured ammunition-reload route and its duration.
    /// The caller must independently verify a real route, crew, package,
    /// access to the mount, and energy requirements (if any).
    /// No world mutation and no implicit cargo/energy teleportation.
    /// </summary>
    public static class WeaponReloadSupplyAssessor
    {
        public static WeaponReloadSupplyAssessment Assess(
            WeaponMountFeatureDefinition weapon,
            bool mechanizedDeliveryAvailable,
            bool manualDeliveryAvailable)
        {
            if (weapon == null)
                throw new ArgumentNullException(nameof(weapon));

            if (weapon.Magazine == null)
            {
                return WeaponReloadSupplyAssessment.Rejected(
                    WeaponReloadSupplyFailureReason.AmmunitionFeedNotConfigured);
            }

            if (mechanizedDeliveryAvailable)
            {
                return WeaponReloadSupplyAssessment.Allowed(
                    WeaponReloadSupplyMode.Mechanized,
                    weapon.ReloadPhases);
            }

            if (!weapon.CanReloadManually)
            {
                return WeaponReloadSupplyAssessment.Rejected(
                    WeaponReloadSupplyFailureReason.ManualReloadNotSupported);
            }

            if (!manualDeliveryAvailable)
            {
                return WeaponReloadSupplyAssessment.Rejected(
                    WeaponReloadSupplyFailureReason.ManualDeliveryUnavailable);
            }

            return WeaponReloadSupplyAssessment.Allowed(
                WeaponReloadSupplyMode.Manual,
                weapon.ManualReloadPhases);
        }
    }
}
