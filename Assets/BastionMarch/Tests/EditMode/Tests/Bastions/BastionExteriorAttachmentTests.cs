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
    public sealed class BastionExteriorAttachmentTests
    {
        [Test]
        public void AttachmentCopiesMountingFacesAndExposesReadOnlyList()
        {
            var faces = new List<BastionHullFace> { Face(0, 0, GridDirection.Up) };
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), faces);
            faces.Clear();
            Assert.That(attachment.MountingFaces.Count, Is.EqualTo(1));
            Assert.Throws<NotSupportedException>(() => ((IList<BastionHullFace>)attachment.MountingFaces).Clear());
        }

        [Test]
        public void InvalidAttachmentIdentityOrMountingFacesAreRejected()
        {
            var face = Face(0, 0, GridDirection.Up);
            Assert.Throws<ArgumentException>(() => new BastionExteriorAttachment(Guid.Empty, new[] { face }));
            Assert.Throws<ArgumentNullException>(() => new BastionExteriorAttachment(Guid.NewGuid(), null));
            Assert.Throws<ArgumentException>(() => Create());
            Assert.Throws<ArgumentException>(() => Create(face, face));
        }

        [Test]
        public void ExteriorInstallationDoesNotChangeHullModulesOrPartitions()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var mask = bastion.HullMask;
            var partitions = BastionPartitionTopology.Capture(bastion);
            var attachment = Create(Face(0, 0, GridDirection.Up), Face(1, 0, GridDirection.Up));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.ExteriorAttachmentCount, Is.EqualTo(1));
            Assert.That(bastion.HullMask, Is.SameAs(mask));
            Assert.That(bastion.IsHullCell(new GridPosition(0, 1)), Is.False);
            Assert.That(bastion.ModuleCount, Is.Zero);
            CollectionAssert.AreEqual(partitions, BastionPartitionTopology.Capture(bastion));
            Assert.That(bastion.TryGetExteriorAttachment(attachment.Id, out var found), Is.True);
            Assert.That(found, Is.SameAs(attachment));
        }

        [Test]
        public void InvalidMountingFaceRejectsWholeInstallation()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var valid = Face(0, 0, GridDirection.Up);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(valid, Face(0, 0, GridDirection.Right))), Is.False);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(Face(0, 1, GridDirection.Up))), Is.False);
            Assert.That(bastion.ExteriorAttachmentCount, Is.Zero);
            Assert.Throws<ArgumentNullException>(() => bastion.TryInstallExteriorAttachment(null));
        }

        [Test]
        public void MaskBoundaryRatherThanBoundingRectangleControlsMounting()
        {
            var mask = new BastionHullMask(2, 2, new[] { new GridPosition(0, 0), new GridPosition(0, 1), new GridPosition(1, 0) });
            var bastion = new Bastion("Hull", 2, 2, mask);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(Face(1, 0, GridDirection.Up))), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(Face(1, 1, GridDirection.Up))), Is.False);
        }

        [Test]
        public void DuplicateIdIsRejectedAndRemovalDoesNotChangePreviousSnapshot()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = Create(Face(0, 0, GridDirection.Up));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(new BastionExteriorAttachment(attachment.Id,
                new[] { Face(0, 0, GridDirection.Left) })), Is.False);
            var snapshot = bastion.ExteriorAttachments;
            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(attachment));
            Assert.That(bastion.ExteriorAttachmentCount, Is.Zero);
            Assert.That(bastion.TryGetExteriorAttachment(attachment.Id, out _), Is.False);
            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.False);
            Assert.That(snapshot.Single(), Is.SameAs(attachment));
            Assert.Throws<NotSupportedException>(() => ((IList<BastionExteriorAttachment>)snapshot).Clear());
        }

        [Test]
        public void MountingIdentityIsIndependentOfInternalModuleOccupancy()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = Create(Face(0, 0, GridDirection.Up));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            Assert.That(bastion.TryRemoveModule(placement.Module.Id, out _), Is.True);
            Assert.That(bastion.TryGetExteriorAttachment(attachment.Id, out var found), Is.True);
            Assert.That(found, Is.SameAs(attachment));
        }

        [Test]
        public void SharedMountingFaceDoesNotYetImplyExclusiveMountingSpace()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = Face(0, 0, GridDirection.Up);
            var first = Create(face);
            var second = Create(face);
            Assert.That(bastion.TryInstallExteriorAttachment(first), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(second), Is.True);
            CollectionAssert.AreEqual(new[] { first, second }.OrderBy(item => item.Id), bastion.ExteriorAttachments);
        }

        private static BastionExteriorAttachment Create(params BastionHullFace[] faces) => new BastionExteriorAttachment(Guid.NewGuid(), faces);
        private static BastionHullFace Face(int x, int deck, GridDirection direction) => new BastionHullFace(new GridPosition(x, deck), direction);
    }
}
