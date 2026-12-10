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
    public sealed class BastionPartitionArmorTests
    {
        private static ArmorLayerDefinition Armor() => new ArmorLayerDefinition("partition", 100L, 20L, 10L, 30);
        private static GridBoundarySegment Edge(int x1, int deck1, int x2, int deck2) =>
            new GridBoundarySegment(new GridPosition(x1, deck1), new GridPosition(x2, deck2));

        [Test]
        public void UnconfiguredAndInvalidBoundariesHaveNoInventedProtection()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var edge = Edge(0, 0, 1, 0);
            Assert.That(bastion.TryGetPartitionArmor(edge, out var state), Is.False);
            Assert.That(state, Is.Null);
            Assert.That(bastion.TryApplyPartitionArmorDamage(edge, 5L, out _), Is.False);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor()), Is.True);
            foreach (var invalid in new[] { default(GridBoundarySegment), Edge(0, 0, 0, 1) })
            {
                Assert.That(bastion.TryGetPartitionArmor(invalid, out state), Is.False);
                Assert.That(state, Is.Null);
                Assert.That(bastion.TryInstallPartitionReinforcement(invalid, Armor()), Is.False);
                Assert.That(bastion.TryApplyPartitionArmorDamage(invalid, 10L, out _), Is.False);
            }
        }

        [Test]
        public void CanonicalEdgeSharesDamageInBothDirectionsButNotWithOtherEdges()
        {
            var bastion = new Bastion("Hull", 3, 1);
            var definition = Armor();
            Assert.That(bastion.TryConfigurePartitionArmor(definition), Is.True);
            var edge = Edge(0, 0, 1, 0);
            Assert.That(bastion.TryGetPartitionArmor(edge, out var before), Is.True);
            Assert.That(bastion.TryApplyPartitionArmorDamage(edge, 30L, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(70L));
            Assert.That(before.CurrentIntegrity, Is.EqualTo(100L));
            Assert.That(bastion.TryGetPartitionArmor(Edge(1, 0, 0, 0), out var reverse), Is.True);
            Assert.That(reverse, Is.SameAs(damaged));
            Assert.That(bastion.TryGetPartitionArmor(Edge(1, 0, 2, 0), out var other), Is.True);
            Assert.That(other.IsIntact, Is.True);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor()), Is.False);
            Assert.That(bastion.PartitionArmorDefinition, Is.SameAs(definition));
        }

        [Test]
        public void ReinforcementAndBaseAndExteriorHaveIndependentIntegrity()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var edge = Edge(0, 0, 1, 0);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var definition = Armor();
            Assert.That(bastion.TryConfigureBaseArmor(definition), Is.True);
            Assert.That(bastion.TryConfigurePartitionArmor(definition), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, definition), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, definition), Is.False);
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(edge, long.MaxValue, out var destroyed), Is.True);
            Assert.That(destroyed.IsDestroyed, Is.True);
            Assert.That(bastion.TryGetPartitionArmor(edge, out var baseState), Is.True);
            Assert.That(baseState.IsIntact, Is.True);
            Assert.That(bastion.TryApplyPartitionArmorDamage(edge, 25L, out var damaged), Is.True);
            Assert.That(damaged.CurrentIntegrity, Is.EqualTo(75L));
            Assert.That(bastion.TryGetBaseArmor(face, out var exterior), Is.True);
            Assert.That(exterior.IsIntact, Is.True);
            Assert.That(bastion.TryGetPartitionReinforcement(edge, out var current), Is.True);
            Assert.That(current, Is.SameAs(destroyed));
        }

        [Test]
        public void HiddenPartitionDoesNotExistForContactsAndRetainsHistoryOnReturn()
        {
            var bastion = new Bastion("Hull", 2, 2);
            var edge = Edge(0, 0, 1, 0);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor()), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, Armor()), Is.True);
            Assert.That(bastion.TryApplyPartitionArmorDamage(edge, 30L, out var damaged), Is.True);
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(edge, 50L, out var reinforced), Is.True);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            Assert.That(bastion.TryGetPartitionArmor(edge, out _), Is.False);
            Assert.That(bastion.TryGetPartitionReinforcement(edge, out _), Is.False);
            Assert.That(bastion.TryApplyPartitionArmorDamage(edge, 10L, out _), Is.False);
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(edge, 10L, out _), Is.False);
            Assert.That(bastion.TryRemoveModule(placed.Module.Id, out _), Is.True);
            Assert.That(bastion.TryGetPartitionArmor(edge, out var restored), Is.True);
            Assert.That(restored, Is.SameAs(damaged));
            Assert.That(bastion.TryGetPartitionReinforcement(edge, out var current), Is.True);
            Assert.That(current, Is.SameAs(reinforced));
        }

        [Test]
        public void HiddenReinforcementCanBeExplicitlyRemovedDuringConstruction()
        {
            var bastion = new Bastion("Hull", 2, 2);
            var edge = Edge(0, 0, 1, 0);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, Armor()), Is.True);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            Assert.That(bastion.TryRemovePartitionReinforcement(edge, out var removed), Is.True);
            Assert.That(removed.IsIntact, Is.True);
            Assert.That(bastion.TryRemoveModule(placed.Module.Id, out _), Is.True);
            Assert.That(bastion.TryGetPartitionReinforcement(edge, out _), Is.False);
        }

        [Test]
        public void SessionLocksConstructionButNotDamage()
        {
            var bastion = new Bastion("Hull", 3, 1);
            var edge = Edge(0, 0, 1, 0);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor()), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, Armor()), Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.Bastion, Is.SameAs(bastion));
            Assert.That(bastion.TryRemovePartitionReinforcement(edge, out _), Is.False);
            Assert.That(bastion.TryInstallPartitionReinforcement(Edge(1, 0, 2, 0), Armor()), Is.False);
            Assert.That(bastion.TryApplyPartitionArmorDamage(edge, 20L, out var baseState), Is.True);
            Assert.That(baseState.CurrentIntegrity, Is.EqualTo(80L));
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(edge, 60L, out var reinforced), Is.True);
            Assert.That(reinforced.CurrentIntegrity, Is.EqualTo(40L));
        }

        [Test]
        public void InvalidDamageAndNullDefinitionsAreRejectedWithoutMutation()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var edge = Edge(0, 0, 1, 0);
            Assert.Throws<ArgumentNullException>(() => bastion.TryConfigurePartitionArmor(null));
            Assert.Throws<ArgumentNullException>(() => bastion.TryInstallPartitionReinforcement(edge, null));
            Assert.That(bastion.TryConfigurePartitionArmor(Armor()), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(edge, Armor()), Is.True);
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryApplyPartitionArmorDamage(edge, -1L, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryApplyPartitionReinforcementDamage(edge, -1L, out _));
            Assert.That(bastion.TryGetPartitionArmor(edge, out var state), Is.True);
            Assert.That(state.IsIntact, Is.True);
            Assert.That(bastion.TryGetPartitionReinforcement(edge, out state), Is.True);
            Assert.That(state.IsIntact, Is.True);
        }
    }
}
