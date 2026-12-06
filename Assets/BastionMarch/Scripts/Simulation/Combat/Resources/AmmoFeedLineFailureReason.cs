namespace BastionMarch.Simulation.Combat.Resources
{
    public enum AmmoFeedLineFailureReason
    {
        None,
        SourceModuleMissing,
        DestinationModuleMissing,
        SourceHasNoAmmoStorage,
        DestinationMountMissing,
        DestinationHasNoMagazine,
        RouteStartNotInSource,
        RouteEndNotInDestination,
        RouteCrossesMissingModule,
        LineDamaged,
        PackageUnavailable,
        PackageDefinitionMismatch,
        DestinationCannotAcceptPackage,
        SourceModuleUnavailable,
        DestinationModuleUnavailable,
        RouteCrossesUnavailableModule
    }
}
