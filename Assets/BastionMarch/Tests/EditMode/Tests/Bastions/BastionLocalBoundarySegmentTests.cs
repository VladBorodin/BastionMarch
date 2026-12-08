using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionLocalBoundarySegmentTests
    {
        [TestCase(GridDirection.Left, 2, 3, 2, 4)]
        [TestCase(GridDirection.Right, 3, 3, 3, 4)]
        [TestCase(GridDirection.Down, 2, 3, 3, 3)]
        [TestCase(GridDirection.Up, 2, 4, 3, 4)]
        public void FaceProjectsInIncreasingLocalCoordinates(GridDirection direction,
            int startX, int startDeck, int endX, int endDeck)
        {
            var face = new BastionHullFace(new GridPosition(2, 3), direction);
            AssertSegment(BastionLocalBoundarySegment.FromFace(face), startX, startDeck, endX, endDeck);
        }

        [TestCase(GridDirection.Left)]
        [TestCase(GridDirection.Right)]
        [TestCase(GridDirection.Down)]
        [TestCase(GridDirection.Up)]
        public void FractionalOpeningUsesSameAxisAsFace(GridDirection direction)
        {
            var face = new BastionHullFace(new GridPosition(2, 3), direction);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), face,
                BastionExteriorOpeningType.Hatch, 0.25m, 0.75m);
            var full = BastionLocalBoundarySegment.FromFace(face);
            var dx = full.EndX - full.StartX;
            var dd = full.EndDeck - full.StartDeck;
            AssertSegment(BastionLocalBoundarySegment.FromOpening(opening),
                full.StartX + dx * 0.25m, full.StartDeck + dd * 0.25m,
                full.StartX + dx * 0.75m, full.StartDeck + dd * 0.75m);
        }

        [Test]
        public void PartitionMatchesSharedFacesRegardlessOfInputOrder()
        {
            var a = new GridPosition(2, 3);
            var right = new GridPosition(3, 3);
            var up = new GridPosition(2, 4);
            AssertSegment(BastionLocalBoundarySegment.FromPartition(new GridBoundarySegment(a, right)), 3, 3, 3, 4);
            AssertSegment(BastionLocalBoundarySegment.FromPartition(new GridBoundarySegment(right, a)), 3, 3, 3, 4);
            AssertSegment(BastionLocalBoundarySegment.FromPartition(new GridBoundarySegment(a, up)), 2, 4, 3, 4);
            AssertSegment(BastionLocalBoundarySegment.FromPartition(new GridBoundarySegment(up, a)), 2, 4, 3, 4);
        }

        [Test]
        public void BottomHatchCanBeInstalledAndProjectsOnHullUnderside()
        {
            var bastion = new Bastion("Hull", 3, 1);
            var face = new BastionHullFace(new GridPosition(1, 0), GridDirection.Down);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), face,
                BastionExteriorOpeningType.Hatch, 0.2m, 0.8m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            AssertSegment(BastionLocalBoundarySegment.FromOpening(opening), 1.2m, 0m, 1.8m, 0m);
            Assert.That(bastion.PassageCount, Is.Zero);
        }

        [Test]
        public void LargestValidCellDoesNotOverflow()
        {
            var face = new BastionHullFace(new GridPosition(int.MaxValue - 1, int.MaxValue - 1), GridDirection.Up);
            AssertSegment(BastionLocalBoundarySegment.FromFace(face), int.MaxValue - 1,
                int.MaxValue, int.MaxValue, int.MaxValue);
        }

        [Test]
        public void MalformedPartitionAndNullOpeningAreRejected()
        {
            Assert.Throws<ArgumentException>(() => BastionLocalBoundarySegment.FromPartition(default));
            Assert.Throws<ArgumentNullException>(() => BastionLocalBoundarySegment.FromOpening(null));
            Assert.That(default(BastionLocalBoundarySegment).IsValid, Is.False);
        }

        [Test]
        public void UnrepresentableOpeningIsNotSilentlyCollapsed()
        {
            var face = new BastionHullFace(new GridPosition(int.MaxValue - 1, 0), GridDirection.Down);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), face,
                BastionExteriorOpeningType.Hatch, 0m, 0.0000000000000000000000000001m);
            Assert.Throws<ArgumentException>(() => BastionLocalBoundarySegment.FromOpening(opening));
        }

        private static void AssertSegment(BastionLocalBoundarySegment segment,
            decimal startX, decimal startDeck, decimal endX, decimal endDeck)
        {
            Assert.That(segment.IsValid, Is.True);
            Assert.That(segment.StartX, Is.EqualTo(startX));
            Assert.That(segment.StartDeck, Is.EqualTo(startDeck));
            Assert.That(segment.EndX, Is.EqualTo(endX));
            Assert.That(segment.EndDeck, Is.EqualTo(endDeck));
        }
    }
}
