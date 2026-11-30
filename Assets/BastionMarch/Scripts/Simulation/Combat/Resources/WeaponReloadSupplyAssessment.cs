using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Read-only delivery-mode decision. Does not grant an actual package,
    /// reserve a crew, or advance weapon reload progress.
    /// </summary>
    public sealed class WeaponReloadSupplyAssessment
    {
        public WeaponReloadSupplyMode? SelectedMode { get; }
        public int RequiredReloadPhases { get; }
        public WeaponReloadSupplyFailureReason FailureReason { get; }
        public bool IsAllowed => FailureReason == WeaponReloadSupplyFailureReason.None;

        private WeaponReloadSupplyAssessment(
            WeaponReloadSupplyMode? selectedMode,
            int requiredReloadPhases,
            WeaponReloadSupplyFailureReason failureReason)
        {
            SelectedMode = selectedMode;
            RequiredReloadPhases = requiredReloadPhases;
            FailureReason = failureReason;
        }

        internal static WeaponReloadSupplyAssessment Allowed(
            WeaponReloadSupplyMode mode,
            int phases)
        {
            if (phases < 0)
                throw new ArgumentOutOfRangeException(nameof(phases));

            return new WeaponReloadSupplyAssessment(
                mode, phases, WeaponReloadSupplyFailureReason.None);
        }

        internal static WeaponReloadSupplyAssessment Rejected(
            WeaponReloadSupplyFailureReason reason)
        {
            if (reason == WeaponReloadSupplyFailureReason.None)
                throw new ArgumentException(
                    "A failure result requires a failure reason.", nameof(reason));

            return new WeaponReloadSupplyAssessment(null, 0, reason);
        }
    }
}
