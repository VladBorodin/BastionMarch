using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionExteriorAttachmentGeometryTests
    {
        private static BastionHullFace Roof => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);

        [Test]
        public void LegacyMountOnlyAttachmentDoesNotInferPhysicalGeometry()
        {
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof });
            Assert.That(attachment.ContactBounds, Is.Empty);
            Assert.That(attachment.FireObstructionBounds, Is.Empty);
        }

        [Test]
        public void AntennaCanBeHittableWithoutBlockingOwnFire()
        {
            var antenna = new BastionAttachmentLocalBounds(0.25m, 1m, 0.75m, 1.4m);
            var attachment = Create(new[] { antenna }, Array.Empty<BastionAttachmentLocalBounds>());
            Assert.That(attachment.ContactBounds.Single().Contains(0.5m, 1.2m), Is.True);
            Assert.That(attachment.ContactBounds.Single().Contains(0.9m, 1.2m), Is.False);
            Assert.That(attachment.FireObstructionBounds, Is.Empty);
        }

        [Test]
        public void TowerCanHaveDistinctContactAndFireObstructionRegions()
        {
            var turret = new BastionAttachmentLocalBounds(0m, 1m, 1m, 2m);
            var barrel = new BastionAttachmentLocalBounds(1m, 1.5m, 2m, 1.7m);
            var attachment = Create(new[] { turret, barrel }, new[] { turret });
            Assert.That(attachment.ContactBounds.Any(b => b.Contains(1.5m, 1.6m)), Is.True);
            Assert.That(attachment.FireObstructionBounds.Any(b => b.Contains(1.5m, 1.6m)), Is.False);
            Assert.That(attachment.FireObstructionBounds.Single().Contains(0.5m, 1.5m), Is.True);
        }

        [Test]
        public void GeometryCollectionsAreCopiedAndReadOnly()
        {
            var region = new BastionAttachmentLocalBounds(0m, 1m, 1m, 2m);
            var contacts = new List<BastionAttachmentLocalBounds> { region };
            var blockers = new List<BastionAttachmentLocalBounds> { region };
            var attachment = Create(contacts, blockers);
            contacts.Clear();
            blockers.Clear();
            Assert.That(attachment.ContactBounds.Count, Is.EqualTo(1));
            Assert.That(attachment.FireObstructionBounds.Count, Is.EqualTo(1));
            Assert.Throws<NotSupportedException>(() => ((IList<BastionAttachmentLocalBounds>)attachment.ContactBounds).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<BastionAttachmentLocalBounds>)attachment.FireObstructionBounds).Clear());
        }

        [Test]
        public void BoundsPermitFractionalAndNegativeCoordinatesWithInclusiveEdges()
        {
            var region = new BastionAttachmentLocalBounds(-1.5m, -0.5m, -0.25m, 0.75m);
            Assert.That(region.IsValid, Is.True);
            Assert.That(region.Contains(-1.5m, -0.5m), Is.True);
            Assert.That(region.Contains(-0.25m, 0.75m), Is.True);
            Assert.That(region.Contains(-0.24m, 0.75m), Is.False);
            Assert.That(default(BastionAttachmentLocalBounds).Contains(0m, 0m), Is.False);
        }

        [Test]
        public void InvalidRectanglesAndDefaultValuesAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionAttachmentLocalBounds(1m, 0m, 1m, 1m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionAttachmentLocalBounds(0m, 1m, 1m, 0m));
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var invalid = new[] { default(BastionAttachmentLocalBounds) };
            Assert.Throws<ArgumentException>(() => Create(invalid, empty));
            Assert.Throws<ArgumentException>(() => Create(empty, invalid));
            Assert.Throws<ArgumentNullException>(() => Create(null, empty));
            Assert.Throws<ArgumentNullException>(() => Create(empty, null));
        }

        [Test]
        public void InstalledGeometryDoesNotExtendStructuralHullOrChangePartitions()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var mask = bastion.HullMask;
            var partitions = BastionPartitionTopology.Capture(bastion);
            var region = new BastionAttachmentLocalBounds(-0.25m, 1m, 1.5m, 3m);
            var attachment = Create(new[] { region }, new[] { region });
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.HullMask, Is.SameAs(mask));
            Assert.That(bastion.IsHullCell(new GridPosition(0, 2)), Is.False);
            Assert.That(bastion.ModuleCount, Is.Zero);
            CollectionAssert.AreEqual(partitions, BastionPartitionTopology.Capture(bastion));
            Assert.That(bastion.TryGetExteriorAttachment(attachment.Id, out var found), Is.True);
            Assert.That(found.ContactBounds.Single().Contains(0.5m, 2.5m), Is.True);
        }

        [Test]
        public void ExplicitObstructionIsNotAutomaticallyAContactTarget()
        {
            var obstruction = new BastionAttachmentLocalBounds(0m, 1m, 1m, 2m);
            var attachment = Create(Array.Empty<BastionAttachmentLocalBounds>(), new[] { obstruction });
            Assert.That(attachment.ContactBounds, Is.Empty);
            Assert.That(attachment.FireObstructionBounds.Single().Contains(0.5m, 1.5m), Is.True);
        }

        private static BastionExteriorAttachment Create(IEnumerable<BastionAttachmentLocalBounds> contacts,
            IEnumerable<BastionAttachmentLocalBounds> blockers) =>
            new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, contacts, blockers);
    }
}
