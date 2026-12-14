namespace BastionMarch.Simulation.Combat.Resources
{
    public enum WeaponDirectGridAllocationFailureReason
    {
        None,
        EmptyBatch,
        DuplicateRequest,
        DuplicateWeapon,
        WeaponModuleMissing,
        WeaponModuleUnavailable,
        MountMissing,
        WeaponNotReady,
        UnsupportedEnergyMode,
        GridNotActive,
        InsufficientEnergy,
        BudgetClosed,
        AlreadyAllocated,
        AlreadyCommitted,
        StateChanged,
        BudgetNotOwnedByBastion,
        BattleAuthorityRequired
    }
}