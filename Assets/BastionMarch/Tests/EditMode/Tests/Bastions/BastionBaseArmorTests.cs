using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionBaseArmorTests
    {
        private static ArmorLayerDefinition Armor() => new ArmorLayerDefinition("base", 100L, 30L, 20L, 50);
        private static BastionHullFace Face(int x, int deck, GridDirection direction) =>
            new BastionHullFace(new GridPosition(x, deck), direction);

        [Test]
        public void UnconfiguredHullDoesNotInventArmor()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = Face(0, 0, GridDirection.Up);
            Assert.That(bastion.BaseArmorDefinition, Is.Null);
            Assert.That(bastion.TryGetBaseArmor(face, out var state), Is.False);
            Assert.That(state, Is.Null);
            Assert.That(bastion.TryApplyBaseArmorDamage(face, 5L, out state), Is.False);
            Assert.That(state, Is.Null);
        }

        [Test]
        public void OneDefinitionProvidesIndependentIntegrityOnEachExteriorFace()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = Armor();
            Assert.That(bastion.TryConfigureBaseArmor(definition), Is.True);
            var left = Face(0, 0, GridDirection.Left);
            var roof = Face(0, 0, GridDirection.Up);
            var otherRoof = Face(1, 0, GridDirection.Up);
            Assert.That(bastion.TryGetBaseArmor(left, out var before), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(left, 40L, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(60L));
            Assert.That(before.CurrentIntegrity, Is.EqualTo(100L));
            Assert.That(damaged.Definition, Is.SameAs(definition));
            foreach (var face in new[] { roof, otherRoof })
            {
                Assert.That(bastion.TryGetBaseArmor(face, out var untouched), Is.True);
                Assert.That(untouched.IsIntact, Is.True);
                Assert.That(untouched.Definition, Is.SameAs(definition));
            }
            Assert.That(bastion.TryApplyBaseArmorDamage(left, long.MaxValue, out var destroyed), Is.True);
            Assert.That(destroyed.IsDestroyed, Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(60L));
            Assert.That(bastion.TryGetBaseArmor(left, out var current), Is.True);
            Assert.That(current, Is.SameAs(destroyed));
        }

        [Test]
        public void ConfigurationCannotRestoreDamageOrChangeMaterial()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var definition = Armor();
            var face = Face(0, 0, GridDirection.Right);
            Assert.Throws<ArgumentNullException>(() => bastion.TryConfigureBaseArmor(null));
            Assert.That(bastion.TryConfigureBaseArmor(definition), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(face, 35L, out var damaged), Is.True);
            Assert.That(bastion.TryConfigureBaseArmor(definition), Is.False);
            Assert.That(bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("other", 200L, 50L, 40L, 90)), Is.False);
            Assert.That(bastion.BaseArmorDefinition, Is.SameAs(definition));
            Assert.That(bastion.TryGetBaseArmor(face, out var current), Is.True);
            Assert.That(current, Is.SameAs(damaged));
        }

        [Test]
        public void OnlyActualExteriorFacesOfIrregularMaskHaveBaseArmor()
        {
            var mask = new BastionHullMask(3, 1, new[] { new GridPosition(0, 0), new GridPosition(1, 0) });
            var bastion = new Bastion("Hull", 3, 1, mask);
            Assert.That(bastion.TryConfigureBaseArmor(Armor()), Is.True);
            Assert.That(bastion.TryGetBaseArmor(Face(1, 0, GridDirection.Right), out _), Is.True);
            foreach (var face in new[] { Face(0, 0, GridDirection.Right), Face(1, 0, GridDirection.Left), Face(2, 0, GridDirection.Up) })
            {
                Assert.That(bastion.TryGetBaseArmor(face, out var state), Is.False);
                Assert.That(state, Is.Null);
                Assert.That(bastion.TryApplyBaseArmorDamage(face, 20L, out state), Is.False);
                Assert.That(state, Is.Null);
            }
        }

        [Test]
        public void ArmorAndModuleDurabilityAreIndependentAndRemovalDoesNotResetArmor()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            var module = placed.Module;
            var face = Face(0, 0, GridDirection.Up);
            Assert.That(bastion.TryConfigureBaseArmor(Armor()), Is.True);
            var durability = module.CurrentDurability;
            Assert.That(bastion.TryApplyBaseArmorDamage(face, 45L, out var damaged), Is.True);
            Assert.That(module.CurrentDurability, Is.EqualTo(durability));
            Assert.That(bastion.TryRemoveModule(module.Id, out _), Is.True);
            Assert.That(bastion.TryGetBaseArmor(face, out var current), Is.True);
            Assert.That(current, Is.SameAs(damaged));
        }

        [Test]
        public void ZeroAndInvalidDamageDoNotChangeIntegrity()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = Face(0, 0, GridDirection.Down);
            Assert.That(bastion.TryConfigureBaseArmor(Armor()), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(face, 0L, out var unchanged), Is.True);
            Assert.That(unchanged.IsIntact, Is.True);
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryApplyBaseArmorDamage(face, -1L, out _));
            Assert.That(bastion.TryGetBaseArmor(face, out var current), Is.True);
            Assert.That(current.IsIntact, Is.True);
        }

        [Test]
        public void FirstBaseConfigurationRemainsAllowedAfterSessionClaimButCannotResetDamage()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = Face(0, 0, GridDirection.Up);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.Bastion, Is.SameAs(bastion));
            var definition = Armor();
            Assert.That(bastion.TryConfigureBaseArmor(definition), Is.True);
            Assert.That(bastion.TryGetBaseArmor(face, out var initial), Is.True);
            Assert.That(bastion.TryApplyBaseArmorDamage(face, 30L, out var damaged), Is.True);
            Assert.That(bastion.TryConfigureBaseArmor(Armor()), Is.False);
            Assert.That(bastion.BaseArmorDefinition, Is.SameAs(definition));
            Assert.That(bastion.TryGetBaseArmor(face, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(damaged));
            Assert.That(initial.CurrentIntegrity, Is.EqualTo(100L));
            Assert.That(retained.CurrentIntegrity, Is.EqualTo(70L));
        }

        [Test]
        public void SharedDefinitionAcrossBastionsDoesNotShareDamage()
        {
            var first = new Bastion("First", 1, 1);
            var second = new Bastion("Second", 1, 1);
            var definition = Armor();
            var face = Face(0, 0, GridDirection.Left);
            Assert.That(first.TryConfigureBaseArmor(definition), Is.True);
            Assert.That(second.TryConfigureBaseArmor(definition), Is.True);
            Assert.That(first.TryApplyBaseArmorDamage(face, 100L, out var destroyed), Is.True);
            Assert.That(destroyed.IsDestroyed, Is.True);
            Assert.That(second.TryGetBaseArmor(face, out var intact), Is.True);
            Assert.That(intact.IsIntact, Is.True);
        }
    }
}
