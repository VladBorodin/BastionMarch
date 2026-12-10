using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionAdditionalArmorTests
    {
        private static ArmorLayerDefinition Plate() => new ArmorLayerDefinition("plate", 80L, 40L, 20L, 100);
        private static BastionHullFace Face(int x, GridDirection direction = GridDirection.Up) =>
            new BastionHullFace(new GridPosition(x, 0), direction);

        [Test]
        public void OnlyExteriorFacesCanReceiveOnePlate()
        {
            var mask = new BastionHullMask(3, 1, new[] { new GridPosition(0, 0), new GridPosition(1, 0) });
            var bastion = new Bastion("Hull", 3, 1, mask);
            var plate = Plate();
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(0, GridDirection.Right), plate), Is.False);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(2), plate), Is.False);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(1, GridDirection.Right), plate), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(1, GridDirection.Right), plate), Is.False);
            Assert.That(bastion.AdditionalArmorPlateCount, Is.EqualTo(1));
            Assert.That(bastion.BaseArmorDefinition, Is.Null);
        }

        [TestCase(BastionExteriorOpeningType.WeaponPort)]
        [TestCase(BastionExteriorOpeningType.Hatch)]
        [TestCase(BastionExteriorOpeningType.GarageGate)]
        public void FullFacePlateAndOpeningAreMutuallyExclusive(BastionExteriorOpeningType type)
        {
            var bastion = new Bastion("Hull", 2, 1);
            var face = Face(0);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), face, type, 0.4m, 0.6m);
            var definition = Plate();
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(face, definition), Is.False);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(1), definition), Is.True);
            Assert.That(bastion.TryRemoveExteriorOpening(opening.Id, out _), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(face, definition), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.False);
            Assert.That(bastion.TryApplyAdditionalArmorDamage(face, long.MaxValue, out var destroyed), Is.True);
            Assert.That(destroyed.IsDestroyed, Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.False);
            Assert.That(bastion.TryRemoveAdditionalArmorPlate(face, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(destroyed));
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.AdditionalArmorPlateCount, Is.EqualTo(1));
        }

        [Test]
        public void AdditionalPlateDamageDoesNotChangeBaseArmorNeighborsOrModule()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            var module = placed.Module;
            var durability = module.CurrentDurability;
            var plate = Plate();
            Assert.That(bastion.TryConfigureBaseArmor(plate), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(0), plate), Is.True);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(1), plate), Is.True);
            Assert.That(bastion.TryGetAdditionalArmorPlate(Face(0), out var before), Is.True);
            Assert.That(bastion.TryApplyAdditionalArmorDamage(Face(0), 30L, out var damaged), Is.True);
            Assert.That(before.CurrentIntegrity, Is.EqualTo(80L));
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(50L));
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(0), plate), Is.False);
            Assert.That(bastion.TryGetAdditionalArmorPlate(Face(0), out var current), Is.True);
            Assert.That(current, Is.SameAs(damaged));
            Assert.That(bastion.TryGetAdditionalArmorPlate(Face(1), out var neighbor), Is.True);
            Assert.That(neighbor.IsIntact, Is.True);
            Assert.That(bastion.TryGetBaseArmor(Face(0), out var baseArmor), Is.True);
            Assert.That(baseArmor.IsIntact, Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(Face(0), 10L, out _), Is.True);
            Assert.That(bastion.TryGetAdditionalArmorPlate(Face(0), out current), Is.True);
            Assert.That(current, Is.SameAs(damaged));
            Assert.That(module.CurrentDurability, Is.EqualTo(durability));
            Assert.That(bastion.TryRemoveModule(module.Id, out _), Is.True);
            Assert.That(bastion.TryGetAdditionalArmorPlate(Face(0), out current), Is.True);
            Assert.That(current, Is.SameAs(damaged));
        }

        [Test]
        public void MissingAndInvalidOperationsDoNotCreatePlates()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = Face(0);
            Assert.Throws<ArgumentNullException>(() => bastion.TryInstallAdditionalArmorPlate(face, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryApplyAdditionalArmorDamage(face, -1L, out _));
            Assert.That(bastion.TryGetAdditionalArmorPlate(face, out var state), Is.False);
            Assert.That(state, Is.Null);
            Assert.That(bastion.TryApplyAdditionalArmorDamage(face, 20L, out state), Is.False);
            Assert.That(state, Is.Null);
            Assert.That(bastion.TryRemoveAdditionalArmorPlate(face, out state), Is.False);
            Assert.That(state, Is.Null);
            Assert.That(bastion.AdditionalArmorPlateCount, Is.Zero);
        }

        [Test]
        public void SessionPreventsConstructionResetButDoesNotPreventDamage()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = Face(0);
            var plate = Plate();
            Assert.That(bastion.TryInstallAdditionalArmorPlate(face, plate), Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.Bastion, Is.SameAs(bastion));
            Assert.That(bastion.TryApplyAdditionalArmorDamage(face, 20L, out var damaged), Is.True);
            Assert.That(bastion.TryRemoveAdditionalArmorPlate(face, out var removed), Is.False);
            Assert.That(removed, Is.Null);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(face, plate), Is.False);
            Assert.That(bastion.TryInstallAdditionalArmorPlate(Face(0, GridDirection.Left), plate), Is.False);
            Assert.That(bastion.TryGetAdditionalArmorPlate(face, out var current), Is.True);
            Assert.That(current, Is.SameAs(damaged));
        }
    }
}
