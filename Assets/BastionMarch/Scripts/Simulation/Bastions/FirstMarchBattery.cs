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
    public sealed partial class FirstMarchBattery
    {
        // Historical reference for the unmodified tracked training vehicle.
        public const int GrossMassKg = 235000;
        public const int KilogramsPerHorsePower = 100;
        public const int FuelCapacity = 18000;
        private readonly string _driveId;
        private readonly bool _wide;
        private readonly Dictionary<GridPosition, ModuleInstance> _removed = new();
        private readonly Dictionary<GridBoundarySegment, ModulePassageState> _passages = new();
        private int _lineRepairWork;

        public Bastion Hull { get; }
        public MarchChassis Chassis { get; }
        public bool Convoy { get; }
        public int LoadedMassKg { get; }
        public ModuleDefinitionCatalog Catalog { get; } = FirstMarchCatalog.Create();
        public ModuleInstance Fuel => At(0, 0, FirstMarchCatalog.FuelId);
        public ModuleInstance Shops => _wide ? At(5, 2, ModuleDefinitionIds.StandardRepairBay)
            : At(3, 0, ModuleDefinitionIds.StandardRepairBay);
        public ModuleInstance Generator => At(5, 0, FirstMarchCatalog.GeneratorId);
        public ModuleInstance Shaft => At(7, 0, FirstMarchCatalog.ShaftId);
        public ModuleInstance Quarters => _wide ? At(10, 1, ModuleDefinitionIds.StandardCrewQuarters)
            : At(9, 0, ModuleDefinitionIds.StandardCrewQuarters);
        public ModuleInstance Automation => At(_wide ? 10 : 11, 0, FirstMarchCatalog.AutomationId);
        public ModuleInstance Store => At(13, 0, ModuleDefinitionIds.StandardAmmoStorage);
        public ModuleInstance Gun => At(15, 0, ModuleDefinitionIds.ProjectileWeaponPlatform);
        public ModuleInstance Vent => At(5, 1, FirstMarchCatalog.VentId);
        public ModuleInstance Hospital => At(8, 1, FirstMarchCatalog.HospitalId);
        public ModuleInstance Headquarters => At(8, 2, FirstMarchCatalog.HeadquartersId);
        public ModuleInstance Helm => At(10, 2, FirstMarchCatalog.HelmId);
        public ModuleInstance Radio => At(8, 3, FirstMarchCatalog.RadioId);
        public IReadOnlyList<ModuleInstance> Drives => Hull.Modules
            .Where(m => m.Definition.Id == _driveId)
            .OrderBy(m => m.Position.X).ToArray();

        public AmmoPackageDefinition Package { get; } = StandardArmamentDefinitions.CreateProjectilePackage();
        public AmmoFeedLineState Line { get; private set; }
        public int FuelUnits { get; private set; } = FuelCapacity;
        public int FuelPerDrive { get; }
        public int GeneratorFuel { get; }
        public int FuelPerTurn => FuelAtThrottle(1m);
        public int WithdrawalFuelPerTurn => FuelAtThrottle(FirstMarchScenario.WithdrawalSpeed,
            ConvoyMobility.Cruise(Chassis));

        public static FirstMarchBattery Create() => Create(MarchChassis.Tracked);
        public static FirstMarchBattery Create(MarchChassis chassis, bool convoy = false) =>
            new FirstMarchBattery(chassis, convoy);

        // Only the range that creates this battery receives the right to pay
        // for its committed movement. A caller holding Equipment cannot use
        // the standalone refuelling/drain API after a battle session binds it.
        internal static FirstMarchBattery CreateDuel(MarchChassis chassis, AmmoPackageDefinition package,
            out Action payForMovement)
        {
            var battery = new FirstMarchBattery(chassis, false, package);
            payForMovement = battery.PayForMovement;
            return battery;
        }

        private void PayForMovement()
        {
            // Propulsion was admitted before movement. A simultaneous hit to
            // the fuel tank cannot undo the trip or make it free.
            int charge = FuelPerTurn;
            if (charge <= 0 || charge > FuelUnits)
                throw new InvalidOperationException("The duel movement exceeded its admitted fuel budget.");
            FuelUnits -= charge;
        }

        private FirstMarchBattery(MarchChassis chassis, bool convoy, AmmoPackageDefinition package = null)
        {
            if (package != null) Package = package;
            Chassis = chassis;
            Convoy = convoy;
            _driveId = FirstMarchCatalog.DriveId(chassis);
            if (convoy)
                Catalog = ConvoyEquipment.Extend(Catalog);
            var motor = Catalog.GetRequired(_driveId);
            _wide = motor.Size.Width == 2;
            FuelPerDrive = motor.GetFeatures<PropulsionFeatureDefinition>().Single().FuelConsumptionPerTurn;
            GeneratorFuel = Catalog.GetRequired(FirstMarchCatalog.GeneratorId)
                .GetFeatures<PowerGenerationFeatureDefinition>().Single().FuelConsumptionPerTurn;

            var cells = new BastionHullMask(16, 4).EnumerateCells().Where(p =>
                p.Deck == 0 || p.Deck == 1 && p.X >= 1 && p.X <= 14 ||
                p.Deck == 2 && p.X >= 2 && p.X <= 13 || p.Deck == 3 && p.X >= 4 && p.X <= 11);
            Hull = new Bastion("First March", 16, 4, new BastionHullMask(16, 4, cells));
            Require(Hull.TryConfigureBaseArmor(new ArmorLayerDefinition("march.base", 100, 30, 20, 1)));

            Place(FirstMarchCatalog.FuelId, 0, 0);
            Place(_driveId, 2, 0);
            if (_wide)
                Place(FirstMarchCatalog.AccessId, 4, 0);
            else
                Place(ModuleDefinitionIds.StandardRepairBay, 3, 0);
            Place(FirstMarchCatalog.GeneratorId, 5, 0);
            Place(FirstMarchCatalog.ShaftId, 7, 0);
            Place(_driveId, 8, 0);
            if (!_wide)
                Place(ModuleDefinitionIds.StandardCrewQuarters, 9, 0);
            Place(FirstMarchCatalog.AutomationId, _wide ? 10 : 11, 0);
            Place(_driveId, _wide ? 11 : 12, 0);
            Place(ModuleDefinitionIds.StandardAmmoStorage, 13, 0);
            Place(ModuleDefinitionIds.ProjectileWeaponPlatform, 15, 0);
            for (int x = 2; x <= 4; x++)
                Place(FirstMarchCatalog.AccessId, x, 1);
            Place(FirstMarchCatalog.VentId, 5, 1);
            Place(FirstMarchCatalog.HospitalId, 8, 1);
            Place(ModuleDefinitionIds.StandardCrewQuarters, 10, 1);
            Place(FirstMarchCatalog.AccessId, 12, 1);
            Place(_wide ? ModuleDefinitionIds.StandardRepairBay : ModuleDefinitionIds.StandardCrewQuarters, 5, 2);
            Place(FirstMarchCatalog.HeadquartersId, 8, 2);
            Place(FirstMarchCatalog.HelmId, 10, 2);
            Place(ModuleDefinitionIds.StandardCrewQuarters, 5, 3);
            Place(FirstMarchCatalog.RadioId, 8, 3);
            if (convoy)
                FitConvoy();

            // Equipment removed during a drill stays aboard as cargo. Record
            // the fully fitted mass once, including the convoy kit if present.
            LoadedMassKg = checked((int)Hull.CalculateDesignStatistics().TotalMassKg + 10000);

            // The shaft contributes its own same-deck passages. Ladders occupy
            // machinery and service positions, leaving cabins intact.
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
        }

        // At reduced throttle only the traction share scales. Engines are
        // counted by installed unit, independently of width or crew size.
        private int FuelAtThrottle(decimal speed, decimal fullSpeed = 1m)
        {
            int engines = Hull.Modules.Count(m => m.Definition.Id == _driveId);
            // Divide last: 60 * (1.25 / 7.5) would round up to 11 instead of 10.
            return GeneratorFuel + (int)Math.Ceiling(engines * FuelPerDrive * speed / fullSpeed);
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

            if (module.Definition.Id != _driveId)
                return true;
            var (start, width) = module.Position.X switch
            {
                2 => (0, 6), 8 => (8, 3), 11 => (11, 5), 12 => (12, 4),
                _ => throw new InvalidOperationException("Unknown drive station.")
            };
            decimal bottom = -ConvoyMobility.Clearance(Chassis) / 2m;
            var gear = module.Definition.GetFeatures<PropulsionFeatureDefinition>().Single().RunningGear;
            var socket = module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>()
                .Single(s => s.Function == ExteriorSocketFunction.RunningGearMount);
            var faces = Enumerable.Range(start, width).Select(x =>
                new BastionHullFace(new GridPosition(x, 0), GridDirection.Down)).ToArray();
            var bounds = new[] { new BastionAttachmentLocalBounds(start + .06m, bottom, start + width - .06m, 0m) };
            return Hull.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(), faces, bounds,
                Array.Empty<BastionAttachmentLocalBounds>(), bounds,
                new BastionExteriorSocketBinding(module.Id, socket.SocketKey, faces[module.Position.X - start]),
                gear.Kind));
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
            if (Convoy || !Hull.TryGetModuleAt(cell, out var module) || _removed.ContainsKey(module.Position))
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
            if (Convoy)
                return false;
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
