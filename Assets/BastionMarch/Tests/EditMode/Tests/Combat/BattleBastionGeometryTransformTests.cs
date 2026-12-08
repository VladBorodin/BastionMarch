using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleBastionGeometryTransformTests
    {
        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing,
            decimal x = 100m, decimal y = 10m) => BattleParticipant.FromBastion(bastion,
                Guid.NewGuid(), new BattlePosition(x, y), new BattleGeometry(30m, 8m, facing));

        [TestCase(BattleFacing.Right, 85, 115)]
        [TestCase(BattleFacing.Left, 115, 85)]
        public void GridCornersMapToEnvelope(BattleFacing facing, int rear, int front)
        {
            var transform = new BattleBastionGeometryTransform(Participant(new Bastion("Hull", 3, 2), facing));
            Assert.That(transform.ToBattlePoint(0m, 0m), Is.EqualTo(new BattlePosition(rear, 10m)));
            Assert.That(transform.ToBattlePoint(3m, 2m), Is.EqualTo(new BattlePosition(front, 18m)));
            Assert.That(transform.ToBattlePoint(1.5m, 1m), Is.EqualTo(new BattlePosition(100m, 14m)));
        }

        [TestCase(BattleFacing.Right, 97, 103)]
        [TestCase(BattleFacing.Left, 103, 97)]
        public void FractionalOpeningPreservesLocalEndpointOrder(BattleFacing facing, int start, int end)
        {
            var transform = new BattleBastionGeometryTransform(Participant(new Bastion("Hull", 3, 2), facing));
            var opening = new BastionExteriorOpening(Guid.NewGuid(),
                new BastionHullFace(new GridPosition(1, 0), GridDirection.Down),
                BastionExteriorOpeningType.Hatch, 0.2m, 0.8m);
            var segment = transform.ToBattleSegment(BastionLocalBoundarySegment.FromOpening(opening));
            Assert.That(segment.Start, Is.EqualTo(new BattlePosition(start, 10m)));
            Assert.That(segment.End, Is.EqualTo(new BattlePosition(end, 10m)));
            Assert.That(segment.IsValid, Is.True);
        }

        [Test]
        public void InteriorPartitionTransformsWithoutChangingTopology()
        {
            var bastion = new Bastion("Hull", 3, 2);
            var key = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var segment = new BattleBastionGeometryTransform(Participant(bastion, BattleFacing.Left))
                .ToBattleSegment(BastionLocalBoundarySegment.FromPartition(key));
            Assert.That(segment.Start, Is.EqualTo(new BattlePosition(105m, 10m)));
            Assert.That(segment.End, Is.EqualTo(new BattlePosition(105m, 14m)));
            Assert.That(BastionPartitionTopology.IsPartition(bastion, key), Is.True);
        }

        [TestCase(BattleFacing.Right, 80, 125)]
        [TestCase(BattleFacing.Left, 75, 120)]
        public void ExternalBoundsAreNotClampedAndRemainOrdered(BattleFacing facing, int minX, int maxX)
        {
            var transform = new BattleBastionGeometryTransform(Participant(new Bastion("Hull", 3, 2), facing));
            var bounds = transform.ToBattleBounds(new BastionAttachmentLocalBounds(-0.5m, -1m, 4m, 3m));
            Assert.That(bounds.Min, Is.EqualTo(new BattlePosition(minX, 6m)));
            Assert.That(bounds.Max, Is.EqualTo(new BattlePosition(maxX, 22m)));
        }

        [Test]
        public void NewPoseTranslatesGeometryAndOldTransformRetainsPose()
        {
            var bastion = new Bastion("Hull", 3, 2);
            var before = new BattleBastionGeometryTransform(Participant(bastion, BattleFacing.Right));
            var after = new BattleBastionGeometryTransform(Participant(bastion, BattleFacing.Right, 120m, 13m));
            Assert.That(before.ToBattlePoint(1m, 1m), Is.EqualTo(new BattlePosition(95m, 14m)));
            Assert.That(after.ToBattlePoint(1m, 1m), Is.EqualTo(new BattlePosition(115m, 17m)));
        }

        [Test]
        public void MissingGeometryOrBastionIsRejected()
        {
            Assert.Throws<ArgumentNullException>(() => new BattleBastionGeometryTransform(null));
            var side = Guid.NewGuid();
            var bastion = new Bastion("Hull", 1, 1);
            Assert.Throws<ArgumentException>(() => new BattleBastionGeometryTransform(
                BattleParticipant.FromBastion(bastion, side, default)));
            Assert.Throws<ArgumentException>(() => new BattleBastionGeometryTransform(
                new BattleParticipant(Guid.NewGuid(), side, "Other", default,
                    new BattleGeometry(1m, 1m, BattleFacing.Right))));
        }

        [Test]
        public void InvalidLocalGeometryAndCollapsedWorldGeometryAreRejected()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var transform = new BattleBastionGeometryTransform(BattleParticipant.FromBastion(bastion,
                Guid.NewGuid(), new BattlePosition(10000000000000000000000000000m, 0m),
                new BattleGeometry(0.1m, 1m, BattleFacing.Right)));
            Assert.Throws<ArgumentException>(() => transform.ToBattleSegment(default));
            Assert.Throws<ArgumentException>(() => transform.ToBattleBounds(default));
            var bottom = BastionLocalBoundarySegment.FromFace(new BastionHullFace(new GridPosition(0, 0), GridDirection.Down));
            Assert.Throws<ArgumentException>(() => transform.ToBattleSegment(bottom));
            Assert.Throws<ArgumentException>(() => transform.ToBattleBounds(new BastionAttachmentLocalBounds(0m, 0m, 1m, 1m)));
        }

        [Test]
        public void NonIntegralScalePreservesFarEnvelopeCorner()
        {
            var bastion = new Bastion("Hull", 3, 7);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(), default,
                new BattleGeometry(1m, 2m, BattleFacing.Right));
            var transform = new BattleBastionGeometryTransform(participant);
            Assert.That(transform.ToBattlePoint(3m, 7m), Is.EqualTo(new BattlePosition(0.5m, 2m)));
        }
    }
}
