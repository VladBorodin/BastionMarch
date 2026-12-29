using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    // Test-only design probe. No changes to the game catalog, scene or demonstration fixtures.
    // The two guns use the range profiles with explicit gunnery jobs. Numbers are not balance.
    internal sealed class ReferenceBattery
    {
        internal Bastion Hull { get; } = new Bastion("Battery", 8, 2);
        internal ModuleInstance Quarters { get; }
        internal ModuleInstance Vent { get; }
        internal ModuleInstance Shaft { get; }
        internal ModuleInstance Generator { get; }
        internal ModuleInstance Shops { get; }
        internal ModuleInstance Store { get; }
        internal ModuleInstance Beam { get; }
        internal ModuleInstance Gun { get; }
        internal ModuleInstance[] Drives { get; }
        internal ModulePassage GunLadder { get; }
        internal ModulePassage StoreDoor { get; }
        internal AmmoPackageDefinition Package { get; }
        internal AmmoFeedLineState Line { get; }

        internal ReferenceBattery(bool mobile = false, bool original = false)
        {
            if (original && mobile)
                throw new ArgumentException("Only the revised layout has drive positions.");

            var catalog = InitialModuleDefinitions.CreateCatalog();
            ModuleInstance Standard(string id, int x, int deck) => Place(catalog.GetRequired(id), x, deck);

            // Deck 1   . Q Q S V G G L       Original drawing: Q Q V . S R R L
            // Deck 0   d R R S d A A P                         . . G G S A A P
            // d = optional drive, S = one shaft, A = store. Weapons always face right.
            Quarters = Standard(ModuleDefinitionIds.StandardCrewQuarters, original ? 0 : 1, 1);
            Vent = Standard(ModuleDefinitionIds.StandardVentilation, original ? 2 : 4, 1);
            Generator = Standard(ModuleDefinitionIds.StandardGeneratorRoom, original ? 2 : 5, original ? 0 : 1);
            Shops = Standard(ModuleDefinitionIds.StandardRepairBay, original ? 5 : 1, original ? 1 : 0);
            Store = Standard(ModuleDefinitionIds.StandardAmmoStorage, 5, 0);
            Shaft = Place(new ModuleDefinition("test.reference.shaft-2", ModuleLocalizationKeys.CargoShaftName,
                ModuleCategory.Logistics, ModuleType.CargoShaft, new GridSize(1, 2),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null), original ? 4 : 3, 0);

            Gun = InstallWeapon(0, new WeaponMountFeatureDefinition("projectile", "test.reference.projectile",
                WeaponDeliveryMode.DirectProjectile, 3, 1, 1, 2, 0, 0,
                magazine: new WeaponMagazineDefinition("technical.round", "technical.feed", 8, 2),
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 150m, 30m),
                impactProfile: new WeaponImpactProfile(2, 0, 0),
                aimSector: new WeaponAimSector(0m, 45m), accuracyProfile: new WeaponAccuracyProfile(0m)));
            Beam = InstallWeapon(1, new WeaponMountFeatureDefinition("beam", "test.reference.beam",
                WeaponDeliveryMode.InstantBeam, 3, 1, 1, 0, 2, 1,
                energySupplyMode: WeaponEnergySupplyMode.DirectGrid,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 150m),
                impactProfile: new WeaponImpactProfile(0, 0, 2),
                aimSector: new WeaponAimSector(0m, 45m), accuracyProfile: new WeaponAccuracyProfile(0m)));

            var ammo = new AmmunitionDefinition("test.reference.round", "technical.round", 1m, 1, 0,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 110m, 30m));
            Package = new AmmoPackageDefinition("test.reference.pack", ammo, 8, 8, 8, 0, "technical.feed");
            Assert.That(Gun.TryGetWeaponMount("projectile", out var mount), Is.True);
            Assert.That(mount.Magazine.TryInstallFullPackage(Package), Is.True);
            Assert.That(Store.AmmoStorage.TryStoreFullPackages(Package, 1), Is.True);
            Line = new AmmoFeedLineState(new AmmoFeedLineDefinition("test.reference.feed",
                Store.Id, Gun.Id, "projectile", new[] { new GridPosition(6, 0), new GridPosition(7, 0) }, 1, 2));

            // Normal routes use explicit doors and the shaft's automatically derived passages.
            // Closing the magazine door must not interrupt the separate ammunition feed.
            if (original)
                Door(1, 1);
            else
                Door(4, 1);
            Door(6, 1);
            StoreDoor = Door(6, 0);
            StoreDoor.SetState(ModulePassageState.Closed);
            Passage(6, 0, 6, 1, ModulePassageType.Ladder);
            GunLadder = Passage(7, 0, 7, 1, ModulePassageType.Ladder);

            Drives = Array.Empty<ModuleInstance>();
            if (mobile)
            {
                var motor = catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
                var drive = new ModuleDefinition("test.reference.drive", ModuleLocalizationKeys.TrackedDriveMotorName,
                    motor.Category, motor.Type, motor.Size, motor.MassKg, motor.Cost, motor.MaxDurability,
                    motor.DamagedDurabilityThreshold, motor.CriticalDurabilityThreshold, motor.IdlePowerConsumption,
                    motor.ActivePowerConsumption, motor.HeatGeneration, motor.CrewRequirement, motor.Features.Append(
                        new ExteriorSocketFeatureDefinition("track", ExteriorSocketFunction.RunningGearMount,
                            default, GridDirection.Down)));
                Drives = new[] { InstallDrive(drive, 0, 3), InstallDrive(drive, 4, 4) };
                Door(0, 0);
                Door(4, 0);
            }

            foreach (var module in Hull.Modules)
                module.SetPowerMode(ModulePowerMode.Active);
            Hull.ResolvePowerDistribution();
        }

        internal Brigade Assign(ModuleInstance module, BrigadeType type, int number, int experience = 100)
        {
            var crew = new Brigade(number, type, 3, 3, experience: experience);
            Assert.That(Hull.TryAddBrigade(crew), Is.True);
            Assert.That(Hull.TryDeployBrigadeToModule(crew.Id, module.Id).IsSuccess, Is.True);
            return crew;
        }

        private ModuleInstance Place(ModuleDefinition definition, int x, int deck)
        {
            var result = Hull.TryInstallModule(definition, new GridPosition(x, deck));
            Assert.That(result.IsSuccess, Is.True, definition.Id);
            return result.Module;
        }

        private ModulePassage Door(int x, int deck) => Passage(x, deck, x + 1, deck, ModulePassageType.Door);

        private ModulePassage Passage(int x, int deck, int toX, int toDeck, ModulePassageType type)
        {
            var start = new GridPosition(x, deck);
            var end = new GridPosition(toX, toDeck);
            Assert.That(Hull.TryGetModuleAt(start, out var from), Is.True);
            Assert.That(Hull.TryGetModuleAt(end, out var to), Is.True);
            var result = Hull.TryInstallPassage(from.Id, to.Id, new GridBoundarySegment(start, end), type,
                ModulePassageTraversalMode.Bidirectional);
            Assert.That(result.IsSuccess, Is.True);
            result.Passage.SetState(ModulePassageState.Open);
            return result.Passage;
        }

        private ModuleInstance InstallWeapon(int deck, WeaponMountFeatureDefinition weapon)
        {
            var socket = new ExteriorSocketFeatureDefinition("front", ExteriorSocketFunction.WeaponMount,
                default, GridDirection.Right, weapon.MountKey, new ExteriorWeaponLaunchAnchor(1.5m, 0.5m));
            var jobs = new CrewRequirement(new[] { new ModuleWorkRequirement(WorkType.Gunnery, 1, 3, 3) });
            var module = Place(new ModuleDefinition("test.reference.platform." + weapon.MountKey,
                "module.technical.weapon_platform.name", ModuleCategory.Combat, ModuleType.WeaponPlatform,
                new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0, jobs,
                new IModuleFeatureDefinition[] { weapon, socket }), 7, deck);
            var face = new BastionHullFace(module.Position, GridDirection.Right);
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var mount = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, empty, empty, empty,
                new BastionExteriorSocketBinding(module.Id, socket.SocketKey, face));
            Assert.That(Hull.TryInstallExteriorAttachment(mount), Is.True);
            return module;
        }

        private ModuleInstance InstallDrive(ModuleDefinition drive, int x, int width)
        {
            var module = Place(drive, x, 0);
            var faces = Enumerable.Range(x, width).Select(index =>
                new BastionHullFace(new GridPosition(index, 0), GridDirection.Down)).ToArray();
            var bounds = new[] { new BastionAttachmentLocalBounds(x + 0.06m, -0.78m, x + width - 0.06m, 0m) };
            var track = new BastionExteriorAttachment(Guid.NewGuid(), faces, bounds,
                Array.Empty<BastionAttachmentLocalBounds>(), bounds,
                new BastionExteriorSocketBinding(module.Id, "track", faces[0]),
                BastionExteriorAttachmentKind.TrackedRunningGear);
            Assert.That(Hull.TryInstallExteriorAttachment(track), Is.True);
            return module;
        }
    }
}
