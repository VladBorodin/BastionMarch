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
    /// Four-deck training chassis with removable equipment. It owns the fittings and
    /// inventory. The crew controller owns deployment and reassignment of people.
    /// </summary>
    public sealed class FirstMarchBattery
    {
        public const int GrossMassKg = 235000;
        public const int KilogramsPerHorsePower = 100;
        private readonly Dictionary<GridPosition, ModuleInstance> _removed = new();
        private readonly Dictionary<GridBoundarySegment, ModulePassageState> _passages = new();
        private int _lineRepairWork;

        public Bastion Hull { get; }
        public ModuleDefinitionCatalog Catalog { get; } = FirstMarchCatalog.Create();
        public ModuleInstance Fuel => At(0, 0, FirstMarchCatalog.FuelId);
        public ModuleInstance Shops => At(3, 0, ModuleDefinitionIds.StandardRepairBay);
        public ModuleInstance Generator => At(5, 0, FirstMarchCatalog.GeneratorId);
        public ModuleInstance Shaft => At(7, 0, FirstMarchCatalog.ShaftId);
        public ModuleInstance Quarters => At(9, 0, ModuleDefinitionIds.StandardCrewQuarters);
        public ModuleInstance Automation => At(11, 0, FirstMarchCatalog.AutomationId);
        public ModuleInstance Store => At(13, 0, ModuleDefinitionIds.StandardAmmoStorage);
        public ModuleInstance Gun => At(15, 0, ModuleDefinitionIds.ProjectileWeaponPlatform);
        public ModuleInstance Vent => At(5, 1, FirstMarchCatalog.VentId);
        public ModuleInstance Hospital => At(8, 1, FirstMarchCatalog.HospitalId);
        public ModuleInstance Headquarters => At(8, 2, FirstMarchCatalog.HeadquartersId);
        public ModuleInstance Helm => At(10, 2, FirstMarchCatalog.HelmId);
        public ModuleInstance Radio => At(8, 3, FirstMarchCatalog.RadioId);
        public IReadOnlyList<ModuleInstance> Drives => Hull.Modules
            .Where(m => m.Definition.Id == ModuleDefinitionIds.TrackedMachineRoom)
            .OrderBy(m => m.Position.X).ToArray();

        public AmmoPackageDefinition Package { get; } = StandardArmamentDefinitions.CreateProjectilePackage();
        public AmmoFeedLineState Line { get; private set; }
        public int FuelUnits { get; private set; }
        public int FuelPerTurn { get; }
        public int WithdrawalFuelPerTurn { get; }

        public static FirstMarchBattery Create() => new FirstMarchBattery();

        private FirstMarchBattery()
        {
            var cells = new BastionHullMask(16, 4).EnumerateCells().Where(p =>
                p.Deck == 0 || p.Deck == 1 && p.X >= 1 && p.X <= 14 ||
                p.Deck == 2 && p.X >= 2 && p.X <= 13 || p.Deck == 3 && p.X >= 4 && p.X <= 11);
            Hull = new Bastion("First March", 16, 4, new BastionHullMask(16, 4, cells));
            Require(Hull.TryConfigureBaseArmor(new ArmorLayerDefinition("march.base", 100, 30, 20, 1)));

            Place(FirstMarchCatalog.FuelId, 0, 0);
            Place(ModuleDefinitionIds.TrackedMachineRoom, 2, 0);
            Place(ModuleDefinitionIds.StandardRepairBay, 3, 0);
            Place(FirstMarchCatalog.GeneratorId, 5, 0);
            Place(FirstMarchCatalog.ShaftId, 7, 0);
            Place(ModuleDefinitionIds.TrackedMachineRoom, 8, 0);
            Place(ModuleDefinitionIds.StandardCrewQuarters, 9, 0);
            Place(FirstMarchCatalog.AutomationId, 11, 0);
            Place(ModuleDefinitionIds.TrackedMachineRoom, 12, 0);
            Place(ModuleDefinitionIds.StandardAmmoStorage, 13, 0);
            Place(ModuleDefinitionIds.ProjectileWeaponPlatform, 15, 0);
            for (int x = 2; x <= 4; x++)
                Place(FirstMarchCatalog.AccessId, x, 1);
            Place(FirstMarchCatalog.VentId, 5, 1);
            Place(FirstMarchCatalog.HospitalId, 8, 1);
            Place(ModuleDefinitionIds.StandardCrewQuarters, 10, 1);
            Place(FirstMarchCatalog.AccessId, 12, 1);
            Place(ModuleDefinitionIds.StandardCrewQuarters, 5, 2);
            Place(FirstMarchCatalog.HeadquartersId, 8, 2);
            Place(FirstMarchCatalog.HelmId, 10, 2);
            Place(ModuleDefinitionIds.StandardCrewQuarters, 5, 3);
            Place(FirstMarchCatalog.RadioId, 8, 3);

            // The shaft contributes its own same-deck passages. Ladders occupy
            // machinery and service positions, leaving all four cabins intact.
            foreach (var cell in Hull.HullMask.EnumerateCells())
            {
                var right = new GridPosition(cell.X + 1, cell.Deck);
                if (Hull.TryGetModuleAt(cell, out var from) && Hull.TryGetModuleAt(right, out var to) &&
                    from != to && from != Shaft && to != Shaft)
                    _passages.Add(new GridBoundarySegment(cell, right), ModulePassageState.Open);
            }
            Ladder(2, 0);
            Ladder(6, 0);
            Ladder(12, 0);
            for (int deck = 0; deck < 3; deck++)
                Ladder(8, deck);
            Reconnect();

            Require(Gun.TryGetWeaponMount("projectile", out var mount) && mount.Magazine.TryInstallFullPackage(Package));
            Require(Store.AmmoStorage.TryStoreFullPackages(Package, 2));
            int generator = Generator.Definition.GetFeatures<PowerGenerationFeatureDefinition>()
                .Single().FuelConsumptionPerTurn;
            int traction = Drives.Sum(d => d.Definition.GetFeatures<PropulsionFeatureDefinition>()
                .Single().FuelConsumptionPerTurn);
            FuelPerTurn = generator + traction;
            // A temporary repair restricts the throttle. Generator load stays
            // constant, while only the traction share scales with the governor.
            WithdrawalFuelPerTurn = generator + (int)Math.Ceiling(traction *
                FirstMarchScenario.WithdrawalSpeed / FirstMarchScenario.CruiseSpeed);
            FuelUnits = checked(FuelPerTurn * 200);
        }

        public FirstMarchReadiness Assess() => new FirstMarchReadiness(this);

        public bool TryConsumeFuel(int units)
        {
            Hull.EnsureTurnSessionAvailable();
            if (units <= 0 || units > FuelUnits || !FirstMarchReadiness.Intact(Fuel))
                return false;
            FuelUnits -= units;
            return true;
        }

        private ModuleInstance At(int x, int deck, string id) =>
            Hull.TryGetModuleAt(new GridPosition(x, deck), out var m) && m.Definition.Id == id ? m : null;

        private void Place(string id, int x, int deck)
        {
            var result = Hull.TryInstallModule(Catalog.GetRequired(id), new GridPosition(x, deck));
            Require(result.IsSuccess && Attach(result.Module));
            result.Module.SetPowerMode(ModulePowerMode.Active);
        }

        private bool Attach(ModuleInstance module)
        {
            if (module.Definition.Id == ModuleDefinitionIds.ProjectileWeaponPlatform)
            {
                var face = new BastionHullFace(module.Position, GridDirection.Right);
                var empty = Array.Empty<BastionAttachmentLocalBounds>();
                return Hull.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(),
                    new[] { face }, empty, empty, empty, new BastionExteriorSocketBinding(module.Id, "front", face)));
            }

            if (module.Definition.Id != ModuleDefinitionIds.TrackedMachineRoom)
                return true;
            var (start, width) = module.Position.X switch
            {
                2 => (0, 6), 8 => (8, 3), 12 => (12, 4),
                _ => throw new InvalidOperationException("Unknown track station.")
            };
            var faces = Enumerable.Range(start, width).Select(x =>
                new BastionHullFace(new GridPosition(x, 0), GridDirection.Down)).ToArray();
            var bounds = new[] { new BastionAttachmentLocalBounds(start + .06m, -1.30m, start + width - .06m, 0m) };
            return Hull.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(), faces, bounds,
                Array.Empty<BastionAttachmentLocalBounds>(), bounds,
                new BastionExteriorSocketBinding(module.Id, "track", faces[module.Position.X - start]),
                BastionExteriorAttachmentKind.TrackedRunningGear));
        }

        private void Ladder(int x, int deck) => _passages.Add(
            new GridBoundarySegment(new GridPosition(x, deck), new GridPosition(x, deck + 1)), ModulePassageState.Open);

        private void Reconnect()
        {
            foreach (var pair in _passages)
            {
                var edge = pair.Key;
                if (Hull.TryGetPassageAtBoundary(edge, out _) ||
                    !Hull.TryGetModuleAt(edge.CellA, out var from) || !Hull.TryGetModuleAt(edge.CellB, out var to))
                    continue;
                var type = edge.IsVerticalPassage ? ModulePassageType.Ladder : ModulePassageType.Door;
                var added = Hull.TryInstallPassage(from.Id, to.Id, edge, type, ModulePassageTraversalMode.Bidirectional);
                Require(added.IsSuccess);
                added.Passage.SetState(pair.Value);
            }

            if (Line == null && Store != null && Gun != null)
            {
                Line = new AmmoFeedLineState(new AmmoFeedLineDefinition("march.feed", Store.Id, Gun.Id,
                    "projectile", new[] { new GridPosition(14, 0), Gun.Position }, 1, 2));
                if (_lineRepairWork > 0)
                {
                    Require(Line.TryDamage());
                    while (Line.RemainingRepairWorkPhases > _lineRepairWork)
                        Require(Line.TryApplyRepairWorkPhase());
                }
            }
            Hull.ResolvePowerDistribution();
        }

        /// <summary>Workshop operation on this blueprint only. The hull undeploys
        /// affected brigades but retains them in the roster for reassignment.</summary>
        public bool TryRemove(GridPosition cell)
        {
            Hull.EnsureTurnSessionAvailable();
            if (!Hull.TryGetModuleAt(cell, out var module) || _removed.ContainsKey(module.Position))
                return false;
            var attachment = Hull.ExteriorAttachments.FirstOrDefault(a => a.SocketBinding?.ModuleId == module.Id);
            if (attachment != null && !Hull.TryRemoveExteriorAttachment(attachment.Id, out _))
                return false;

            foreach (var p in Hull.Passages)
                if (p.SourceModuleId == module.Id || p.TargetModuleId == module.Id)
                    _passages[p.Boundary] = p.State;

            if (!Hull.TryRemoveModule(module.Id, out var removed))
            {
                if (attachment != null)
                    Require(Hull.TryInstallExteriorAttachment(attachment));
                return false;
            }
            if (Line != null && (Line.Definition.SourceModuleId == module.Id || Line.Definition.DestinationModuleId == module.Id))
            {
                _lineRepairWork = Line.RemainingRepairWorkPhases;
                Line = null;
            }
            _removed.Add(module.Position, removed);
            Hull.ResolvePowerDistribution();
            return true;
        }

        public bool TryRestore(GridPosition cell)
        {
            Hull.EnsureTurnSessionAvailable();
            var old = _removed.Values.FirstOrDefault(m =>
                cell.X >= m.Position.X && cell.X < m.Position.X + m.Definition.Size.Width &&
                cell.Deck >= m.Position.Deck && cell.Deck < m.Position.Deck + m.Definition.Size.Height);
            if (old == null)
                return false;
            var result = Hull.TryInstallModule(old.Definition, old.Position);
            if (!result.IsSuccess)
                return false;
            var current = result.Module;
            if (!Attach(current))
            {
                Require(Hull.TryRemoveModule(current.Id, out _));
                return false;
            }
            current.SetPowerMode(old.RequestedPowerMode);
            current.SetPowerPriority(old.PowerPriority);
            if (old.CurrentDurability < old.Definition.MaxDurability)
                current.ApplyDamage(old.Definition.MaxDurability - old.CurrentDurability);
            current.SetControlState(old.ControlState);
            if (old.AmmoStorage != null)
                foreach (string key in old.AmmoStorage.StoredPackageIds)
                {
                    Require(old.AmmoStorage.TryGetStoredFullPackage(key, out var package));
                    Require(current.AmmoStorage.TryStoreFullPackages(package, old.AmmoStorage.GetFullPackageCount(key)));
                }

            if (old.TryGetWeaponMount("projectile", out var previous) && previous.Magazine.IsLoaded)
            {
                Require(current.TryGetWeaponMount("projectile", out var replacement));
                var magazine = replacement.Magazine;
                Require(magazine.TryInstallFullPackage(previous.Magazine.InstalledPackage));
                int spent = magazine.RemainingRounds - previous.Magazine.RemainingRounds;
                if (spent > 0)
                    Require(magazine.TryConsumeRounds(spent));
            }
            _removed.Remove(old.Position);
            Reconnect();
            return true;
        }

        private static void Require(bool success)
        {
            if (!success)
                throw new InvalidOperationException("Invalid First March equipment or connection.");
        }
    }
}
