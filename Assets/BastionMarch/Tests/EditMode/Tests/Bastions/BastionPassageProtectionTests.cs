using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionPassageProtectionTests
    {
        private static ArmorLayerDefinition Cover() => new ArmorLayerDefinition("door", 100L, 30L, 20L, 1);

        private static Bastion Create(out ModulePassage passage)
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var left = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var right = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(left.IsSuccess && right.IsSuccess, Is.True);
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var installed = bastion.TryInstallPassage(left.Module.Id, right.Module.Id, edge,
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(installed.IsSuccess, Is.True);
            passage = installed.Passage;
            return bastion;
        }

        [Test]
        public void ConfigurationAndSnapshotsFollowExistingPassageIdentity()
        {
            var bastion = Create(out var passage);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, passage.Boundary, out var legacy), Is.True);
            Assert.That(legacy.Cover, Is.Null);
            Assert.Throws<ArgumentOutOfRangeException>(() => bastion.TryConfigurePassageProtection(passage.Id, 0.6m, 0.4m, Cover()));
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0.2m, 0.7m, Cover()), Is.False);
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0m, 0.7m, Cover()), Is.True);
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0.1m, 0.8m, Cover()), Is.False);
            passage.SetState(ModulePassageState.Closed);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, passage.Boundary, out var before), Is.True);
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 25L, out var damaged), Is.True);
            passage.SetState(ModulePassageState.Open);
            passage.SetState(ModulePassageState.Locked);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, passage.Boundary, out var after), Is.True);
            Assert.That(after.PassageId, Is.EqualTo(passage.Id));
            Assert.That(after.StartOffset, Is.EqualTo(0m));
            Assert.That(after.EndOffset, Is.EqualTo(0.7m));
            Assert.That(after.State, Is.EqualTo(ModulePassageState.Locked));
            Assert.That(after.Cover, Is.SameAs(damaged));
            Assert.That(after.Cover.CurrentIntegrity, Is.EqualTo(75L));
            Assert.That(before.Cover.IsIntact, Is.True);
            Assert.That(before.State, Is.EqualTo(ModulePassageState.Closed));
            Assert.That(legacy.Cover, Is.Null);
        }

        [Test]
        public void DamageAndExplicitDestructionCannotBeUndoneByStateChanges()
        {
            var bastion = Create(out var passage);
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0m, 0.7m, Cover()), Is.True);
            passage.SetState(ModulePassageState.Locked);
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 100L, out var destroyed), Is.True);
            Assert.That(destroyed.IsDestroyed, Is.True);
            Assert.That(passage.State, Is.EqualTo(ModulePassageState.Destroyed));
            Assert.Throws<InvalidOperationException>(() => passage.SetState(ModulePassageState.Open));
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 1L, out _), Is.False);
            var other = Create(out var explicitDestruction);
            Assert.That(other.TryConfigurePassageProtection(explicitDestruction.Id, 0m, 1m, Cover()), Is.True);
            explicitDestruction.SetState(ModulePassageState.Destroyed);
            Assert.That(explicitDestruction.Cover.IsDestroyed, Is.True);
        }

        [Test]
        public void OpenBlockedAndUnconfiguredPassagesDoNotTakeCoverDamage()
        {
            var bastion = Create(out var passage);
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 10L, out _), Is.False);
            Assert.That(bastion.TryConfigurePassageProtection(passage.Id, 0m, 0.7m, Cover()), Is.True);
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 10L, out _), Is.False);
            passage.SetState(ModulePassageState.Blocked);
            Assert.That(bastion.TryApplyPassageCoverDamage(passage.Id, 10L, out _), Is.False);
            Assert.That(passage.Cover.IsIntact, Is.True);
        }
    }
}
