using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionRoofPlacementTests
    {
        private static readonly BastionAttachmentLocalBounds[] Empty = Array.Empty<BastionAttachmentLocalBounds>();

        private static BastionHullFace Roof(int x) =>
            new BastionHullFace(new GridPosition(x, 0), GridDirection.Up);

        private static BastionAttachmentLocalBounds Zone(decimal left, decimal right, decimal bottom = 1m) =>
            new BastionAttachmentLocalBounds(left, bottom, right, bottom + 0.4m);

        private static ModuleInstance InstallStation(Bastion hull, int x,
            ModuleCategory category = ModuleCategory.Combat, ModuleType type = ModuleType.WeaponPlatform,
            WorkType job = WorkType.Gunnery, GridDirection hatchDirection = GridDirection.Up)
        {
            var definition = new ModuleDefinition("test.station", "test.station", category, type,
                new GridSize(1, 1), 1, 1, 100, 60, 25, 0, 0, 0,
                new CrewRequirement(new[] { new ModuleWorkRequirement(job, 1, 2, 3) }),
                new IModuleFeatureDefinition[]
                {
                    new ExteriorSocketFeatureDefinition("base", ExteriorSocketFunction.WeaponMount,
                        default, GridDirection.Up),
                    new ExteriorSocketFeatureDefinition("ladder", ExteriorSocketFunction.InfantryHatch,
                        default, hatchDirection)
                });
            var installed = hull.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(installed.IsSuccess, Is.True);
            return installed.Module;
        }

        [Test]
        public void AGameStationSupportsAnExternalCrewedTurretWithoutProvidingFreeFirepower()
        {
            var hull = new Bastion("Battery", 2, 1);
            var catalog = GameModuleDefinitions.CreateCatalog();
            var station = hull.TryInstallModule(catalog.GetRequired(ModuleDefinitionIds.CrewedTurretStation), default);
            Assert.That(station.IsSuccess, Is.True);
            Assert.That(station.Module.WeaponMounts, Is.Empty);
            Assert.That(hull.TryInstallModule(catalog.GetRequired(ModuleDefinitionIds.ProjectileWeaponPlatform),
                new GridPosition(1, 0)).IsSuccess, Is.True);
            Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.CrewedTurret, Zone(0m, 1m)),
                Is.EqualTo(RoofPlacementResult.Available));
            Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.CrewedTurret, Zone(1m, 2m)),
                Is.EqualTo(RoofPlacementResult.MissingTurretSockets));
            Assert.That(hull.ExteriorOpeningCount, Is.Zero);
            Assert.That(hull.ExteriorAttachmentCount, Is.Zero);
        }

        [TestCase(RoofEquipmentKind.FullyAutomatedTurret)]
        [TestCase(RoofEquipmentKind.Antenna)]
        [TestCase(RoofEquipmentKind.Radar)]
        [TestCase(RoofEquipmentKind.MachineGun)]
        [TestCase(RoofEquipmentKind.FixedAirDefense)]
        public void IndependentEquipmentUsesFreeRoofWithoutAnInteriorStation(RoofEquipmentKind kind)
        {
            var hull = new Bastion("Hull", 2, 1);
            Assert.That(BastionRoofPlacement.Assess(hull, kind, Zone(0.5m, 2m)),
                Is.EqualTo(RoofPlacementResult.Available));
            Assert.That(hull.ModuleCount, Is.Zero);
            Assert.That(hull.ExteriorAttachmentCount, Is.Zero);
            Assert.That(hull.ExteriorOpeningCount, Is.Zero);
        }

        [Test]
        public void RoofRequiresAValidHalfCellIntervalAtDeckHeight()
        {
            var hull = new Bastion("Hull", 2, 2);
            const RoofEquipmentKind kind = RoofEquipmentKind.Antenna;
            foreach (var zone in new[] { default, Zone(0m, 0.25m, 2m), Zone(0.25m, 1m, 2m), Zone(0m, 1m, 1.5m) })
                Assert.That(BastionRoofPlacement.Assess(hull, kind, zone),
                    Is.EqualTo(RoofPlacementResult.InvalidFootprint));
            foreach (var zone in new[] { Zone(-0.5m, 1m, 2m), Zone(1m, 2.5m, 2m), Zone(0m, 1m), Zone(0m, 1m, 3m) })
                Assert.That(BastionRoofPlacement.Assess(hull, kind, zone),
                    Is.EqualTo(RoofPlacementResult.NotOnRoof));
            Assert.Throws<ArgumentNullException>(() => BastionRoofPlacement.Assess(null, kind, default));
            Assert.Throws<ArgumentOutOfRangeException>(() => BastionRoofPlacement.Assess(hull,
                (RoofEquipmentKind)999, Zone(0m, 1m, 2m)));
        }

        [Test]
        public void SteppedRoofAllowsLowerTerraceButRejectsOverhangAndMissingSupport()
        {
            var mask = new BastionHullMask(4, 3, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(3, 0),
                new GridPosition(1, 2)
            });
            var hull = new Bastion("Hull", 4, 3, mask);
            RoofPlacementResult Check(BastionAttachmentLocalBounds zone) =>
                BastionRoofPlacement.Assess(hull, RoofEquipmentKind.Radar, zone);

            Assert.That(Check(Zone(0m, 1m)), Is.EqualTo(RoofPlacementResult.Available));
            Assert.That(Check(Zone(1m, 2m, 3m)), Is.EqualTo(RoofPlacementResult.Available));
            Assert.That(mask.IsExteriorFace(Roof(1)), Is.True);
            Assert.That(Check(Zone(0m, 1.5m)), Is.EqualTo(RoofPlacementResult.NotOnRoof));
            Assert.That(Check(Zone(2.5m, 4m)), Is.EqualTo(RoofPlacementResult.NotOnRoof));
        }

        [Test]
        public void TwoTripodsFitOneRoofFaceAndReserveOnlyTheirOwnHalf()
        {
            var hull = new Bastion("Hull", 1, 1);
            var left = Zone(0m, 0.5m);
            var right = Zone(0.5m, 1m);
            foreach (var zone in new[] { left, right })
            {
                Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.MachineGun, zone),
                    Is.EqualTo(RoofPlacementResult.Available));
                var mount = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof(0) }, Empty, Empty,
                    new[] { zone });
                Assert.That(hull.TryInstallExteriorAttachment(mount), Is.True);
                Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.Antenna, zone),
                    Is.EqualTo(RoofPlacementResult.MountingZoneOccupied));
            }
            Assert.That(hull.ExteriorAttachmentCount, Is.EqualTo(2));
            Assert.That(hull.CompartmentCount, Is.EqualTo(1));
        }

        [Test]
        public void RoofOpeningOnlyBlocksItsIntervalEvenWhenEquipmentSpansTwoFaces()
        {
            var hull = new Bastion("Hull", 2, 1);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), Roof(1),
                BastionExteriorOpeningType.Hatch, 0.5m, 0.9m);
            Assert.That(hull.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.FixedAirDefense, Zone(0m, 1.5m)),
                Is.EqualTo(RoofPlacementResult.Available));
            Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.FullyAutomatedTurret, Zone(0m, 2m)),
                Is.EqualTo(RoofPlacementResult.OpeningConflict));
        }

        [Test]
        public void CrewedTurretRequiresAnUnambiguousStationDirectlyUnderItsAxis()
        {
            var hull = new Bastion("Hull", 3, 1);
            var station = InstallStation(hull, 1);
            RoofPlacementResult Check(decimal start, decimal end) =>
                BastionRoofPlacement.Assess(hull, RoofEquipmentKind.CrewedTurret, Zone(start, end));

            Assert.That(Check(0m, 2m), Is.EqualTo(RoofPlacementResult.AxisOnCellBoundary));
            Assert.That(Check(0m, 1.5m), Is.EqualTo(RoofPlacementResult.MissingGunneryStation));
            Assert.That(Check(0m, 3m), Is.EqualTo(RoofPlacementResult.Available));
            Assert.That(Check(0.5m, 2.5m), Is.EqualTo(RoofPlacementResult.Available));
            Assert.That(hull.IsExteriorSocketReserved(station.Id, "ladder"), Is.False);
            Assert.That(hull.IsExteriorSocketReserved(station.Id, "base"), Is.False);
            Assert.That(hull.ExteriorAttachmentCount, Is.Zero);
            Assert.That(hull.ExteriorOpeningCount, Is.Zero);
        }

        [TestCase(ModuleCategory.Command, ModuleType.CommandPost, WorkType.Gunnery)]
        [TestCase(ModuleCategory.Medical, ModuleType.MedicalBay, WorkType.Gunnery)]
        [TestCase(ModuleCategory.Combat, ModuleType.WeaponPlatform, WorkType.General)]
        public void SocketsAloneCannotCreateAGunneryStation(ModuleCategory category, ModuleType type, WorkType job)
        {
            var hull = new Bastion("Hull", 1, 1);
            InstallStation(hull, 0, category, type, job);
            Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.CrewedTurret, Zone(0m, 1m)),
                Is.EqualTo(RoofPlacementResult.MissingGunneryStation));
            Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.FullyAutomatedTurret, Zone(0m, 1m)),
                Is.EqualTo(RoofPlacementResult.Available));
        }

        [Test]
        public void SideHatchCannotProvideAccessToACrewedTurret()
        {
            var hull = new Bastion("Hull", 1, 1);
            InstallStation(hull, 0, hatchDirection: GridDirection.Left);
            Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.CrewedTurret, Zone(0m, 1m)),
                Is.EqualTo(RoofPlacementResult.MissingTurretSockets));
        }

        [Test]
        public void ExistingSocketBindingAndHatchProtectionAreCheckedAgainstTheCurrentHull()
        {
            var hull = new Bastion("Hull", 1, 1);
            var station = InstallStation(hull, 0);
            var mount = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof(0) }, Empty, Empty,
                Empty, new BastionExteriorSocketBinding(station.Id, "base", Roof(0)));
            RoofPlacementResult Check() =>
                BastionRoofPlacement.Assess(hull, RoofEquipmentKind.CrewedTurret, Zone(0m, 1m));
            Assert.That(hull.TryInstallExteriorAttachment(mount), Is.True);
            Assert.That(Check(), Is.EqualTo(RoofPlacementResult.SocketOccupied));
            Assert.That(hull.TryRemoveExteriorAttachment(mount.Id, out _), Is.True);
            var plate = new ArmorLayerDefinition("test.plate", 80L, 40L, 20L, 100);
            Assert.That(hull.TryInstallAdditionalArmorPlate(Roof(0), plate), Is.True);
            Assert.That(Check(), Is.EqualTo(RoofPlacementResult.HatchBlocked));
            Assert.That(hull.TryRemoveAdditionalArmorPlate(Roof(0), out _), Is.True);
            Assert.That(Check(), Is.EqualTo(RoofPlacementResult.Available));
        }
    }
}
