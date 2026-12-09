using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleWeaponLaunchPositionQueryTests
    {
        private static WeaponMountFeatureDefinition Weapon(string key) =>
            new WeaponMountFeatureDefinition(key, "test-weapon", WeaponDeliveryMode.DirectProjectile,
                0, 0, 0, 0, 0, 0);

        private static ExteriorSocketFeatureDefinition Socket(string key, ExteriorSocketFunction function,
            int x, GridDirection direction, string mountKey, ExteriorWeaponLaunchAnchor anchor) =>
            new ExteriorSocketFeatureDefinition(key, function, new GridPosition(x, 0), direction, mountKey, anchor);

        private static Guid Install(Bastion bastion, int x, params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                new GridSize(2, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration, source.CrewRequirement, features);
            var placed = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(placed.IsSuccess, Is.True);
            return placed.Module.Id;
        }

        private static BastionExteriorOpening Port(Bastion bastion, Guid id, int x)
        {
            var face = new BastionHullFace(new GridPosition(x, 0), GridDirection.Right);
            var port = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.WeaponPort,
                0.2m, 0.8m, new BastionExteriorSocketBinding(id, "port", face));
            Assert.That(bastion.TryInstallExteriorOpening(port), Is.True);
            return port;
        }

        private static BastionExteriorAttachment Turret(Bastion bastion, Guid id, int x)
        {
            var face = new BastionHullFace(new GridPosition(x, 0), GridDirection.Up);
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var turret = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, empty, empty, empty,
                new BastionExteriorSocketBinding(id, "roof", face));
            Assert.That(bastion.TryInstallExteriorAttachment(turret), Is.True);
            return turret;
        }

        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing = BattleFacing.Right,
            decimal x = 100m, decimal y = 20m) => BattleParticipant.FromBastion(bastion, Guid.NewGuid(),
                new BattlePosition(x, y), new BattleGeometry(bastion.Width * 10m, bastion.DeckCount * 8m, facing));

        [TestCase(BattleFacing.Right, 110, 100)]
        [TestCase(BattleFacing.Left, 90, 100)]
        public void IndependentWeaponsUseModuleOffsetScaleAndFacing(BattleFacing facing, int gunX, int turretX)
        {
            var bastion = new Bastion("Hull", 4, 1);
            var id = Install(bastion, 2, Weapon("gun"), Weapon("turret"),
                Socket("port", ExteriorSocketFunction.WeaponPort, 1, GridDirection.Right, "gun", new ExteriorWeaponLaunchAnchor(1m, 0.5m)),
                Socket("roof", ExteriorSocketFunction.WeaponMount, 0, GridDirection.Up, "turret", new ExteriorWeaponLaunchAnchor(0m, 1.5m)));
            var port = Port(bastion, id, 3);
            var turret = Turret(bastion, id, 2);
            var p = Participant(bastion, facing);
            var gun = BattleWeaponLaunchPositionQuery.Assess(p, id, "gun");
            var roof = BattleWeaponLaunchPositionQuery.Assess(p, id, "turret");
            Assert.That(gun.Status, Is.EqualTo(BattleWeaponLaunchPositionStatus.Resolved));
            Assert.That(roof.Status, Is.EqualTo(BattleWeaponLaunchPositionStatus.Resolved));
            Assert.That(gun.Position.Value, Is.EqualTo(new BattlePosition(gunX, 24m)));
            Assert.That(roof.Position.Value, Is.EqualTo(new BattlePosition(turretX, 32m)));
            Assert.That(gun.Connection.Opening, Is.SameAs(port));
            Assert.That(roof.Connection.Attachment, Is.SameAs(turret));
            var moved = BattleWeaponLaunchPositionQuery.Assess(Participant(bastion, facing, 125m, 30m), id, "gun");
            Assert.That(moved.Position.Value, Is.EqualTo(new BattlePosition(gunX + 25m, 34m)));
            Assert.That(gun.Position.Value, Is.EqualTo(new BattlePosition(gunX, 24m)));
            Assert.That(bastion.TryRemoveExteriorAttachment(turret.Id, out _), Is.True);
            Assert.That(BattleWeaponLaunchPositionQuery.Assess(p, id, "turret").Status,
                Is.EqualTo(BattleWeaponLaunchPositionStatus.ConnectionUnavailable));
            Assert.That(BattleWeaponLaunchPositionQuery.Assess(p, id, "gun").Position, Is.EqualTo(gun.Position));
        }

        [TestCase(0)]
        [TestCase(2)]
        [TestCase(3)]
        public void PortOriginMustBeStrictlyInsideModule(int x)
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, 0, Weapon("gun"), Socket("port", ExteriorSocketFunction.WeaponPort,
                1, GridDirection.Right, "gun", new ExteriorWeaponLaunchAnchor(x, 0.5m)));
            Port(bastion, id, 1);
            var result = BattleWeaponLaunchPositionQuery.Assess(Participant(bastion), id, "gun");
            Assert.That(result.Status, Is.EqualTo(BattleWeaponLaunchPositionStatus.AnchorOutsideModule));
            Assert.That(result.Position, Is.Null);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void ExteriorOriginInsideOtherHullCellOrOnBoundaryIsRejected(int deck)
        {
            var bastion = new Bastion("Hull", 4, 1);
            var id = Install(bastion, 2, Weapon("turret"), Socket("roof", ExteriorSocketFunction.WeaponMount,
                0, GridDirection.Up, "turret", new ExteriorWeaponLaunchAnchor(-1.5m, deck)));
            Turret(bastion, id, 2);
            var result = BattleWeaponLaunchPositionQuery.Assess(Participant(bastion), id, "turret");
            Assert.That(result.Status, Is.EqualTo(BattleWeaponLaunchPositionStatus.AnchorInHull));
            Assert.That(result.Position, Is.Null);
        }

        [Test]
        public void MissingAnchorAndMissingConnectionAreDistinctAndNeverGuessed()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, 0, Weapon("gun"), Weapon("legacy"), Socket("port", ExteriorSocketFunction.WeaponPort,
                1, GridDirection.Right, "gun", null));
            var p = Participant(bastion);
            var absent = BattleWeaponLaunchPositionQuery.Assess(p, id, "gun");
            Assert.That(absent.Status, Is.EqualTo(BattleWeaponLaunchPositionStatus.ConnectionUnavailable));
            Assert.That(absent.Connection.Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.ExteriorElementMissing));
            Port(bastion, id, 1);
            var unconfigured = BattleWeaponLaunchPositionQuery.Assess(p, id, "gun");
            Assert.That(unconfigured.Status, Is.EqualTo(BattleWeaponLaunchPositionStatus.AnchorNotConfigured));
            Assert.That(unconfigured.Position, Is.Null);
            Assert.That(BattleWeaponLaunchPositionQuery.Assess(p, id, "legacy").Connection.Status,
                Is.EqualTo(BastionWeaponExteriorConnectionStatus.SocketNotConfigured));
        }

        [Test]
        public void AnchorRequiresExplicitWeaponAssociation()
        {
            Assert.Throws<ArgumentException>(() => Socket("roof", ExteriorSocketFunction.WeaponMount, 0,
                GridDirection.Up, null, new ExteriorWeaponLaunchAnchor(0.5m, 2m)));
        }

        [Test]
        public void OverflowIsReportedWithoutReturningPosition()
        {
            var bastion = new Bastion("Hull", 4, 1);
            var id = Install(bastion, 2, Weapon("turret"), Socket("roof", ExteriorSocketFunction.WeaponMount,
                0, GridDirection.Up, "turret", new ExteriorWeaponLaunchAnchor(decimal.MaxValue, 2m)));
            Turret(bastion, id, 2);
            var result = BattleWeaponLaunchPositionQuery.Assess(Participant(bastion), id, "turret");
            Assert.That(result.Status, Is.EqualTo(BattleWeaponLaunchPositionStatus.CoordinateUnrepresentable));
            Assert.That(result.Position, Is.Null);
        }
    }
}
