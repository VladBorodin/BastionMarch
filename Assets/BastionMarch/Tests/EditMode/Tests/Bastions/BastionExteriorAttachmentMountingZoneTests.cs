using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionExteriorAttachmentMountingZoneTests
    {
        private static BastionHullFace Roof => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
        private static readonly BastionAttachmentLocalBounds[] Empty = Array.Empty<BastionAttachmentLocalBounds>();
        private static BastionAttachmentLocalBounds Zone(decimal x, decimal deck, decimal maxX, decimal maxDeck) =>
            new BastionAttachmentLocalBounds(x, deck, maxX, maxDeck);

        private static BastionExteriorAttachment Create(params BastionAttachmentLocalBounds[] zones) =>
            new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, Empty, Empty, zones);

        [Test]
        public void LegacyConstructorsDoNotInferMountingReservations()
        {
            var region = Zone(0m, 1m, 1m, 2m);
            Assert.That(new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }).MountingZones, Is.Empty);
            Assert.That(new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, new[] { region },
                new[] { region }).MountingZones, Is.Empty);
        }

        [Test]
        public void ReservationsAreCopiedAndReadOnly()
        {
            var zones = new List<BastionAttachmentLocalBounds> { Zone(0m, 1m, 1m, 2m) };
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, Empty, Empty, zones);
            zones.Clear();
            Assert.That(attachment.MountingZones.Count, Is.EqualTo(1));
            Assert.Throws<NotSupportedException>(() => ((IList<BastionAttachmentLocalBounds>)attachment.MountingZones).Clear());
        }

        [Test]
        public void NullAndInvalidReservationsAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => Create(null));
            Assert.Throws<ArgumentException>(() => Create(default(BastionAttachmentLocalBounds)));
        }

        [Test]
        public void PositiveOverlapRejectsWholeInstallationAndRemovalFreesReservation()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var first = Create(Zone(0m, 1m, 1m, 2m));
            var second = Create(Zone(2m, 1m, 3m, 2m), Zone(0.5m, 1m, 1.5m, 2m));
            Assert.That(bastion.TryInstallExteriorAttachment(first), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(second), Is.False);
            Assert.That(bastion.ExteriorAttachmentCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetExteriorAttachment(second.Id, out _), Is.False);
            Assert.That(bastion.TryRemoveExteriorAttachment(first.Id, out _), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(second), Is.True);
        }

        [Test]
        public void TouchingEdgesAndCornersAreAllowedOnSharedFace()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(Zone(0m, 1m, 1m, 2m))), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(Zone(1m, 1m, 2m, 2m))), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(Zone(-1m, 2m, 0m, 3m))), Is.True);
            Assert.That(bastion.ExteriorAttachmentCount, Is.EqualTo(3));
        }

        [Test]
        public void ConflictsAreCheckedAcrossDifferentMountingFaces()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var region = Zone(0.5m, 1m, 1.5m, 2m);
            var other = new BastionHullFace(new GridPosition(1, 0), GridDirection.Up);
            Assert.That(bastion.TryInstallExteriorAttachment(Create(region)), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(),
                new[] { other }, Empty, Empty, new[] { region })), Is.False);
        }

        [Test]
        public void DecorativeAndContactOnlyEquipmentDoNotReserveAreaImplicitly()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var region = Zone(0m, 1m, 1m, 2m);
            var decorative = Create();
            var contactOnly = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, new[] { region }, Empty);
            var obstructionOnly = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, Empty, new[] { region });
            Assert.That(bastion.TryInstallExteriorAttachment(Create(region)), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(decorative), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(contactOnly), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(obstructionOnly), Is.True);
            Assert.That(decorative.ContactBounds, Is.Empty);
            Assert.That(decorative.FireObstructionBounds, Is.Empty);
        }

        [Test]
        public void ReservationDoesNotBecomeContactObstructionOrHullGeometry()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var mask = bastion.HullMask;
            var attachment = Create(Zone(-0.25m, 1m, 1.25m, 2m));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(attachment.ContactBounds, Is.Empty);
            Assert.That(attachment.FireObstructionBounds, Is.Empty);
            Assert.That(bastion.HullMask, Is.SameAs(mask));
            Assert.That(bastion.IsHullCell(new GridPosition(0, 1)), Is.False);
        }

        [Test]
        public void OverlapUsesStrictAreaRatherThanInclusiveContactEdges()
        {
            var region = Zone(-1m, 1m, 1m, 3m);
            Assert.That(region.OverlapsArea(Zone(-0.5m, 1.5m, 0.5m, 2.5m)), Is.True);
            Assert.That(region.OverlapsArea(region), Is.True);
            Assert.That(region.OverlapsArea(Zone(1m, 1m, 2m, 2m)), Is.False);
            Assert.That(region.OverlapsArea(Zone(-2m, 0m, -1m, 1m)), Is.False);
            Assert.That(region.OverlapsArea(default), Is.False);
            Assert.That(default(BastionAttachmentLocalBounds).OverlapsArea(region), Is.False);
        }
    }
}
