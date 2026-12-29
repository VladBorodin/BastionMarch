using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BastionMissionContourTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ASteppedSternKeepsFiveSalvosAndAllRequiredPostsWithoutAnExtraCompartment(bool mobile)
        {
            var cells = new BastionHullMask(8, 2).EnumerateCells().Where(c => c != new GridPosition(0, 1));
            var rig = new ReferenceBattery(mobile, hullMask: new BastionHullMask(8, 2, cells));
            var hull = rig.Hull;
            Assert.That(hull.TryConfigureBaseArmor(new ArmorLayerDefinition("test.base", 100, 30, 20, 1)), Is.True);
            var guns = rig.Assign(rig.Quarters, BrigadeType.Gunner, 1);
            var beam = rig.Assign(rig.Quarters, BrigadeType.Gunner, 2);
            rig.Assign(rig.Generator, BrigadeType.Engineer, 3);
            rig.Assign(rig.Store, BrigadeType.Logistics, 4);
            for (int i = 0; i < rig.Drives.Length; i++)
            {
                var driver = rig.Assign(rig.Drives[i], BrigadeType.Mechanic, 5 + i, 50);
                Assert.That(hull.TryStartBrigadeWork(driver.Id).IsSuccess, Is.True);
            }

            var mission = new BastionMission(rig.Quarters.Id, new[]
            {
                new BastionFireRequirement(rig.Gun.Id, "projectile", guns.Id, 5, rig.Package, rig.Line),
                new BastionFireRequirement(rig.Beam.Id, "beam", beam.Id, 1)
            }, requireMovement: mobile, grossMassKg: 150000, kilogramsPerHorsePower: 100, maxTravelPhases: 4);
            var flat = BastionDesignValidator.Assess(hull, mission, profile: ArmorSlopeProfile.Square);
            var revised = BastionDesignValidator.Assess(hull, mission);
            Assert.That(flat.CanDeploy, Is.True, string.Join(", ", flat.Issues.Select(i => i.Code)));
            Assert.That(revised.CanDeploy, Is.True, string.Join(", ", revised.Issues.Select(i => i.Code)));
            Assert.That(flat.Contour.SlopedPanelCount, Is.Zero);
            Assert.That(revised.Contour.SlopedPanelCount, Is.EqualTo(1));
            var corner = new GridPosition(1, 1);
            var tooLong = BastionDesignValidator.Assess(hull, mission,
                transitions: new[] { new ArmorTransition(corner, 2, 1) });
            Assert.That(tooLong.CanApply || tooLong.CanDeploy, Is.False);
            Assert.That(tooLong.Issues.Single(i => i.ContourCode == ArmorContourIssueCode.TransitionBlocked)
                .ContourCorner, Is.EqualTo(corner));
            var fitted = BastionDesignValidator.Assess(hull, mission,
                transitions: new[] { new ArmorTransition(corner, 1, 1) });
            Assert.That(fitted.CanApply && fitted.CanDeploy, Is.True);
            Assert.That(revised.Contour.AddedSectionArea, Is.EqualTo(0.5m));
            Assert.That(revised.Contour.Panels.Single(p => p.IsSloped).Faces,
                Is.EquivalentTo(new[] { new BastionHullFace(default, GridDirection.Up),
                    new BastionHullFace(new GridPosition(1, 1), GridDirection.Left) }));
            Assert.That(hull.CompartmentCount, Is.EqualTo(15));
            Assert.That(hull.IsHullCell(new GridPosition(0, 1)), Is.False);
            Assert.That(revised.Power.PowerReserve, Is.EqualTo(flat.Power.PowerReserve));
            Assert.That(revised.Propulsion.AvailableHorsePower, Is.EqualTo(mobile ? 2400m : 0m));
            Assert.That(rig.Store.AmmoStorage.GetFullPackageCount(rig.Package.Id), Is.EqualTo(1));
            Assert.That(rig.Gun.WeaponMounts.Single().Magazine.RemainingRounds, Is.EqualTo(8));
            Assert.That(rig.Quarters.OccupyingBrigadeIds, Is.EquivalentTo(new[] { guns.Id, beam.Id }));

            rig.GunLadder.SetState(ModulePassageState.Blocked);
            var blocked = BastionDesignValidator.Assess(hull, mission);
            Assert.That(blocked.CanApply, Is.True);
            Assert.That(blocked.CanDeploy, Is.False);
            Assert.That(blocked.Contour.SlopedPanelCount, Is.EqualTo(1));
            rig.StoreDoor.SetState(ModulePassageState.Open);
            Assert.That(BastionDesignValidator.Assess(hull, mission).CanDeploy, Is.True);
        }

        [TestCase(ModuleDefinitionIds.StandardAmmoStorage)]
        [TestCase(ModuleDefinitionIds.StandardVentilation)]
        [TestCase(ModuleDefinitionIds.StandardCrewQuarters)]
        [TestCase(ModuleDefinitionIds.StandardRepairBay)]
        [TestCase(ModuleDefinitionIds.StandardGeneratorRoom)]
        public void ASharedCatalogIdCannotHideChangedCapacityOrConsumption(string id)
        {
            var source = GameModuleDefinitions.CreateCatalog().GetRequired(id);
            IModuleFeatureDefinition replacement = id switch
            {
                ModuleDefinitionIds.StandardAmmoStorage => new AmmoStorageFeatureDefinition(120, 25),
                ModuleDefinitionIds.StandardVentilation => new VentilationFeatureDefinition(25, 8, 10),
                ModuleDefinitionIds.StandardCrewQuarters => new CrewAccommodationFeatureDefinition(8, 12, 19),
                ModuleDefinitionIds.StandardRepairBay => new RepairSupportFeatureDefinition(20, 3, 100),
                ModuleDefinitionIds.StandardGeneratorRoom => new PowerGenerationFeatureDefinition(40, 0),
                _ => throw new ArgumentOutOfRangeException(nameof(id))
            };
            var altered = new ModuleDefinition(id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.MassKg, source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption, source.ActivePowerConsumption,
                source.HeatGeneration, source.CrewRequirement, new[] { replacement });
            var hull = new Bastion("Changed specification", source.Size.Width, 1);
            var placed = hull.TryInstallModule(altered, default);
            Assert.That(placed.IsSuccess, Is.True);
            var report = BastionDesignValidator.Assess(hull);
            Assert.That(report.CanApply, Is.False);
            Assert.That(report.Issues.Single(i => i.Code == BastionDesignIssueCode.DefinitionMismatch).ModuleId,
                Is.EqualTo(placed.Module.Id));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReservedTurretAndLadderNeedOpenSkyAboveTheStation(bool enclosed)
        {
            var cells = new BastionHullMask(3, 3).EnumerateCells()
                .Where(c => c.X != 1 || c.Deck == 0 || (enclosed && c.Deck == 2));
            var hull = new Bastion("Terrace", 3, 3, new BastionHullMask(3, 3, cells));
            var station = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.CrewedTurretStation);
            var shaft = new ModuleDefinition("tall.shaft", "test.shaft", ModuleCategory.Logistics,
                ModuleType.CargoShaft, new GridSize(1, 3), 1, 1, 100, 60, 25, 0, 0, 0,
                new CrewRequirement(0, 0, 0), null);
            Assert.That(hull.TryInstallModule(shaft, default).IsSuccess, Is.True);
            var cell = new GridPosition(1, 0);
            var placed = hull.TryInstallModule(station, cell);
            Assert.That(placed.IsSuccess, Is.True);
            var face = new BastionHullFace(cell, GridDirection.Up);
            Assert.That(hull.HullMask.IsExteriorFace(face), Is.True);

            // Both low-level socket reservations succeed even on the floor of a sealed cavity.
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var zone = new[] { new BastionAttachmentLocalBounds(1m, 1m, 2m, 1.5m) };
            Assert.That(hull.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(),
                new[] { face }, empty, empty, zone,
                new BastionExteriorSocketBinding(placed.Module.Id, "turret", face))), Is.True);
            Assert.That(hull.TryInstallExteriorOpening(new BastionExteriorOpening(Guid.NewGuid(), face,
                BastionExteriorOpeningType.Hatch, 0.25m, 0.75m,
                new BastionExteriorSocketBinding(placed.Module.Id, "ladder", face))), Is.True);

            var catalog = new ModuleDefinitionCatalog(new[] { shaft, station });
            var report = BastionDesignValidator.Assess(hull, catalog: catalog);
            Assert.That(report.CanApply, Is.EqualTo(!enclosed));
            Assert.That(report.Issues.Any(i => i.Code == BastionDesignIssueCode.MissingTurretAccess &&
                i.ModuleId == placed.Module.Id && i.Cell == cell), Is.EqualTo(enclosed));
        }
    }
}
