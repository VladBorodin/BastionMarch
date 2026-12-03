using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleIntelSnapshotTests
    {
        private static readonly Guid SideId = new Guid("10000000-0000-0000-0000-000000000001");
        private static readonly Guid OtherSideId = new Guid("10000000-0000-0000-0000-000000000002");
        private static readonly Guid TargetId = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly Guid OtherId = new Guid("20000000-0000-0000-0000-000000000002");

        [TestCase(BattleFacing.Right, 96)]
        [TestCase(BattleFacing.Left, 104)]
        public void CurrentObservationResolvesContinuousPoint(BattleFacing facing, int expectedX)
        {
            var contact = Contact(facing: facing);
            var estimate = Snapshot(contact).Estimate(LocalTarget());

            AssertPoint(estimate, BattleIntelAimStatus.CurrentObservation, new BattlePosition(expectedX, 22.375m));
            Assert.That(estimate.Observation, Is.SameAs(contact));
        }

        [Test]
        public void HiddenMovementDoesNotUpdateLastKnownPosition()
        {
            var contact = Contact();
            var snapshot = new BattleIntelSnapshot(SideId, 1, 2, new[] { contact });
            var participant = new BattleParticipant(TargetId, OtherSideId, "Target", contact.ObservedPosition, contact.ObservedGeometry)
                .WithMovementLimits(new BattleMovementLimits(100m, 20m, 0m));
            var session = new BattleSession(new BattleSpace(new[] { participant }));
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(TargetId, 30m) }).IsSuccess, Is.True);

            var target = LocalTarget();
            var actual = target.Resolve(session.Space);
            Assert.That(actual.IsSuccess, Is.True);
            Assert.That(actual.BattlePoint, Is.EqualTo(new BattlePosition(126m, 22.375m)));
            AssertPoint(snapshot.Estimate(target), BattleIntelAimStatus.LastKnownObservation, new BattlePosition(96m, 22.375m));
        }

        [Test]
        public void NewObservationDoesNotModifyEarlierSnapshot()
        {
            var oldSnapshot = Snapshot(Contact());
            var updated = new BattleIntelContact(TargetId, new BattlePosition(130m, 20m), 1, 2, Geometry());
            var newSnapshot = new BattleIntelSnapshot(SideId, 1, 2, new[] { updated });

            AssertPoint(newSnapshot.Estimate(LocalTarget()), BattleIntelAimStatus.CurrentObservation, new BattlePosition(126m, 22.375m));
            AssertPoint(oldSnapshot.Estimate(LocalTarget()), BattleIntelAimStatus.CurrentObservation, new BattlePosition(96m, 22.375m));
        }

        [Test]
        public void EarlierTurnIsLastKnownEvenIfPhaseNumberMatches()
        {
            var snapshot = new BattleIntelSnapshot(SideId, 2, 1, new[] { Contact() });
            AssertPoint(snapshot.Estimate(LocalTarget()), BattleIntelAimStatus.LastKnownObservation, new BattlePosition(96m, 22.375m));
        }

        [Test]
        public void DifferentSidesCanHaveDifferentKnowledgeOfSameContact()
        {
            var first = Snapshot(Contact());
            var second = new BattleIntelSnapshot(OtherSideId, 1, 1, Array.Empty<BattleIntelContact>());
            Assert.That(first.ObserverSideId, Is.EqualTo(SideId));
            Assert.That(second.ObserverSideId, Is.EqualTo(OtherSideId));
            Assert.That(first.Estimate(LocalTarget()).IsSuccess, Is.True);
            AssertRejected(second.Estimate(LocalTarget()), BattleIntelAimStatus.UnknownContact);
        }

        [Test]
        public void UnknownContactReturnsNoCoordinatesEvenWhenRealParticipantExists()
        {
            var actual = new BattleParticipant(TargetId, OtherSideId, "Hidden", new BattlePosition(100m, 20m), Geometry());
            Assert.That(LocalTarget().Resolve(new BattleSpace(new[] { actual })).IsSuccess, Is.True);
            AssertRejected(Snapshot().Estimate(LocalTarget()), BattleIntelAimStatus.UnknownContact);
        }

        [Test]
        public void ContactWithoutGeometryCannotResolveLocalPoint()
        {
            var contact = new BattleIntelContact(TargetId, new BattlePosition(100m, 20m), 1, 1);
            var estimate = Snapshot(contact).Estimate(LocalTarget());
            AssertRejected(estimate, BattleIntelAimStatus.GeometryUnknown);
            Assert.That(estimate.Observation, Is.SameAs(contact));
        }

        [Test]
        public void PointOutsideKnownEnvelopeIsNotClamped()
        {
            var target = BattleAimTarget.AtParticipant(TargetId, new BattlePosition(11m, 1m));
            AssertRejected(Snapshot(Contact()).Estimate(target), BattleIntelAimStatus.PointOutsideKnownEnvelope);
        }

        [Test]
        public void EnvelopeBoundaryRemainsAValidIntention()
        {
            var target = BattleAimTarget.AtParticipant(TargetId, new BattlePosition(10m, 4m));
            AssertPoint(Snapshot(Contact()).Estimate(target), BattleIntelAimStatus.CurrentObservation, new BattlePosition(105m, 24m));
        }

        [Test]
        public void UnrepresentableObservedPointIsRejected()
        {
            var contact = new BattleIntelContact(TargetId, new BattlePosition(decimal.MaxValue, 0m), 1, 1, Geometry());
            var target = BattleAimTarget.AtParticipant(TargetId, new BattlePosition(10m, 0m));
            AssertRejected(Snapshot(contact).Estimate(target), BattleIntelAimStatus.CoordinateOverflow);
        }

        [Test]
        public void FixedPointDoesNotRequireContactOrImplyVisibility()
        {
            var point = new BattlePosition(-15.5m, 7m);
            var result = Snapshot().Estimate(BattleAimTarget.AtWorldPoint(point));
            AssertPoint(result, BattleIntelAimStatus.WorldIntent, point);
            Assert.That(result.Observation, Is.Null);
        }

        [Test]
        public void FixedAreaDoesNotInventCenterOrContact()
        {
            var area = new BattleBounds(new BattlePosition(-10m, 0m), new BattlePosition(20m, 5m));
            var result = Snapshot().Estimate(BattleAimTarget.AtWorldArea(area));
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(result.BattleArea, Is.EqualTo(area));
            Assert.That(result.BattlePoint, Is.Null);
            Assert.That(result.Observation, Is.Null);
        }

        [Test]
        public void SnapshotCopiesInputAndExposesStableReadOnlyContacts()
        {
            var first = Contact();
            var second = new BattleIntelContact(OtherId, default, 1, 1);
            var input = new List<BattleIntelContact> { second, first };
            var snapshot = new BattleIntelSnapshot(SideId, 1, 1, input);
            input.Clear();

            Assert.That(snapshot.Contacts.Count, Is.EqualTo(2));
            Assert.That(snapshot.Contacts[0], Is.SameAs(first));
            Assert.That(snapshot.Contacts[1], Is.SameAs(second));
            Assert.That(snapshot.TryGetContact(TargetId, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(first));
            Assert.That(snapshot.TryGetContact(Guid.Empty, out var missing), Is.False);
            Assert.That(missing, Is.Null);
            Assert.Throws<NotSupportedException>(() => ((IList<BattleIntelContact>)snapshot.Contacts).Clear());
        }

        [Test]
        public void DuplicateContactsAreRejectedInsteadOfChoosingOneSilently()
        {
            Assert.Throws<ArgumentException>(() => Snapshot(Contact(), Contact()));
        }

        [TestCase(1, 2)]
        [TestCase(2, 1)]
        public void FutureObservationCannotEnterEarlierSnapshot(int turn, int phase)
        {
            var contact = new BattleIntelContact(TargetId, default, turn, phase);
            Assert.Throws<ArgumentException>(() => Snapshot(contact));
        }

        [Test]
        public void InvalidIdentityAndTimeAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new BattleIntelContact(Guid.Empty, default, 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelContact(TargetId, default, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelContact(TargetId, default, 1, 0));
            Assert.Throws<ArgumentException>(() => new BattleIntelSnapshot(Guid.Empty, 1, 1, Array.Empty<BattleIntelContact>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelSnapshot(SideId, 0, 1, Array.Empty<BattleIntelContact>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelSnapshot(SideId, 1, 0, Array.Empty<BattleIntelContact>()));
        }

        [Test]
        public void NullArgumentsAreRejectedAndEmptyContactsAreAllowed()
        {
            Assert.Throws<ArgumentNullException>(() => new BattleIntelSnapshot(SideId, 1, 1, null));
            Assert.Throws<ArgumentException>(() => Snapshot(new BattleIntelContact[] { null }));
            Assert.Throws<ArgumentNullException>(() => Snapshot().Estimate(null));
            Assert.That(Snapshot().Contacts, Is.Empty);
        }

        private static BattleGeometry Geometry(BattleFacing facing = BattleFacing.Right) => new BattleGeometry(10m, 4m, facing);

        private static BattleIntelContact Contact(BattleFacing facing = BattleFacing.Right)
        {
            return new BattleIntelContact(TargetId, new BattlePosition(100m, 20m), 1, 1, Geometry(facing));
        }

        private static BattleIntelSnapshot Snapshot(params BattleIntelContact[] contacts) => new BattleIntelSnapshot(SideId, 1, 1, contacts);

        private static BattleAimTarget LocalTarget() => BattleAimTarget.AtParticipant(TargetId, new BattlePosition(1m, 2.375m));

        private static void AssertPoint(BattleIntelAimEstimate result, BattleIntelAimStatus status, BattlePosition point)
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Status, Is.EqualTo(status));
            Assert.That(result.BattlePoint, Is.EqualTo(point));
            Assert.That(result.BattleArea, Is.Null);
        }

        private static void AssertRejected(BattleIntelAimEstimate result, BattleIntelAimStatus status)
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Status, Is.EqualTo(status));
            Assert.That(result.BattlePoint, Is.Null);
            Assert.That(result.BattleArea, Is.Null);
        }
    }
}
