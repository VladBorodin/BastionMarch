namespace BastionMarch.Simulation.Combat.Resources
{
    public enum AmmoFeedDeliveryStatus
    {
        Progressed,
        Delivered,
        Blocked,
        WarehouseThroughputExceeded,
        ResourceCommitRejected,
        PhaseAlreadyProcessed,
        EarlierPhase,
        NotActive,
        UnknownJob
    }

    public enum AmmoFeedDeliveryStartFailureReason
    {
        None,
        InvalidLine,
        PackageUnavailable,
        LineBusy,
        MagazineBusy,
        PackageReserved,
        LineDefinitionConflict,
        PackageExceedsWarehouseThroughput,
        PlanningNotActive
    }
}
