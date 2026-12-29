using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Common fittings and placement rules for the reference batteries and the cutaway.
    /// All modules, sockets, passages, magazines and tracks go through the normal domain APIs.
    /// </summary>
    public sealed class ShowcaseBattery
    {
        public const string ThreeDeckShaftId = "cargo-shaft.showcase.three-deck";
        public ModuleDefinitionCatalog Catalog { get; }
        public Bastion Hull { get; }
        public ModuleInstance Quarters { get; }
        public ModuleInstance Vent { get; }
        public ModuleInstance Shaft { get; }
        public ModuleInstance Generator { get; }
        public ModuleInstance Shops { get; }
        public ModuleInstance Store { get; }
        public ModuleInstance Beam { get; }
        public ModuleInstance Gun { get; }
        public IReadOnlyList<ModuleInstance> Drives { get; }
        public ModulePassage GunLadder { get; }
        public ModulePassage StoreDoor { get; }
        public AmmoPackageDefinition Package { get; }
        public AmmoFeedLineState Line { get; }
        internal ModuleInstance UpperQuarters { get; }

        /// <summary>The original 8 by 2 sketch and its revised stationary or tracked version.</summary>
        public static ShowcaseBattery CreateReference(bool mobile = false, bool original = false,
            BastionHullMask hullMask = null)
        {
            if (original && mobile)
                throw new ArgumentException("Only the revised layout has drive positions.");
            return new ShowcaseBattery(new Bastion("Battery", 8, 2, hullMask),
                GameModuleDefinitions.CreateCatalog(), mobile, original);
        }

        internal static ShowcaseBattery CreateThreeDeck()
        {
            var cells = new BastionHullMask(12, 3).EnumerateCells().Where(c =>
                c.Deck == 0 || (c.Deck == 1 && c.X >= 2) || (c.Deck == 2 && c.X >= 3 && c.X <= 8));
            var hull = new Bastion("Showcase", 12, 3, new BastionHullMask(12, 3, cells));
            Require(hull.TryConfigureBaseArmor(new ArmorLayerDefinition("showcase.base", 100, 30, 20, 1)),
                "Base armor");

            // The showcase adds one height variant locally. It must not impersonate the
            // catalog's two-deck shaft or change its dimensions in older blueprints.
            var catalog = GameModuleDefinitions.CreateCatalog();
            var shaft = catalog.GetRequired(ModuleDefinitionIds.TwoDeckCargoShaft);
            var taller = new ModuleDefinition(ThreeDeckShaftId, shaft.NameLocalizationKey, shaft.Category,
                shaft.Type, new GridSize(1, 3), shaft.MassKg, shaft.Cost, shaft.MaxDurability,
                shaft.DamagedDurabilityThreshold, shaft.CriticalDurabilityThreshold, shaft.IdlePowerConsumption,
                shaft.ActivePowerConsumption, shaft.HeatGeneration, shaft.CrewRequirement, shaft.Features);
            return new ShowcaseBattery(hull, new ModuleDefinitionCatalog(catalog.All.Concat(new[] { taller })),
                mobile: true, original: false);
        }

        private ShowcaseBattery(Bastion hull, ModuleDefinitionCatalog catalog, bool mobile, bool original)
        {
            Hull = hull;
            Catalog = catalog;
            bool extended = hull.DeckCount == 3;
            ModuleInstance reserveShop = null;
            int front = hull.Width - 1;
            int revisedShaftX = extended ? 5 : 3;

            //          12x3, current          8x2 revised       8x2 original
            // Deck 2         Q Q S . . .
            // Deck 1       . Q Q S R R V G G L     . Q Q S V G G L   Q Q V . S R R L
            // Deck 0   . . D R R S D . . A A P     d R R S d A A P   . . G G S A A P
            // D = drive, d = optional drive, S = one shaft, . = empty interior.
            Quarters = Place(ModuleDefinitionIds.StandardCrewQuarters, original ? 0 : revisedShaftX - 2, 1);
            Vent = Place(ModuleDefinitionIds.StandardVentilation, original ? 2 : front - 3, 1);
            Generator = Place(ModuleDefinitionIds.StandardGeneratorRoom, original ? 2 : front - 2, original ? 0 : 1);
            Shops = Place(ModuleDefinitionIds.StandardRepairBay, original ? 5 : revisedShaftX - 2, original ? 1 : 0);
            Store = Place(ModuleDefinitionIds.StandardAmmoStorage, front - 2, 0);
            Shaft = Place(extended ? ThreeDeckShaftId : ModuleDefinitionIds.TwoDeckCargoShaft,
                original ? 4 : revisedShaftX, 0);
            Gun = Place(ModuleDefinitionIds.ProjectileWeaponPlatform, front, 0);
            Beam = Place(ModuleDefinitionIds.BeamWeaponPlatform, front, 1);
            if (extended)
            {
                UpperQuarters = Place(ModuleDefinitionIds.StandardCrewQuarters, 3, 2);
                reserveShop = Place(ModuleDefinitionIds.StandardRepairBay, 6, 1);
                Door(7, 1);
            }

            AttachWeapon(Gun);
            AttachWeapon(Beam);
            Package = StandardArmamentDefinitions.CreateProjectilePackage();
            // The larger cutaway starts before loading, so the first package can really be delivered.
            Require(Gun.TryGetWeaponMount("projectile", out var mount) && mount.Magazine != null,
                "Gun magazine");
            if (!extended)
                Require(mount.Magazine.TryInstallFullPackage(Package), "Loaded package");
            Require(Store.AmmoStorage.TryStoreFullPackages(Package, extended ? 2 : 1), "Stored packages");
            Line = new AmmoFeedLineState(new AmmoFeedLineDefinition(
                extended ? "showcase.feed" : "test.reference.feed", Store.Id, Gun.Id, "projectile",
                new[] { new GridPosition(front - 1, 0), Gun.Position }, 1, 2));

            // Lateral shaft passages are derived by the hull. The store's crew door and
            // its overhead feed cross the same boundary but remain independently usable.
            Door(original ? 1 : Vent.Position.X, 1);
            Door(front - 1, 1);
            StoreDoor = Door(front - 1, 0);
            StoreDoor.SetState(ModulePassageState.Closed);
            Ladder(front - 1);
            GunLadder = Ladder(front);
            if (mobile)
            {
                int rear = Shaft.Position.X - 3;
                int forward = Shaft.Position.X + 1;
                Drives = Array.AsReadOnly(new[]
                {
                    InstallDrive(rear, 0, Shaft.Position.X),
                    InstallDrive(forward, forward, hull.Width - forward)
                });
                Door(rear, 0);
                if (!extended)
                    Door(forward, 0);
            }
            else
                Drives = Array.Empty<ModuleInstance>();

            foreach (var module in Hull.Modules)
                module.SetPowerMode(module == reserveShop ? ModulePowerMode.Standby : ModulePowerMode.Active);
            Hull.ResolvePowerDistribution();
        }

        private ModuleInstance Place(string id, int x, int deck)
        {
            var result = Hull.TryInstallModule(Catalog.GetRequired(id), new GridPosition(x, deck));
            Require(result.IsSuccess, id);
            return result.Module;
        }

        private ModulePassage Door(int x, int deck) => Passage(new GridPosition(x, deck),
            new GridPosition(x + 1, deck), ModulePassageType.Door);

        private ModulePassage Ladder(int x) => Passage(new GridPosition(x, 0),
            new GridPosition(x, 1), ModulePassageType.Ladder);

        private ModulePassage Passage(GridPosition start, GridPosition end, ModulePassageType type)
        {
            Require(Hull.TryGetModuleAt(start, out var from), "Passage start " + start);
            Require(Hull.TryGetModuleAt(end, out var to), "Passage end " + end);
            var result = Hull.TryInstallPassage(from.Id, to.Id, new GridBoundarySegment(start, end), type,
                ModulePassageTraversalMode.Bidirectional);
            Require(result.IsSuccess, "Passage from " + start + " to " + end);
            result.Passage.SetState(ModulePassageState.Open);
            return result.Passage;
        }

        private void AttachWeapon(ModuleInstance module)
        {
            var socket = module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>().Single();
            var face = new BastionHullFace(module.Position, GridDirection.Right);
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var mount = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, empty, empty, empty,
                new BastionExteriorSocketBinding(module.Id, socket.SocketKey, face));
            Require(Hull.TryInstallExteriorAttachment(mount), module.Definition.Id + " mount");
        }

        private ModuleInstance InstallDrive(int driveX, int firstX, int width)
        {
            var module = Place(ModuleDefinitionIds.TrackedMachineRoom, driveX, 0);
            var faces = Enumerable.Range(firstX, width).Select(x =>
                new BastionHullFace(new GridPosition(x, 0), GridDirection.Down)).ToArray();
            var bounds = new[] { new BastionAttachmentLocalBounds(firstX + 0.06m, -0.78m,
                firstX + width - 0.06m, 0m) };
            var track = new BastionExteriorAttachment(Guid.NewGuid(), faces, bounds,
                Array.Empty<BastionAttachmentLocalBounds>(), bounds,
                new BastionExteriorSocketBinding(module.Id, "track", faces[driveX - firstX]),
                BastionExteriorAttachmentKind.TrackedRunningGear);
            Require(Hull.TryInstallExteriorAttachment(track), "Track at " + firstX);
            return module;
        }

        private static void Require(bool success, string operation)
        {
            if (!success)
                throw new InvalidOperationException("Could not assemble battery. " + operation);
        }
    }
}
