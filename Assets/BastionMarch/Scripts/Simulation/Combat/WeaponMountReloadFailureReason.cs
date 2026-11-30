namespace BastionMarch.Simulation.Combat
{
    public enum WeaponMountReloadFailureReason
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
        MountNotReloading,
        MountContested
    }
}
