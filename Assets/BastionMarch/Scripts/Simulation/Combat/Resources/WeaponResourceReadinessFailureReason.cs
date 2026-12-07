namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Only LOCAL resource/readiness assessment. Not a complete fire
    /// permission: crew, targeting, supply paths and competing consumers
    /// are checked by future systems.
    /// </summary>
    public enum WeaponResourceReadinessFailureReason
    {
        None,
        WeaponNotReady,
        ResourceProfileNotConfigured,
        MagazineNotConfigured,
        MagazineNotLoaded,
        InsufficientRounds,
        EnergySourceMissing,
        DischargeLimitExceeded,
        InsufficientEnergy,
        WeaponModuleMissing,
        WeaponModuleUnavailable,
        MountMissing,
        GridBudgetMissing,
        UnexpectedCapacitorLink,
        WeaponModuleCriticalDamage,
        AmmunitionDeliveryModeMismatch
    }
}
