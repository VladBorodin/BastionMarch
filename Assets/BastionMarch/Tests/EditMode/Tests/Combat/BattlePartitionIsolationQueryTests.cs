using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattlePartitionIsolationQueryTests
    {
        private static GridBoundarySegment Edge => new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
        private static ArmorLayerDefinition Armor(string id) => new ArmorLayerDefinition(id, 100L, 3L, 3L, 1);
        private static BattleInteriorIsolationState Assess(Bastion bastion) =>
            BattlePartitionIsolationQuery.Assess(bastion, Edge, BattleInteriorIsolationState.Isolated);

        [Test]
        public void ExplicitRuleIsRequiredAndMissingBoundaryIsUnknown()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("partition")), Is.True);
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, Edge), Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, Edge, BattleInteriorIsolationState.NotIsolated),
                Is.EqualTo(BattleInteriorIsolationState.NotIsolated));
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.Isolated));
            Assert.That(Assess(new Bastion("Other", 1, 1)), Is.EqualTo(BattleInteriorIsolationState.Unknown));
        }

        [Test]
        public void FreshStateDistinguishesDamageFromCompleteLoss()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("partition")), Is.True);
            var before = Assess(bastion);
            Assert.That(bastion.TryApplyPartitionArmorDamage(Edge, 1L, out _), Is.True);
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryApplyPartitionArmorDamage(Edge, 99L, out _), Is.True);
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.NotIsolated));
            Assert.That(before, Is.EqualTo(BattleInteriorIsolationState.Isolated));
        }

        [TestCase(ModulePassageState.Open, BattleInteriorIsolationState.NotIsolated)]
        [TestCase(ModulePassageState.Closed, BattleInteriorIsolationState.Isolated)]
        [TestCase(ModulePassageState.Locked, BattleInteriorIsolationState.Isolated)]
        [TestCase(ModulePassageState.Blocked, BattleInteriorIsolationState.Unknown)]
        [TestCase(ModulePassageState.Destroyed, BattleInteriorIsolationState.NotIsolated)]
        public void ConfiguredPassageUsesActualState(ModulePassageState state, BattleInteriorIsolationState expected)
        {
            var bastion = CreateWithPassage(out var passage);
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0m, 0.7m, Armor("cover")), Is.True);
            passage.SetState(state);
            Assert.That(Assess(bastion), Is.EqualTo(expected));
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, Edge), Is.EqualTo(BattleInteriorIsolationState.Unknown));
        }

        [Test]
        public void ClosingUnconfiguredOrDamagedPassageDoesNotRestoreIsolation()
        {
            var bastion = CreateWithPassage(out var passage);
            passage.SetState(ModulePassageState.Closed);
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0m, 0.7m, Armor("cover")), Is.True);
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.Isolated));
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 1L, out _), Is.True);
            passage.SetState(ModulePassageState.Open);
            passage.SetState(ModulePassageState.Closed);
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 99L, out _), Is.True);
            Assert.That(Assess(bastion), Is.EqualTo(BattleInteriorIsolationState.NotIsolated));
        }

        [Test]
        public void RejectsInvalidArguments()
        {
            Assert.Throws<ArgumentNullException>(() => Assess(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => BattlePartitionIsolationQuery.Assess(
                new Bastion("Hull", 2, 1), Edge, (BattleInteriorIsolationState)99));
        }

        [TestCase(BattleInteriorIsolationState.Isolated)]
        [TestCase(BattleInteriorIsolationState.NotIsolated)]
        public void StoredRuleIsLocalCanonicalAndOneTime(BattleInteriorIsolationState rule)
        {
            var bastion = new Bastion("Hull", 3, 1);
            var reverse = new GridBoundarySegment(Edge.CellB, Edge.CellA);
            var other = new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(2, 0));
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("partition")), Is.True);
            Assert.That(bastion.TryGetPartitionIsolation(Edge, out var missing), Is.False);
            Assert.That(missing, Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryConfigurePartitionIsolation(Edge, rule), Is.True);
            Assert.That(bastion.TryConfigurePartitionIsolation(reverse, rule), Is.False);
            Assert.That(bastion.TryGetPartitionIsolation(reverse, out var stored), Is.True);
            Assert.That(stored, Is.EqualTo(rule));
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, reverse), Is.EqualTo(rule));
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, other), Is.EqualTo(BattleInteriorIsolationState.Unknown));
        }

        [Test]
        public void StoredRuleDoesNotReplaceCurrentPassageState()
        {
            var bastion = CreateWithPassage(out var passage);
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0m, 0.7m, Armor("cover")), Is.True);
            Assert.That(bastion.TryConfigurePartitionIsolation(Edge, BattleInteriorIsolationState.Isolated), Is.True);
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, Edge), Is.EqualTo(BattleInteriorIsolationState.NotIsolated));
            passage.SetState(ModulePassageState.Closed);
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, Edge), Is.EqualTo(BattleInteriorIsolationState.Isolated));
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 1L, out _), Is.True);
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, Edge), Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryGetPartitionIsolation(Edge, out var rule), Is.True);
            Assert.That(rule, Is.EqualTo(BattleInteriorIsolationState.Isolated));
        }

        [TestCase(BattleInteriorIsolationState.Isolated)]
        [TestCase(BattleInteriorIsolationState.NotIsolated)]
        public void AllPartitionStateSurvivesHiddenEdgeAndSessionBinding(BattleInteriorIsolationState rule)
        {
            var bastion = new Bastion("Hull", 3, 2);
            var definition = Armor("partition");
            var reinforcement = Armor("reinforcement");
            var reverse = new GridBoundarySegment(Edge.CellB, Edge.CellA);
            var other = new GridBoundarySegment(new GridPosition(1, 0), new GridPosition(2, 0));
            Assert.That(bastion.TryConfigurePartitionArmor(definition), Is.True);
            Assert.That(bastion.TryInstallPartitionReinforcement(Edge, reinforcement), Is.True);
            Assert.That(bastion.TryConfigurePartitionIsolation(Edge, rule), Is.True);
            Assert.That(bastion.TryApplyPartitionArmorDamage(Edge, 30L, out var damaged), Is.True);
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(reverse, 50L, out var reinforced), Is.True);

            var module = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var placed = bastion.TryInstallModule(module, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            Assert.That(bastion.TryGetPartitionArmor(reverse, out var hiddenArmor), Is.False);
            Assert.That(hiddenArmor, Is.Null);
            Assert.That(bastion.TryGetPartitionReinforcement(reverse, out var hiddenReinforcement), Is.False);
            Assert.That(hiddenReinforcement, Is.Null);
            Assert.That(bastion.TryGetPartitionIsolation(reverse, out var hiddenRule), Is.False);
            Assert.That(hiddenRule, Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryApplyPartitionArmorDamage(reverse, 1L, out _), Is.False);
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(reverse, 1L, out _), Is.False);
            Assert.That(bastion.TryConfigurePartitionIsolation(reverse, rule), Is.False);
            Assert.That(bastion.TryGetPartitionArmor(other, out var adjacent), Is.True);
            Assert.That(adjacent.IsIntact, Is.True);
            Assert.That(bastion.TryGetPartitionReinforcement(other, out _), Is.False);
            Assert.That(bastion.TryGetPartitionIsolation(other, out var adjacentRule), Is.False);
            Assert.That(adjacentRule, Is.EqualTo(BattleInteriorIsolationState.Unknown));

            Assert.That(bastion.TryRemoveModule(placed.Module.Id, out _), Is.True);
            Assert.That(bastion.TryGetPartitionArmor(reverse, out var restoredArmor), Is.True);
            Assert.That(restoredArmor, Is.SameAs(damaged));
            Assert.That(bastion.TryGetPartitionReinforcement(reverse, out var restoredReinforcement), Is.True);
            Assert.That(restoredReinforcement, Is.SameAs(reinforced));
            Assert.That(bastion.TryGetPartitionIsolation(reverse, out var restoredRule), Is.True);
            Assert.That(restoredRule, Is.EqualTo(rule));

            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.Bastion, Is.SameAs(bastion));
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("replacement")), Is.False);
            Assert.That(bastion.TryConfigurePartitionIsolation(other, rule), Is.False);
            Assert.That(bastion.TryInstallPartitionReinforcement(other, reinforcement), Is.False);
            Assert.That(bastion.TryRemovePartitionReinforcement(reverse, out var removed), Is.False);
            Assert.That(removed, Is.Null);
            Assert.That(bastion.PartitionArmorDefinition, Is.SameAs(definition));
            Assert.That(bastion.TryApplyPartitionArmorDamage(reverse, 10L, out var afterArmor), Is.True);
            Assert.That(afterArmor.CurrentIntegrity, Is.EqualTo(60L));
            Assert.That(bastion.TryApplyPartitionReinforcementDamage(reverse, 10L, out var afterReinforcement), Is.True);
            Assert.That(afterReinforcement.CurrentIntegrity, Is.EqualTo(40L));
            Assert.That(bastion.TryGetPartitionIsolation(reverse, out var finalRule), Is.True);
            Assert.That(finalRule, Is.EqualTo(rule));
        }

        [Test]
        public void SessionRejectsFirstPartitionConfigurationButPreservesArgumentValidation()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.Bastion, Is.SameAs(bastion));
            Assert.Throws<ArgumentNullException>(() => bastion.TryConfigurePartitionArmor(null));
            Assert.Throws<ArgumentNullException>(() => bastion.TryInstallPartitionReinforcement(Edge, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryConfigurePartitionIsolation(Edge, BattleInteriorIsolationState.Unknown));
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryApplyPartitionArmorDamage(Edge, -1L, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryApplyPartitionReinforcementDamage(Edge, -1L, out _));
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("partition")), Is.False);
            Assert.That(bastion.TryInstallPartitionReinforcement(Edge, Armor("reinforcement")), Is.False);
            Assert.That(bastion.TryConfigurePartitionIsolation(Edge, BattleInteriorIsolationState.Isolated), Is.False);
            Assert.That(bastion.PartitionArmorDefinition, Is.Null);
            Assert.That(bastion.TryGetPartitionArmor(Edge, out var armor), Is.False);
            Assert.That(armor, Is.Null);
            Assert.That(bastion.TryGetPartitionReinforcement(Edge, out var reinforcement), Is.False);
            Assert.That(reinforcement, Is.Null);
            Assert.That(bastion.TryGetPartitionIsolation(Edge, out var rule), Is.False);
            Assert.That(rule, Is.EqualTo(BattleInteriorIsolationState.Unknown));
        }

        [Test]
        public void HiddenEdgeDoesNotExposeStoredRule()
        {
            var bastion = new Bastion("Hull", 2, 2);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("partition")), Is.True);
            Assert.That(bastion.TryConfigurePartitionIsolation(Edge, BattleInteriorIsolationState.Isolated), Is.True);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            Assert.That(bastion.TryGetPartitionIsolation(Edge, out var hidden), Is.False);
            Assert.That(hidden, Is.EqualTo(BattleInteriorIsolationState.Unknown));
            Assert.That(bastion.TryConfigurePartitionIsolation(Edge, BattleInteriorIsolationState.NotIsolated), Is.False);
            Assert.That(bastion.TryRemoveModule(placed.Module.Id, out _), Is.True);
            Assert.That(BattlePartitionIsolationQuery.Assess(bastion, Edge), Is.EqualTo(BattleInteriorIsolationState.Isolated));
        }

        [Test]
        public void UnknownCannotBeConfiguredAsAnExplicitRule()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryConfigurePartitionIsolation(Edge, BattleInteriorIsolationState.Unknown));
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryConfigurePartitionIsolation(Edge, (BattleInteriorIsolationState)99));
            Assert.That(bastion.TryGetPartitionIsolation(Edge, out _), Is.False);
        }

        private static Bastion CreateWithPassage(out ModulePassage passage)
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var left = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var right = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(left.IsSuccess && right.IsSuccess, Is.True);
            var installed = bastion.TryInstallPassage(left.Module.Id, right.Module.Id, Edge,
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(installed.IsSuccess, Is.True);
            Assert.That(bastion.TryConfigurePartitionArmor(Armor("partition")), Is.True);
            passage = installed.Passage;
            return bastion;
        }
    }
}
