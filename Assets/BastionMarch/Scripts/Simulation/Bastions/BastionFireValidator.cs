using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Bastions
{
    public enum BastionFireIssueCode
    {
        None,
        ModuleMissing,
        MountMissing,
        DuplicateMount,
        WeaponUnavailable,
        ExteriorConnectionMissing,
        UnsupportedWeapon,
        InsufficientGridReserve,
        MissingResupply,
        InvalidFeedRoute,
        DamagedFeedLine,
        DuplicateFeedLine,
        SourceUnavailable,
        IncompatiblePackage,
        MagazineRemainder,
        InsufficientStock,
        PackageExceedsThroughput
    }

    /// <summary>
    /// Pre-mission resource check for projectile guns and direct-grid beams.
    /// The first salvo is simultaneous. Later salvos can wait for replenishment
    /// and a fresh phase with the same power reserve. Does not check a deadline,
    /// current-turn reservations, crew readiness or a particular target.
    /// </summary>
    public static class BastionFireValidator
    {
        public static void Assess(Bastion hull, IReadOnlyList<BastionFireRequirement> orders, long reserve,
            Action<BastionFireIssueCode, Guid> reject)
        {
            if (hull == null) throw new ArgumentNullException(nameof(hull));
            if (orders == null) throw new ArgumentNullException(nameof(orders));
            if (reserve < 0) throw new ArgumentOutOfRangeException(nameof(reserve));
            if (reject == null) throw new ArgumentNullException(nameof(reject));

            var mounts = new HashSet<(Guid Module, string Mount)>();
            var lines = new HashSet<string>(StringComparer.Ordinal);
            var claimed = new Dictionary<(Guid Source, string Package), int>();
            foreach (var order in orders)
            {
                if (order == null)
                    throw new ArgumentException("Fire requirements cannot contain null.", nameof(orders));
                if (!mounts.Add((order.ModuleId, order.MountKey)))
                {
                    reject(BastionFireIssueCode.DuplicateMount, order.ModuleId);
                    continue;
                }

                var issue = CheckMount(hull, order, out var weapon);
                if (issue == BastionFireIssueCode.None)
                {
                    if (weapon.Magazine != null)
                        issue = CheckAmmunition(hull, order, weapon, lines, claimed);
                    else if (weapon.Definition.EnergyPerShot > reserve)
                        issue = BastionFireIssueCode.InsufficientGridReserve;
                    else
                        reserve -= weapon.Definition.EnergyPerShot;
                }

                if (issue != BastionFireIssueCode.None)
                    reject(issue, order.ModuleId);
            }
        }

        private static BastionFireIssueCode CheckMount(Bastion hull, BastionFireRequirement order,
            out WeaponMountState weapon)
        {
            weapon = null;
            if (!hull.TryGetModule(order.ModuleId, out var module))
                return BastionFireIssueCode.ModuleMissing;
            if (!module.TryGetWeaponMount(order.MountKey, out weapon))
                return BastionFireIssueCode.MountMissing;
            if (WeaponActionResourceAssessor.AssessModuleAvailability(module) != WeaponResourceReadinessFailureReason.None)
                return BastionFireIssueCode.WeaponUnavailable;

            var connection = BastionWeaponExteriorConnectionQuery.Assess(hull, order.ModuleId, order.MountKey);
            if (connection.Status != BastionWeaponExteriorConnectionStatus.Connected)
                return BastionFireIssueCode.ExteriorConnectionMissing;

            var mount = weapon.Definition;
            bool gun = mount.DeliveryMode == WeaponDeliveryMode.DirectProjectile &&
                mount.EnergySupplyMode == WeaponEnergySupplyMode.None && weapon.Magazine != null;
            bool beam = mount.DeliveryMode == WeaponDeliveryMode.InstantBeam &&
                mount.EnergySupplyMode == WeaponEnergySupplyMode.DirectGrid && weapon.Magazine == null;
            if ((!gun && !beam) || mount.DeliveryProfile == null || mount.ImpactProfile == null ||
                connection.Attachment == null || connection.Socket.LaunchAnchor == null)
                return BastionFireIssueCode.UnsupportedWeapon;
            return BastionFireIssueCode.None;
        }

        private static BastionFireIssueCode CheckAmmunition(Bastion hull, BastionFireRequirement order,
            WeaponMountState weapon, HashSet<string> lines, Dictionary<(Guid Source, string Package), int> claimed)
        {
            var magazine = weapon.Magazine;
            int cost = magazine.Definition.DefaultRoundsPerAction;
            int loadedShots = magazine.RemainingRounds / cost;
            if (loadedShots > 0 && WeaponResourceReadinessAssessor.AssessAmmunition(weapon) !=
                WeaponResourceReadinessFailureReason.None)
                return BastionFireIssueCode.IncompatiblePackage;
            if (order.Shots <= loadedShots)
                return BastionFireIssueCode.None;

            // A nonempty package cannot be replaced or topped up by the feed.
            if (magazine.RemainingRounds % cost != 0)
                return BastionFireIssueCode.MagazineRemainder;
            var package = order.Package;
            var line = order.FeedLine;
            if (package == null || line == null)
                return BastionFireIssueCode.MissingResupply;
            var route = line.Definition;
            if (route.DestinationModuleId != order.ModuleId || route.DestinationMountKey != order.MountKey)
                return BastionFireIssueCode.InvalidFeedRoute;

            // Check the future refill against an empty magazine without draining the live one.
            var empty = new WeaponMagazineState(magazine.Definition);
            var delivery = package.Ammunition.DeliveryProfile;
            int shotsPerPackage = package.RoundsPerPackage / cost;
            if (shotsPerPackage == 0 || !empty.CanInstallFullPackage(package) ||
                (delivery != null && delivery.Mode != weapon.Definition.DeliveryMode))
                return BastionFireIssueCode.IncompatiblePackage;
            int required = 1 + (order.Shots - loadedShots - 1) / shotsPerPackage;
            if (required > 1 && package.RoundsPerPackage % cost != 0)
                return BastionFireIssueCode.MagazineRemainder;

            var assessment = AmmoFeedLineAssessor.Assess(hull.ResourceSupplyGrid, line, package);
            switch (assessment.FailureReason)
            {
                case AmmoFeedLineFailureReason.None:
                    break;
                case AmmoFeedLineFailureReason.DestinationCannotAcceptPackage when loadedShots > 0:
                    // This is the assessor's last check. Only the current load blocks delivery.
                    break;
                case AmmoFeedLineFailureReason.SourceModuleMissing:
                case AmmoFeedLineFailureReason.SourceModuleUnavailable:
                case AmmoFeedLineFailureReason.SourceHasNoAmmoStorage:
                    return BastionFireIssueCode.SourceUnavailable;
                case AmmoFeedLineFailureReason.LineDamaged:
                    return BastionFireIssueCode.DamagedFeedLine;
                case AmmoFeedLineFailureReason.PackageDefinitionMismatch:
                    return BastionFireIssueCode.IncompatiblePackage;
                case AmmoFeedLineFailureReason.PackageUnavailable:
                    return BastionFireIssueCode.InsufficientStock;
                default:
                    return BastionFireIssueCode.InvalidFeedRoute;
            }

            hull.TryGetModule(route.SourceModuleId, out var source);
            var store = source.AmmoStorage;
            if (package.PackageVolumeUnits > store.Definition.OutputThroughputPerTurn)
                return BastionFireIssueCode.PackageExceedsThroughput;
            if (!lines.Add(route.LineKey))
                return BastionFireIssueCode.DuplicateFeedLine;
            var key = (route.SourceModuleId, package.Id);
            claimed.TryGetValue(key, out int used);
            if (required > store.GetFullPackageCount(package.Id) - used)
                return BastionFireIssueCode.InsufficientStock;
            claimed[key] = used + required;
            return BastionFireIssueCode.None;
        }
    }
}
