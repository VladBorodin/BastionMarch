namespace BastionMarch.Simulation.Combat.Resources
{
    public enum WeaponActionResourceBatchFailureReason
    {
        None,
        EmptyBatch,
        DuplicateRequest,
        DuplicateWeapon,
        ActionNotReady,
        ResourceBatchRejected,
        DirectGridBatchRejected,
        StateChanged,
        AlreadyCommitted,
        PhaseBudgetMissing,
        PhaseBudgetClosed,
        PhaseBudgetNotOwnedByBastion,
        WeaponActionAlreadyExecuted,
        ShotCountLimitReached,
        CrewNotReady,
        BattleAuthorityRequired
    }
}