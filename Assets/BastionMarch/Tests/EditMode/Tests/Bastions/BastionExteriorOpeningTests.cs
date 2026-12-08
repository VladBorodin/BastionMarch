using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionExteriorOpeningTests
    {
        private static BastionHullFace Roof => Face(0, 0, GridDirection.Up);

        [TestCase(BastionExteriorOpeningType.WeaponPort)]
        [TestCase(BastionExteriorOpeningType.Hatch)]
        [TestCase(BastionExteriorOpeningType.GarageGate)]
        public void OpeningPreservesIdentityTypeAndFractionalExtent(BastionExteriorOpeningType type)
        {
            var id = Guid.NewGuid();
            var opening = new BastionExteriorOpening(id, Roof, type, 0.2m, 0.4m);
            Assert.That(opening.Id, Is.EqualTo(id));
            Assert.That(opening.Face, Is.EqualTo(Roof));
            Assert.That(opening.Type, Is.EqualTo(type));
            Assert.That(opening.StartOffset, Is.EqualTo(0.2m));
            Assert.That(opening.EndOffset, Is.EqualTo(0.4m));
        }

        [Test]
        public void InvalidIdentityTypeAndIntervalsAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new BastionExteriorOpening(Guid.Empty, Roof,
                BastionExteriorOpeningType.Hatch, 0m, 1m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionExteriorOpening(Guid.NewGuid(), Roof,
                (BastionExteriorOpeningType)999, 0m, 1m));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(Roof, -0.1m, 0.5m));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(Roof, 1m, 1m));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(Roof, 0.5m, 0.5m));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(Roof, 0.7m, 0.3m));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(Roof, 0m, 1.1m));
        }

        [Test]
        public void ExteriorOpeningDoesNotChangeStructuralTopology()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var mask = bastion.HullMask;
            var partitions = BastionPartitionTopology.Capture(bastion);
            var opening = Create(Roof, 0m, 1m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.HullMask, Is.SameAs(mask));
            Assert.That(mask.IsExteriorFace(Roof), Is.True);
            Assert.That(bastion.ModuleCount, Is.Zero);
            Assert.That(bastion.PassageCount, Is.Zero);
            CollectionAssert.AreEqual(partitions, BastionPartitionTopology.Capture(bastion));
            Assert.That(bastion.TryGetExteriorOpening(opening.Id, out var found), Is.True);
            Assert.That(found, Is.SameAs(opening));
        }

        [Test]
        public void InternalAndMissingHullFacesAreRejected()
        {
            var bastion = new Bastion("Hull", 2, 1);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Face(0, 0, GridDirection.Right), 0m, 1m)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Face(0, 1, GridDirection.Up), 0m, 1m)), Is.False);
            Assert.That(bastion.ExteriorOpeningCount, Is.Zero);
            Assert.Throws<ArgumentNullException>(() => bastion.TryInstallExteriorOpening(null));
        }

        [Test]
        public void MaskBoundaryRatherThanBoundingRectangleControlsInstallation()
        {
            var mask = new BastionHullMask(2, 2, new[] {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1) });
            var bastion = new Bastion("Hull", 2, 2, mask);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Face(1, 0, GridDirection.Up), 0m, 1m)), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Face(1, 1, GridDirection.Up), 0m, 1m)), Is.False);
        }

        [Test]
        public void DisjointAndTouchingIntervalsOnSameFaceAreAllowedButOverlapIsRejected()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var first = Create(Roof, 0m, 0.3m);
            var second = Create(Roof, 0.3m, 0.5m);
            var third = Create(Roof, 0.7m, 1m);
            Assert.That(bastion.TryInstallExteriorOpening(third), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(first), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(second), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Roof, 0.25m, 0.4m)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Roof, 0m, 0.3m)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Roof, 0.31m, 0.4m)), Is.False);
            CollectionAssert.AreEqual(new[] { first, second, third }, bastion.GetExteriorOpenings(Roof));
        }

        [Test]
        public void IdenticalOffsetsOnDifferentFacesDoNotConflict()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var first = Create(Roof, 0m, 1m);
            var second = Create(Face(0, 0, GridDirection.Left), 0m, 1m);
            Assert.That(first.Overlaps(second), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(first), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(second), Is.True);
            Assert.That(bastion.ExteriorOpeningCount, Is.EqualTo(2));
            CollectionAssert.AreEqual(new[] { first }, bastion.GetExteriorOpenings(Roof));
            Assert.That(bastion.GetExteriorOpenings(Face(0, 0, GridDirection.Right)), Is.Empty);
        }

        [Test]
        public void DuplicateIdIsRejectedAndRemovalReleasesIntervalWithoutChangingSnapshots()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var first = Create(Roof, 0m, 1m);
            Assert.That(bastion.TryInstallExteriorOpening(first), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(new BastionExteriorOpening(first.Id,
                Face(0, 0, GridDirection.Left), BastionExteriorOpeningType.Hatch, 0m, 1m)), Is.False);
            var snapshot = bastion.ExteriorOpenings;
            var faceSnapshot = bastion.GetExteriorOpenings(Roof);
            Assert.That(bastion.TryRemoveExteriorOpening(first.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(first));
            Assert.That(bastion.TryRemoveExteriorOpening(first.Id, out _), Is.False);
            Assert.That(bastion.TryGetExteriorOpening(first.Id, out _), Is.False);
            Assert.That(bastion.ExteriorOpeningCount, Is.Zero);
            Assert.That(bastion.TryInstallExteriorOpening(Create(Roof, 0m, 1m)), Is.True);
            CollectionAssert.AreEqual(new[] { first }, snapshot);
            CollectionAssert.AreEqual(new[] { first }, faceSnapshot);
            Assert.Throws<NotSupportedException>(() => ((IList<BastionExteriorOpening>)snapshot).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<BastionExteriorOpening>)faceSnapshot).Clear());
        }

        [Test]
        public void ExteriorAttachmentAndOpeningRemainIndependentUntilCompatibilityPolicy()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof });
            var opening = Create(Roof, 0m, 1m);
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(bastion.TryGetExteriorOpening(opening.Id, out _), Is.True);
        }

        private static BastionExteriorOpening Create(BastionHullFace face, decimal start, decimal end) =>
            new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, start, end);

        private static BastionHullFace Face(int x, int deck, GridDirection direction) =>
            new BastionHullFace(new GridPosition(x, deck), direction);
    }
}
