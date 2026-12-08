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
    public sealed class BattleExteriorAttachmentContactQueryTests
    {
        private static BattlePosition P(decimal x, decimal y) => new BattlePosition(x, y);
        private static BastionAttachmentLocalBounds R(decimal x1, decimal y1, decimal x2, decimal y2) =>
            new BastionAttachmentLocalBounds(x1, y1, x2, y2);
        private static BastionHullFace Roof => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);

        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing = BattleFacing.Right) =>
            BattleParticipant.FromBastion(bastion, Guid.NewGuid(), P(5m, 0m), new BattleGeometry(10m, 10m, facing));

        private static BastionExteriorAttachment Install(Bastion bastion,
            BastionAttachmentLocalBounds[] contacts, BastionAttachmentLocalBounds[] blockers,
            BastionAttachmentLocalBounds[] mounting = null)
        {
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, contacts, blockers,
                mounting ?? Array.Empty<BastionAttachmentLocalBounds>());
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            return attachment;
        }

        [TestCase(BattleFacing.Right, 2)]
        [TestCase(BattleFacing.Left, 6)]
        public void GeometryOutsideBaseEnvelopeIsFoundAndMirrored(BattleFacing facing, int minX)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = Install(bastion, new[] { R(0.2m, 1m, 0.4m, 2m) }, Array.Empty<BastionAttachmentLocalBounds>());
            var participant = Participant(bastion, facing);
            var hit = BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(0m, 15m), P(10m, 15m)).Single();
            Assert.That(hit.ParticipantId, Is.EqualTo(participant.Id));
            Assert.That(hit.AttachmentId, Is.EqualTo(attachment.Id));
            Assert.That(hit.Bounds.Min, Is.EqualTo(P(minX, 10m)));
            Assert.That(hit.Bounds.Max, Is.EqualTo(P(minX + 2, 20m)));
            Assert.That(hit.EntryFraction, Is.EqualTo(minX / 10d).Within(1e-12));
            Assert.That(hit.ExitFraction, Is.EqualTo((minX + 2) / 10d).Within(1e-12));
            Assert.That(BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, P(0m, 15m), P(10m, 15m)), Is.Empty);
        }

        [Test]
        public void ContactAndObstructionQueriesDoNotInferEachOther()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = Install(bastion, new[] { R(0m, 1m, 0.3m, 2m) }, new[] { R(0.7m, 1m, 1m, 2m) });
            var participant = Participant(bastion);
            var a = P(1m, 9m); var b = P(1m, 21m);
            Assert.That(BattleExteriorAttachmentContactQuery.AssessContacts(participant, a, b).Single().AttachmentId, Is.EqualTo(attachment.Id));
            Assert.That(BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, a, b), Is.Empty);
            a = P(8m, 9m); b = P(8m, 21m);
            Assert.That(BattleExteriorAttachmentContactQuery.AssessContacts(participant, a, b), Is.Empty);
            Assert.That(BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, a, b).Single().AttachmentId, Is.EqualTo(attachment.Id));
        }

        [Test]
        public void MountingOnlyDoesNotBecomePhysicalGeometry()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Install(bastion, Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>(),
                new[] { R(0m, 1m, 1m, 2m) });
            var participant = Participant(bastion);
            Assert.That(BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(5m, 5m), P(5m, 25m)), Is.Empty);
            Assert.That(BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, P(5m, 5m), P(5m, 25m)), Is.Empty);
        }

        [Test]
        public void RegionOrderFollowsTrajectoryAndPreservesOriginalIndices()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Install(bastion, new[] { R(0.7m, 1m, 0.9m, 2m), R(0.1m, 1m, 0.3m, 2m) }, Array.Empty<BastionAttachmentLocalBounds>());
            var participant = Participant(bastion);
            var forward = BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(0m, 15m), P(10m, 15m));
            var reverse = BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(10m, 15m), P(0m, 15m));
            CollectionAssert.AreEqual(new[] { 1, 0 }, forward.Select(c => c.RegionIndex));
            CollectionAssert.AreEqual(new[] { 0, 1 }, reverse.Select(c => c.RegionIndex));
        }

        [Test]
        public void OverlappingRegionsRemainSeparateCandidatesWithStableTieOrder()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var region = R(0.2m, 1m, 0.8m, 2m);
            var first = Install(bastion, new[] { region, region }, Array.Empty<BastionAttachmentLocalBounds>());
            var second = Install(bastion, new[] { region }, Array.Empty<BastionAttachmentLocalBounds>());
            var hits = BattleExteriorAttachmentContactQuery.AssessContacts(Participant(bastion), P(0m, 15m), P(10m, 15m));
            Assert.That(hits.Count, Is.EqualTo(3));
            CollectionAssert.AreEqual(new[] { first.Id, first.Id, second.Id }.OrderBy(id => id), hits.Select(c => c.AttachmentId));
            CollectionAssert.AreEqual(new[] { 0, 1 }, hits.Where(c => c.AttachmentId == first.Id).Select(c => c.RegionIndex));
        }

        [Test]
        public void InsideAndEndpointTouchUseInclusiveBounds()
        {
            var bastion = new Bastion("Hull", 1, 1);
            Install(bastion, new[] { R(0m, 1m, 1m, 2m) }, Array.Empty<BastionAttachmentLocalBounds>());
            var participant = Participant(bastion);
            var inside = BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(5m, 15m), P(5m, 25m)).Single();
            Assert.That(inside.StartsInside, Is.True);
            Assert.That(inside.EndsInside, Is.False);
            Assert.That(inside.EntryFraction, Is.Zero);
            Assert.That(inside.ExitFraction, Is.EqualTo(0.5d));
            var touch = BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(-5m, 15m), P(0m, 15m)).Single();
            Assert.That(touch.EntryFraction, Is.EqualTo(1d));
            Assert.That(touch.ExitFraction, Is.EqualTo(1d));
            Assert.That(touch.EndsInside, Is.True);
            var stationary = BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(5m, 15m), P(5m, 15m)).Single();
            Assert.That(stationary.EntryFraction, Is.Zero);
            Assert.That(stationary.ExitFraction, Is.Zero);
        }

        [Test]
        public void RemovalAffectsNewQueriesButNotReadOnlyResults()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var attachment = Install(bastion, new[] { R(0m, 1m, 1m, 2m) }, Array.Empty<BastionAttachmentLocalBounds>());
            var participant = Participant(bastion);
            var before = BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(5m, 5m), P(5m, 25m));
            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(BattleExteriorAttachmentContactQuery.AssessContacts(participant, P(5m, 5m), P(5m, 25m)), Is.Empty);
            Assert.That(before.Single().AttachmentId, Is.EqualTo(attachment.Id));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleExteriorAttachmentContact>)before).Clear());
        }

        [Test]
        public void MissingBastionGeometryIsNotReportedAsAnEmptyResult()
        {
            Assert.Throws<ArgumentNullException>(() => BattleExteriorAttachmentContactQuery.AssessContacts(null, P(0m, 0m), P(1m, 1m)));
            var participant = BattleParticipant.FromBastion(new Bastion("Hull", 1, 1), Guid.NewGuid(), P(0m, 0m));
            Assert.Throws<ArgumentException>(() => BattleExteriorAttachmentContactQuery.AssessFireObstructions(participant, P(0m, 0m), P(1m, 1m)));
        }
    }
}
