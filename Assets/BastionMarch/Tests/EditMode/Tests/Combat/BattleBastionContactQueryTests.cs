using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleBastionContactQueryTests
    {
        [TestCase(BattleFacing.Right, -5, 10)]
        [TestCase(BattleFacing.Left, 0, 15)]
        public void EnvelopeExtendsToContactGeometryAndMirrors(BattleFacing facing, int minX, int maxX)
        {
            var bastion = new Bastion("Hull", 1, 1);
            Install(bastion, new[] { R(-0.5m, 1m, 0.3m, 2m) });
            var participant = Participant(bastion, facing);
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(participant, out var bounds), Is.True);
            Assert.That(bounds.Min, Is.EqualTo(P(minX, 0m)));
            Assert.That(bounds.Max, Is.EqualTo(P(maxX, 20m)));
            Assert.That(BattleEnvelopeIntersection.TryIntersect(P(-10m, 15m), P(20m, 15m), bounds, out _, out _), Is.True);
            var hits = BattleBastionContactQuery.Assess(participant, P(-10m, 15m), P(20m, 15m));
            Assert.That(hits.Single().Kind, Is.EqualTo(BattleBastionContactKind.ExteriorAttachment));
        }

        [Test]
        public void ObstructionAndMountingOnlyDoNotExpandDamageEnvelope()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Install(bastion, Array.Empty<BastionAttachmentLocalBounds>(),
                new[] { R(0m, 1m, 1m, 3m) }, new[] { R(0m, 1m, 1m, 4m) });
            var participant = Participant(bastion);
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(participant, out var bounds), Is.True);
            Assert.That(bounds.Max, Is.EqualTo(P(10m, 10m)));
            Assert.That(BattleBastionContactQuery.Assess(participant, P(5m, 15m), P(5m, 25m)), Is.Empty);
            Assert.That(BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, P(5m, 15m), P(5m, 25m)).Count, Is.EqualTo(1));
        }

        [Test]
        public void EmptySpaceInsideExtendedEnvelopeIsNotAContact()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Install(bastion, new[] { R(0m, 1m, 0.2m, 2m) });
            var participant = Participant(bastion);
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(participant, out var bounds), Is.True);
            Assert.That(BattleEnvelopeIntersection.TryIntersect(P(5m, 15m), P(9m, 15m), bounds, out _, out _), Is.True);
            Assert.That(BattleBastionContactQuery.Assess(participant, P(5m, 15m), P(9m, 15m)), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnifiedContactsFollowPathInEitherDirection(bool reverse)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = Install(bastion, new[] { R(-1m, 0.2m, -0.5m, 0.8m) });
            var participant = Participant(bastion);
            var start = P(-15m, 5m); var end = P(15m, 5m);
            var hits = BattleBastionContactQuery.Assess(participant, reverse ? end : start, reverse ? start : end);
            Assert.That(hits.Count, Is.EqualTo(3));
            var expected = new[] { BattleBastionContactKind.ExteriorAttachment,
                BattleBastionContactKind.StructuralBoundary, BattleBastionContactKind.StructuralBoundary };
            CollectionAssert.AreEqual(reverse ? expected.Reverse().ToArray() : expected, hits.Select(h => h.Kind));
            var equipment = hits.Single(h => h.AttachmentContact != null);
            Assert.That(equipment.AttachmentContact.AttachmentId, Is.EqualTo(attachment.Id));
            Assert.That(equipment.BoundaryContact, Is.Null);
            Assert.That(hits.All(h => h.ParticipantId == participant.Id), Is.True);
            Assert.That(hits[0].EntryFraction, Is.LessThan(hits[1].EntryFraction));
            Assert.That(hits[1].EntryFraction, Is.LessThan(hits[2].EntryFraction));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleBastionContact>)hits).Clear());
        }

        [Test]
        public void CoincidentCandidatesAreNotMergedAndOpeningStaysNested()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0m, 1m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Install(bastion, new[] { R(0m, 1m, 1m, 2m), R(0m, 1m, 1m, 2m) });
            var hits = BattleBastionContactQuery.Assess(Participant(bastion), P(5m, 5m), P(5m, 10m));
            Assert.That(hits.Count, Is.EqualTo(3));
            Assert.That(hits.All(h => h.EntryFraction == 1d && h.ExitFraction == 1d), Is.True);
            Assert.That(hits[0].BoundaryContact.ExteriorOpenings.Single().Opening, Is.SameAs(opening));
            CollectionAssert.AreEqual(new[] { 0, 1 }, hits.Skip(1).Select(h => h.AttachmentContact.RegionIndex));
        }

        [Test]
        public void RemovingAttachmentShrinksNextEnvelopeButNotOldResult()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = Install(bastion, new[] { R(0m, -2m, 1m, 0m) });
            var participant = Participant(bastion);
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(participant, out var before), Is.True);
            var hits = BattleBastionContactQuery.Assess(participant, P(5m, -15m), P(5m, -5m));
            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(participant, out var after), Is.True);
            Assert.That(before.Min.Y, Is.EqualTo(-20m));
            Assert.That(after.Min.Y, Is.Zero);
            Assert.That(hits.Single().AttachmentContact.AttachmentId, Is.EqualTo(attachment.Id));
            Assert.That(BattleBastionContactQuery.Assess(participant, P(5m, -15m), P(5m, -5m)), Is.Empty);
        }

        [Test]
        public void UnrepresentableContactEnvelopeIsUnresolvedNotSmaller()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Install(bastion, new[] { R(0m, 1m, 1m, decimal.MaxValue) });
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(Participant(bastion), out _), Is.False);
        }

        [Test]
        public void MissingGeometryAndNonBastionParticipantsPreserveExistingEnvelopeContract()
        {
            var point = P(5m, 0m);
            var missing = BattleParticipant.FromBastion(new Bastion("Hull", 1, 1), Guid.NewGuid(), point);
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(missing, out _), Is.False);
            var other = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Other", point,
                new BattleGeometry(10m, 10m, BattleFacing.Left));
            Assert.That(BattleEnvelopeContactQuery.TryGetEnvelope(other, out var bounds), Is.True);
            Assert.That(bounds.Min, Is.EqualTo(P(0m, 0m)));
            Assert.That(bounds.Max, Is.EqualTo(P(10m, 10m)));
            Assert.Throws<ArgumentException>(() => BattleBastionContactQuery.Assess(other, point, point));
            Assert.Throws<ArgumentNullException>(() => BattleEnvelopeContactQuery.TryGetEnvelope(null, out _));
        }

        private static BattlePosition P(decimal x, decimal y) => new BattlePosition(x, y);
        private static BastionAttachmentLocalBounds R(decimal x1, decimal y1, decimal x2, decimal y2) =>
            new BastionAttachmentLocalBounds(x1, y1, x2, y2);
        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing = BattleFacing.Right) =>
            BattleParticipant.FromBastion(bastion, Guid.NewGuid(), P(5m, 0m), new BattleGeometry(10m, 10m, facing));

        private static BastionExteriorAttachment Install(Bastion bastion, BastionAttachmentLocalBounds[] contacts,
            BastionAttachmentLocalBounds[] blockers = null, BastionAttachmentLocalBounds[] mounting = null)
        {
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, contacts,
                blockers ?? Array.Empty<BastionAttachmentLocalBounds>(), mounting ?? Array.Empty<BastionAttachmentLocalBounds>());
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            return attachment;
        }
    }
}
