namespace BastionMarch.Simulation.Bastions
{
    public enum ModulePlacementFailureReason
    {
        None,
        OutOfBounds,
        Occupied,
        OutsideHull,
        LocalShieldCoverageUnavailable,
        ShieldInstallationLimitExceeded
    }
}