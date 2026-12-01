namespace BastionMarch.Simulation.Combat.Resources
{
    public enum WeaponCapacitorAllocationFailureReason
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
        AccumulatorKeyMissing,
        LocalWeaponMustNotUseLink,
        SharedConnectionMissing,
        SharedConnectionMismatch,
        SharedConnectionBroken,
        SourceModuleMissing,
        SourceModuleUnavailable,
        AccumulatorMissing,
        DischargeLimitExceeded,
        InsufficientEnergy,
        StateChanged,
        AlreadyCommitted
    }
}
