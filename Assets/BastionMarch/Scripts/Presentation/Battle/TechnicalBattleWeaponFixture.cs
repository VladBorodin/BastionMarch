using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Abstract technical content for selection/regression only. The standalone
    /// prototype and production catalogs are not changed. No exterior weapon
    /// geometry is claimed by these legacy module-local installations.
    /// </summary>
    internal static class TechnicalBattleWeaponFixture
    {
        internal static void Install(Bastion structure, bool crewed = false)
        {
            var cells = structure.CaptureCompartments().Where(cell => cell.IsEmpty)
                .OrderByDescending(cell => cell.Cell.Deck).ThenByDescending(cell => cell.Cell.X)
                .Take(2).Select(cell => cell.Cell).ToArray();
            if (cells.Length != 2)
                throw new InvalidOperationException("Technical weapon fixture requires two empty compartments.");

            var magazine = new WeaponMagazineDefinition("technical.round", "technical.feed", 8, 2);
            var ballistics = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 150m, 30m);
            var projectile = new WeaponMountFeatureDefinition("projectile", "technical.projectile",
                WeaponDeliveryMode.DirectProjectile, crewed ? 3 : 0, 1, 1, 2, 0, 0, magazine: magazine,
                deliveryProfile: ballistics, impactProfile: new WeaponImpactProfile(2, 0, 0),
                aimSector: new WeaponAimSector(0m, 45m));
            var beam = new WeaponMountFeatureDefinition("beam", "technical.beam",
                WeaponDeliveryMode.InstantBeam, crewed ? 3 : 0, 1, 1, 0, 2, 1,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 150m),
                impactProfile: new WeaponImpactProfile(0, 0, 2), aimSector: new WeaponAimSector(0m, 45m));

            ModuleInstance InstallAt(GridPosition cell, params IModuleFeatureDefinition[] features)
            {
                var definition = new ModuleDefinition(features.Length > 1 ? "technical.weapon-platform.dual" : "technical.weapon-platform.single",
                    "module.technical.weapon_platform.name", ModuleCategory.Combat, ModuleType.WeaponPlatform,
                    new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0,
                    new CrewRequirement(0, crewed ? 3 : 0, crewed ? 6 : 0), features);
                var result = structure.TryInstallModule(definition, cell);
                if (!result.IsSuccess)
                    throw new InvalidOperationException("Technical weapon platform could not be installed.");
                return result.Module;
            }

            var loaded = InstallAt(cells[0], projectile, beam);
            var empty = InstallAt(cells[1], projectile);
            if (crewed)
            {
                // Initial deployment only; actual preparation and recovery
                // still consume orders and resolved action phases.
                foreach (var module in new[] { loaded, empty })
                {
                    int number = structure.Brigades.Max(item => item.Number) + 1;
                    var brigade = new Brigade(number, BrigadeType.Gunner, 6, 6, experience: 100);
                    if (!structure.TryAddBrigade(brigade) ||
                        !structure.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess)
                        throw new InvalidOperationException("Technical gun crew could not be deployed.");
                }
            }
            // Fixture initial inventory, not a reload or free-refill action.
            var ammo = new AmmunitionDefinition("technical.round-a", "technical.round", 1m, 1, 0,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 110m, 30m));
            var package = new AmmoPackageDefinition("technical.package-a", ammo, 8, 8, 8, 0, "technical.feed");
            if (!loaded.TryGetWeaponMount(projectile.MountKey, out var mount) ||
                !mount.Magazine.TryInstallFullPackage(package))
                throw new InvalidOperationException("Technical magazine could not be initialized.");
        }
    }
}
