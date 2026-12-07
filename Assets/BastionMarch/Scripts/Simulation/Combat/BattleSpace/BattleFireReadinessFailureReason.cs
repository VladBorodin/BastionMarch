namespace BastionMarch.Simulation.Combat
{
    public enum BattleFireReadinessFailureReason
    {
        None,
        WrongPhase,
        EmptyBatch,
        SourceMismatch,
        BudgetMissing,
        BudgetMismatch,
        BudgetClosed,
        DuplicateOrder,
        DuplicateMount,
        DuplicateBrigade,
        SpatialRejected,
        LocalOrderConflict,
        BrigadeNotInPlan,
        BrigadeReserved,
        MountReserved,
        ActionAlreadyExecuted,
        BrigadeAlreadyExecuted,
        ShotCountLimitReached,
        CrewNotReady,
        ResourcesNotReady,
        AimTargetMismatch
    }
}
