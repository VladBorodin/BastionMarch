namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Read-only assessment of one intended weapon action.
    /// Preserves specific failure reasons from resource subsystems.
    /// Does not reserve resources or authorize firing.
    /// </summary>
    public sealed class WeaponActionResourceAssessment
    {
        public WeaponResourceReadinessFailureReason
            ResourceFailureReason { get; }

        public WeaponCapacitorAllocationFailureReason
            CapacitorFailureReason { get; }

        public WeaponDirectGridAllocationFailureReason
            DirectGridFailureReason { get; }

        public bool IsReady =>
            ResourceFailureReason ==
                WeaponResourceReadinessFailureReason.None &&
            CapacitorFailureReason ==
                WeaponCapacitorAllocationFailureReason.None &&
            DirectGridFailureReason ==
                WeaponDirectGridAllocationFailureReason.None;

        internal WeaponActionResourceAssessment(
            WeaponResourceReadinessFailureReason resourceFailureReason =
                WeaponResourceReadinessFailureReason.None,
            WeaponCapacitorAllocationFailureReason capacitorFailureReason =
                WeaponCapacitorAllocationFailureReason.None,
            WeaponDirectGridAllocationFailureReason directGridFailureReason =
                WeaponDirectGridAllocationFailureReason.None)
        {
            ResourceFailureReason = resourceFailureReason;
            CapacitorFailureReason = capacitorFailureReason;
            DirectGridFailureReason = directGridFailureReason;
        }
    }
}