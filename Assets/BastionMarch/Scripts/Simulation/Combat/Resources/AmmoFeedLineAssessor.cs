using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Validates a concrete, ceiling-mounted feed line and estimates the travel
    /// time of one full package. The line can cross module boundaries without
    /// crew doors; every route cell must currently belong to an installed module.
    /// Assessment must be repeated before a future delivery commit.
    /// </summary>
    public static class AmmoFeedLineAssessor
    {
        public static AmmoFeedLineAssessment Assess(
            BastionGrid grid,
            AmmoFeedLineState line,
            AmmoPackageDefinition package)
        {
            if (grid == null)
                throw new ArgumentNullException(nameof(grid));
            if (line == null)
                throw new ArgumentNullException(nameof(line));
            if (package == null)
                throw new ArgumentNullException(nameof(package));

            AmmoFeedLineDefinition definition = line.Definition;
            if (!grid.TryGetModule(definition.SourceModuleId, out ModuleInstance source))
                return Reject(AmmoFeedLineFailureReason.SourceModuleMissing);
            if (!grid.TryGetModule(definition.DestinationModuleId, out ModuleInstance target))
                return Reject(AmmoFeedLineFailureReason.DestinationModuleMissing);
            if (!IsAvailable(source))
                return Reject(AmmoFeedLineFailureReason.SourceModuleUnavailable);
            if (!IsAvailable(target))
                return Reject(AmmoFeedLineFailureReason.DestinationModuleUnavailable);
            if (source.AmmoStorage == null)
                return Reject(AmmoFeedLineFailureReason.SourceHasNoAmmoStorage);
            if (!target.TryGetWeaponMount(definition.DestinationMountKey, out WeaponMountState mount))
                return Reject(AmmoFeedLineFailureReason.DestinationMountMissing);
            if (mount.Magazine == null)
                return Reject(AmmoFeedLineFailureReason.DestinationHasNoMagazine);

            int last = definition.RouteCells.Count - 1;
            if (!grid.TryGetModuleAt(definition.RouteCells[0], out ModuleInstance start) ||
                start.Id != source.Id)
                return Reject(AmmoFeedLineFailureReason.RouteStartNotInSource);
            if (!grid.TryGetModuleAt(definition.RouteCells[last], out ModuleInstance end) ||
                end.Id != target.Id)
                return Reject(AmmoFeedLineFailureReason.RouteEndNotInDestination);

            for (int i = 1; i < last; i++)
            {
                if (!grid.TryGetModuleAt(definition.RouteCells[i], out ModuleInstance intermediate))
                    return Reject(AmmoFeedLineFailureReason.RouteCrossesMissingModule);
                if (!IsAvailable(intermediate))
                    return Reject(AmmoFeedLineFailureReason.RouteCrossesUnavailableModule);
            }

            if (!line.IsOperational)
                return Reject(AmmoFeedLineFailureReason.LineDamaged);
            if (!source.AmmoStorage.TryGetStoredFullPackage(package.Id, out AmmoPackageDefinition stored))
                return Reject(AmmoFeedLineFailureReason.PackageUnavailable);
            if (!ReferenceEquals(stored, package))
                return Reject(AmmoFeedLineFailureReason.PackageDefinitionMismatch);
            if (!mount.Magazine.CanInstallFullPackage(package))
                return Reject(AmmoFeedLineFailureReason.DestinationCannotAcceptPackage);

            return new AmmoFeedLineAssessment(
                AmmoFeedLineFailureReason.None, definition.DeliveryPhases);
        }

        // The feed line has its own damage state. Damaged or critical modules
        // remain traversable for a working line, but destroyed or non-friendly
        // compartments cannot support an automatic ammunition transfer.
        private static bool IsAvailable(ModuleInstance module) =>
            module.TechnicalState != ModuleTechnicalState.Destroyed &&
            module.ControlState == ModuleControlState.Friendly;

        private static AmmoFeedLineAssessment Reject(AmmoFeedLineFailureReason reason) =>
            new AmmoFeedLineAssessment(reason, 0);
    }
}
