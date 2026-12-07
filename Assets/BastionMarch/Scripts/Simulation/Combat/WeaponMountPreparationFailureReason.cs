namespace BastionMarch.Simulation.Combat
{
    public enum WeaponMountPreparationFailureReason
    {
        None,
        BrigadeNotFound,
        BrigadeDisbanded,
        BrigadeNotDeployed,
        BrigadeInOtherModule,
        ModuleNotFound,
        ModuleDestroyed,
        ModuleNotFriendlyControlled,
        WeaponMountNotFound,
        InsufficientPersonnel,
        MountUnavailable,
        MountContested,
        UnsupportedAimKind
    }
}
