using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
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
