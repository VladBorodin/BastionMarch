using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Presentation.Battle
{
    internal enum TechnicalBattleWeaponSetup
    {
        None,
        Selection,
        Execution,
        IndependentCycles,
        Delivery
    }

    /// <summary>
    /// Abstract technical content for selection/regression only. The standalone
    /// prototype and production catalogs are not changed. Only the open
    /// range has structural launch anchors and configured accuracy.
    /// </summary>
    internal static class TechnicalBattleWeaponFixture
    {
        internal static void Install(Bastion structure, TechnicalBattleWeaponSetup setup)
        {
            bool independent = setup == TechnicalBattleWeaponSetup.IndependentCycles;
            bool delivery = setup == TechnicalBattleWeaponSetup.Delivery;
            bool crewed = delivery || independent || setup == TechnicalBattleWeaponSetup.Execution;
            var cells = structure.CaptureCompartments().Where(cell => cell.IsEmpty)
                .Where(cell => !delivery || cell.Cell.X == structure.Width - 1)
                .OrderByDescending(cell => cell.Cell.Deck).ThenByDescending(cell => cell.Cell.X)
                .Take(2).Select(cell => cell.Cell).ToArray();
            if (cells.Length != 2)
                throw new InvalidOperationException("Technical weapon fixture requires two empty compartments.");

            var magazine = new WeaponMagazineDefinition("technical.round", "technical.feed", 8, 2);
            var ballistics = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 150m, 30m);
            var accuracy = delivery ? new WeaponAccuracyProfile(0m) : null;
            WeaponMountFeatureDefinition Projectile(string type, int preparation, int aiming, int reload, int cooldown) =>
                new WeaponMountFeatureDefinition("projectile", type, WeaponDeliveryMode.DirectProjectile,
                    crewed ? 3 : 0, preparation, aiming, reload, cooldown, 0, magazine: magazine,
                    deliveryProfile: ballistics, impactProfile: new WeaponImpactProfile(2, 0, 0),
                    aimSector: new WeaponAimSector(0m, 45m), accuracyProfile: accuracy);

            var projectile = Projectile("technical.projectile", preparation: 1, aiming: 1, reload: 2, cooldown: 0);
            var beam = new WeaponMountFeatureDefinition("beam", "technical.beam",
                WeaponDeliveryMode.InstantBeam, crewed ? 3 : 0, 1, 1, 0, 2, 1,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 150m),
                impactProfile: new WeaponImpactProfile(0, 0, 2), aimSector: new WeaponAimSector(0m, 45m),
                accuracyProfile: accuracy);

            ModuleInstance InstallAt(GridPosition cell, string id, params IModuleFeatureDefinition[] features)
            {
                var definition = new ModuleDefinition(id,
                    "module.technical.weapon_platform.name", ModuleCategory.Combat, ModuleType.WeaponPlatform,
                    new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0,
                    new CrewRequirement(0, crewed ? 3 : 0, crewed ? 6 : 0), features);
                var result = structure.TryInstallModule(definition, cell);
                if (!result.IsSuccess)
                    throw new InvalidOperationException("Technical weapon platform could not be installed.");
                return result.Module;
            }

            ModuleInstance first, second;
            if (delivery)
            {
                first = InstallRangeGun(cells[0], projectile);
                second = InstallRangeGun(cells[1], beam);
                foreach (var module in structure.Modules)
                    module.SetPowerMode(ModulePowerMode.Active);
                structure.ResolvePowerDistribution();
            }
            else
            {
                first = InstallAt(cells[0], "technical.weapon-platform.dual", projectile, beam);
                second = independent
                    ? InstallAt(cells[1], "technical.weapon-platform.slow",
                        Projectile("technical.projectile.slow", preparation: 2, aiming: 2, reload: 1, cooldown: 2))
                    : InstallAt(cells[1], "technical.weapon-platform.single", projectile);
            }
            if (crewed)
            {
                // Initial deployment only; actual preparation and recovery
                // still consume orders and resolved action phases.
                foreach (var module in new[] { first, second })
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
            void Load(ModuleInstance module)
            {
                if (!module.TryGetWeaponMount(projectile.MountKey, out var mount) ||
                    !mount.Magazine.TryInstallFullPackage(package))
                    throw new InvalidOperationException("Technical magazine could not be initialized.");
            }
            Load(first);
            if (independent)
                Load(second);

            ModuleInstance InstallRangeGun(GridPosition cell, WeaponMountFeatureDefinition weapon)
            {
                var socket = new ExteriorSocketFeatureDefinition("front", ExteriorSocketFunction.WeaponMount,
                    new GridPosition(0, 0), GridDirection.Right, weapon.MountKey, new ExteriorWeaponLaunchAnchor(1.5m, 0.5m));
                var module = InstallAt(cell, "technical.range." + weapon.MountKey, weapon, socket);
                var face = new BastionHullFace(cell, socket.Direction);
                var binding = new BastionExteriorSocketBinding(module.Id, socket.SocketKey, face);
                var empty = Array.Empty<BastionAttachmentLocalBounds>();
                if (!structure.TryInstallExteriorAttachment(new BastionExteriorAttachment(
                    Guid.NewGuid(), new[] { face }, empty, empty, empty, binding)))
                    throw new InvalidOperationException("Technical range weapon could not be connected.");
                return module;
            }
        }
    }
}
