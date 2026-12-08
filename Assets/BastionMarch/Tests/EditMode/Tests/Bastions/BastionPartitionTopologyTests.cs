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
    public sealed class BastionPartitionTopologyTests
    {
        [TestCase(1, 1, 0)]
        [TestCase(1, 3, 2)]
        [TestCase(3, 1, 2)]
        [TestCase(3, 2, 7)]
        public void EmptyRectangularCompartmentsHaveUniqueInternalPartitions(int width, int decks, int expected)
        {
            var bastion = new Bastion("Hull", width, decks);
            var partitions = BastionPartitionTopology.Capture(bastion);
            Assert.That(partitions.Count, Is.EqualTo(expected));
            Assert.That(partitions.Distinct().Count(), Is.EqualTo(expected));
            Assert.That(partitions.All(edge => BastionPartitionTopology.IsPartition(bastion, edge)), Is.True);
        }

        [Test]
        public void MultiCellModuleRemovesOnlyItsOwnInternalPartitions()
        {
            var bastion = new Bastion("Hull", 3, 2);
            var before = BastionPartitionTopology.Capture(bastion);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            var after = BastionPartitionTopology.Capture(bastion);
            CollectionAssert.AreEqual(new[] { Edge(1, 0, 2, 0), Edge(2, 0, 2, 1), Edge(1, 1, 2, 1) }, after);
            Assert.That(BastionPartitionTopology.IsPartition(bastion, Edge(0, 0, 1, 0)), Is.False);
            Assert.That(BastionPartitionTopology.IsPartition(bastion, Edge(0, 0, 0, 1)), Is.False);
            Assert.That(before.Count, Is.EqualTo(7));
            Assert.That(bastion.TryRemoveModule(placed.Module.Id, out _), Is.True);
            CollectionAssert.AreEqual(before, BastionPartitionTopology.Capture(bastion));
            Assert.That(after.Count, Is.EqualTo(3));
        }

        [Test]
        public void DifferentModulesShareOnePartitionEvenWhenDefinitionMatches()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            Assert.That(bastion.TryInstallModule(definition, new GridPosition(0, 0)).IsSuccess, Is.True);
            Assert.That(bastion.TryInstallModule(definition, new GridPosition(1, 0)).IsSuccess, Is.True);
            var boundary = Edge(0, 0, 1, 0);
            CollectionAssert.AreEqual(new[] { boundary }, BastionPartitionTopology.Capture(bastion));
            Assert.That(BastionPartitionTopology.IsPartition(bastion, Edge(1, 0, 0, 0)), Is.True);
        }

        [Test]
        public void MaskVoidAndExteriorAreNotInternalPartitions()
        {
            var mask = new BastionHullMask(2, 2, new[] {
                new GridPosition(0, 1), new GridPosition(1, 0), new GridPosition(0, 0) });
            var bastion = new Bastion("Hull", 2, 2, mask);
            CollectionAssert.AreEqual(new[] { Edge(0, 0, 1, 0), Edge(0, 0, 0, 1) },
                BastionPartitionTopology.Capture(bastion));
            Assert.That(BastionPartitionTopology.IsPartition(bastion, Edge(1, 0, 1, 1)), Is.False);
            Assert.That(BastionPartitionTopology.IsPartition(bastion, Edge(0, 0, -1, 0)), Is.False);
            Assert.That(BastionPartitionTopology.IsPartition(bastion, default), Is.False);
        }

        [Test]
        public void EnclosedVoidDoesNotCreateInternalPartitionsIntoEmptySpace()
        {
            var cells = new BastionHullMask(3, 3).EnumerateCells()
                .Where(cell => cell != new GridPosition(1, 1));
            var bastion = new Bastion("Hull", 3, 3, new BastionHullMask(3, 3, cells));
            var partitions = BastionPartitionTopology.Capture(bastion);
            Assert.That(partitions.Count, Is.EqualTo(8));
            Assert.That(partitions.All(edge => bastion.IsHullCell(edge.CellA) && bastion.IsHullCell(edge.CellB)), Is.True);
        }

        [Test]
        public void CaptureIsReadOnlyAndNullBastionIsRejected()
        {
            var partitions = BastionPartitionTopology.Capture(new Bastion("Hull", 2, 1));
            Assert.Throws<NotSupportedException>(() => ((IList<GridBoundarySegment>)partitions).Clear());
            Assert.Throws<ArgumentNullException>(() => BastionPartitionTopology.Capture(null));
            Assert.Throws<ArgumentNullException>(() => BastionPartitionTopology.IsPartition(null, default));
        }

        private static GridBoundarySegment Edge(int x1, int deck1, int x2, int deck2) =>
            new GridBoundarySegment(new GridPosition(x1, deck1), new GridPosition(x2, deck2));
    }
}
