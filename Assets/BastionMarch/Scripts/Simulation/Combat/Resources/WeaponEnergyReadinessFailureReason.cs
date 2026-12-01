namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Read-only, LOCAL energy source check. None means only the energy side
    /// is ready, not that a complete firing order is authorized.
    /// </summary>
    public enum WeaponEnergyReadinessFailureReason
    {
        None,
        MountMissing,
        GridNotActive,
        InsufficientGridPulseGrant,
        AccumulatorKeyNotConfigured,
        AccumulatorMissing,
        InsufficientAccumulatorCharge,
        AccumulatorDischargeLimitExceeded,
        SharedAccumulatorConnectionRequired
    }
}
