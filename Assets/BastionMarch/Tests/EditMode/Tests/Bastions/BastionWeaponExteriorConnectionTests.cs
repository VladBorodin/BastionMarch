using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionWeaponExteriorConnectionTests
    {
        private static WeaponMountFeatureDefinition Weapon(string key) =>
            new WeaponMountFeatureDefinition(key, "test-weapon", WeaponDeliveryMode.DirectProjectile,
                0, 0, 0, 0, 0, 0);

        private static ExteriorSocketFeatureDefinition Socket(string key, ExteriorSocketFunction function,
            int x, GridDirection direction, string mountKey = null) =>
            new ExteriorSocketFeatureDefinition(key, function, new GridPosition(x, 0), direction, mountKey);

        private static ModuleDefinition Definition(params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            return new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                new GridSize(2, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration, source.CrewRequirement, features);
        }

        private static Guid Install(Bastion bastion, params IModuleFeatureDefinition[] features)
        {
            var placed = bastion.TryInstallModule(Definition(features), new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            return placed.Module.Id;
        }

        private static BastionHullFace Face(int x, GridDirection direction) =>
            new BastionHullFace(new GridPosition(x, 0), direction);

        private static BastionExteriorAttachment Attachment(Guid id, string socketKey, BastionHullFace face)
        {
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            return new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, empty, empty, empty,
                new BastionExteriorSocketBinding(id, socketKey, face));
        }

        private static BastionWeaponExteriorConnection Query(Bastion bastion, Guid moduleId, string mountKey) =>
            BastionWeaponExteriorConnectionQuery.Assess(bastion, moduleId, mountKey);

        [Test]
        public void OneCompartmentCanHostIndependentGunTurretAndRoofHatch()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, Weapon("gun"), Weapon("turret"),
                Socket("gun-port", ExteriorSocketFunction.WeaponPort, 0, GridDirection.Left, "gun"),
                Socket("turret-base", ExteriorSocketFunction.WeaponMount, 0, GridDirection.Up, "turret"),
                Socket("roof-hatch", ExteriorSocketFunction.InfantryHatch, 1, GridDirection.Up));
            var side = Face(0, GridDirection.Left);
            var roof = Face(0, GridDirection.Up);
            var hatchFace = Face(1, GridDirection.Up);
            var port = new BastionExteriorOpening(Guid.NewGuid(), side, BastionExteriorOpeningType.WeaponPort,
                0.2m, 0.8m, new BastionExteriorSocketBinding(id, "gun-port", side));
            var turret = Attachment(id, "turret-base", roof);
            var hatch = new BastionExteriorOpening(Guid.NewGuid(), hatchFace, BastionExteriorOpeningType.Hatch,
                0.2m, 0.8m, new BastionExteriorSocketBinding(id, "roof-hatch", hatchFace));
            Assert.That(bastion.TryInstallExteriorOpening(port), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(turret), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(hatch), Is.True);
            var gunLink = Query(bastion, id, "gun");
            var turretLink = Query(bastion, id, "turret");
            Assert.That(gunLink.Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.Connected));
            Assert.That(gunLink.Opening, Is.SameAs(port));
            Assert.That(gunLink.Attachment, Is.Null);
            Assert.That(turretLink.Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.Connected));
            Assert.That(turretLink.Attachment, Is.SameAs(turret));
            Assert.That(turretLink.Opening, Is.Null);
            Assert.That(bastion.TryGetModule(id, out var module), Is.True);
            Assert.That(module.TryGetWeaponMount("gun", out var gunMount), Is.True);
            Assert.That(module.TryGetWeaponMount("turret", out var turretMount), Is.True);
            Assert.That(gunMount, Is.Not.SameAs(turretMount));

            Assert.That(bastion.TryRemoveExteriorAttachment(turret.Id, out _), Is.True);
            Assert.That(Query(bastion, id, "turret").Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.ExteriorElementMissing));
            Assert.That(Query(bastion, id, "gun").Opening, Is.SameAs(port));
            Assert.That(turretLink.Attachment, Is.SameAs(turret));
            Assert.That(bastion.IsExteriorSocketReserved(id, "roof-hatch"), Is.True);
        }

        [Test]
        public void MissingElementNeverFallsBackToAnotherSocketOrLegacyGeometry()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, Weapon("gun"),
                Socket("correct", ExteriorSocketFunction.WeaponMount, 0, GridDirection.Up, "gun"),
                Socket("other", ExteriorSocketFunction.WeaponMount, 1, GridDirection.Up));
            Assert.That(bastion.TryInstallExteriorAttachment(Attachment(id, "other", Face(1, GridDirection.Up))), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(),
                new[] { Face(0, GridDirection.Up) })), Is.True);
            var result = Query(bastion, id, "gun");
            Assert.That(result.Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.ExteriorElementMissing));
            Assert.That(result.Socket.SocketKey, Is.EqualTo("correct"));
            Assert.That(result.Attachment, Is.Null);
            Assert.That(result.Opening, Is.Null);
        }

        [Test]
        public void UnconfiguredAndMissingWeaponAreDistinct()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, Weapon("legacy"), Socket("unlinked", ExteriorSocketFunction.WeaponPort, 0, GridDirection.Left));
            Assert.That(Query(bastion, id, "legacy").Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.SocketNotConfigured));
            Assert.That(Query(bastion, id, "Legacy").Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.WeaponMountNotFound));
            Assert.That(Query(bastion, Guid.NewGuid(), "legacy").Status, Is.EqualTo(BastionWeaponExteriorConnectionStatus.ModuleNotFound));
        }

        [Test]
        public void UnknownOrAmbiguousWeaponKeyIsRejectedAtDefinitionCreation()
        {
            var socket = Socket("port", ExteriorSocketFunction.WeaponPort, 0, GridDirection.Left, "gun");
            Assert.Throws<ArgumentException>(() => Definition(socket));
            Assert.Throws<ArgumentException>(() => Definition(Weapon("Gun"), socket));
            Assert.Throws<ArgumentException>(() => Definition(Weapon("gun"), Weapon("gun"), socket));
        }

        [Test]
        public void OneMountCannotClaimTwoSocketsInInitialModel()
        {
            Assert.Throws<ArgumentException>(() => Definition(Weapon("gun"),
                Socket("port", ExteriorSocketFunction.WeaponPort, 0, GridDirection.Left, "gun"),
                Socket("roof", ExteriorSocketFunction.WeaponMount, 0, GridDirection.Up, "gun")));
        }

        [TestCase(ExteriorSocketFunction.InfantryHatch)]
        [TestCase(ExteriorSocketFunction.GarageGate)]
        public void NonWeaponSocketsCannotClaimMount(ExteriorSocketFunction function)
        {
            Assert.Throws<ArgumentException>(() => Socket("exit", function, 0, GridDirection.Up, "gun"));
        }

        [Test]
        public void BlankMountKeyAndInvalidQueryAreRejected()
        {
            Assert.Throws<ArgumentException>(() => Socket("port", ExteriorSocketFunction.WeaponPort, 0, GridDirection.Left, " "));
            Assert.Throws<ArgumentNullException>(() => Query(null, Guid.NewGuid(), "gun"));
            var bastion = new Bastion("Hull", 2, 1);
            Assert.Throws<ArgumentException>(() => Query(bastion, Guid.Empty, "gun"));
            Assert.Throws<ArgumentException>(() => Query(bastion, Guid.NewGuid(), " "));
        }
    }
}
