using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionPartitionOpeningTests
    {
        [Test]
        public void EmptyAndUnconnectedPartitionsHaveNoOpening()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var boundary = Edge(0, 0, 1, 0);
            Assert.That(BastionPartitionTopology.IsPartition(bastion, boundary), Is.True);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, boundary, out var opening), Is.False);
            Assert.That(opening, Is.Null);
            Place(bastion, 0, 0);
            Place(bastion, 1, 0);
            Assert.That(BastionPartitionOpeningTopology.Capture(bastion), Is.Empty);
        }

        [Test]
        public void DoorReusesPassageIdentityAndDoesNotRemovePartition()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var left = Place(bastion, 0, 0);
            var right = Place(bastion, 1, 0);
            var boundary = Edge(0, 0, 1, 0);
            var passage = Install(bastion, right, left, boundary, ModulePassageType.Door);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, Edge(1, 0, 0, 0), out var opening), Is.True);
            Assert.That(opening.PassageId, Is.EqualTo(passage.Id));
            Assert.That(opening.SourceModuleId, Is.EqualTo(right));
            Assert.That(opening.TargetModuleId, Is.EqualTo(left));
            Assert.That(opening.Type, Is.EqualTo(ModulePassageType.Door));
            Assert.That(opening.State, Is.EqualTo(ModulePassageState.Open));
            Assert.That(opening.Boundary, Is.EqualTo(boundary));
            Assert.That(BastionPartitionTopology.IsPartition(bastion, boundary), Is.True);
        }

        [TestCase(ModulePassageState.Open)]
        [TestCase(ModulePassageState.Closed)]
        [TestCase(ModulePassageState.Locked)]
        [TestCase(ModulePassageState.Blocked)]
        [TestCase(ModulePassageState.Destroyed)]
        public void CapturePreservesExactPassageState(ModulePassageState state)
        {
            var bastion = new Bastion("Hull", 1, 2);
            var passage = Install(bastion, Place(bastion, 0, 0), Place(bastion, 0, 1),
                Edge(0, 0, 0, 1), ModulePassageType.Hatch);
            var before = BastionPartitionOpeningTopology.Capture(bastion).Single();
            passage.SetState(state);
            var after = BastionPartitionOpeningTopology.Capture(bastion).Single();
            Assert.That(before.State, Is.EqualTo(ModulePassageState.Open));
            Assert.That(after.State, Is.EqualTo(state));
            Assert.That(after.Type, Is.EqualTo(ModulePassageType.Hatch));
            Assert.That(after.PassageId, Is.EqualTo(before.PassageId));
        }

        [Test]
        public void CaptureUsesBoundaryOrderRatherThanInstallationOrder()
        {
            var bastion = new Bastion("Hull", 2, 2);
            var origin = Place(bastion, 0, 0);
            var right = Place(bastion, 1, 0);
            var upper = Place(bastion, 0, 1);
            var upPassage = Install(bastion, origin, upper, Edge(0, 0, 0, 1), ModulePassageType.Ladder);
            var rightPassage = Install(bastion, origin, right, Edge(0, 0, 1, 0), ModulePassageType.Door);
            var captured = BastionPartitionOpeningTopology.Capture(bastion);
            CollectionAssert.AreEqual(new[] { rightPassage.Id, upPassage.Id }, captured.Select(item => item.PassageId));
            Assert.That(captured[1].Type, Is.EqualTo(ModulePassageType.Ladder));
            Assert.Throws<NotSupportedException>(() => ((IList<BastionPartitionOpening>)captured).Clear());
        }

        [Test]
        public void RemovingPassageDoesNotMutateSnapshot()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var boundary = Edge(0, 0, 1, 0);
            var passage = Install(bastion, Place(bastion, 0, 0), Place(bastion, 1, 0), boundary, ModulePassageType.Door);
            var before = BastionPartitionOpeningTopology.Capture(bastion);
            Assert.That(bastion.TryRemovePassage(passage.Id, out _), Is.True);
            Assert.That(BastionPartitionOpeningTopology.Capture(bastion), Is.Empty);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, boundary, out _), Is.False);
            Assert.That(before.Single().PassageId, Is.EqualTo(passage.Id));
            Assert.That(BastionPartitionTopology.IsPartition(bastion, boundary), Is.True);
        }

        [Test]
        public void RemovingModuleRemovesAssociatedOpening()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var left = Place(bastion, 0, 0);
            var right = Place(bastion, 1, 0);
            var boundary = Edge(0, 0, 1, 0);
            Install(bastion, left, right, boundary, ModulePassageType.Door);
            Assert.That(bastion.TryRemoveModule(left, out _), Is.True);
            Assert.That(BastionPartitionOpeningTopology.Capture(bastion), Is.Empty);
            Assert.That(BastionPartitionTopology.IsPartition(bastion, boundary), Is.True);
        }

        [Test]
        public void InvalidBoundaryAndNullBastionAreHandled()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, default, out _), Is.False);
            Assert.That(BastionPartitionOpeningTopology.TryGet(bastion, Edge(0, 0, 1, 0), out _), Is.False);
            Assert.Throws<ArgumentNullException>(() => BastionPartitionOpeningTopology.TryGet(null, default, out _));
            Assert.Throws<ArgumentNullException>(() => BastionPartitionOpeningTopology.Capture(null));
        }

        private static Guid Place(Bastion bastion, int x, int deck)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var result = bastion.TryInstallModule(definition, new GridPosition(x, deck));
            Assert.That(result.IsSuccess, Is.True);
            return result.Module.Id;
        }

        private static ModulePassage Install(Bastion bastion, Guid source, Guid target,
            GridBoundarySegment boundary, ModulePassageType type)
        {
            var result = bastion.TryInstallPassage(source, target, boundary, type, ModulePassageTraversalMode.Bidirectional);
            Assert.That(result.IsSuccess, Is.True);
            return result.Passage;
        }

        private static GridBoundarySegment Edge(int x1, int deck1, int x2, int deck2) =>
            new GridBoundarySegment(new GridPosition(x1, deck1), new GridPosition(x2, deck2));
    }
}
