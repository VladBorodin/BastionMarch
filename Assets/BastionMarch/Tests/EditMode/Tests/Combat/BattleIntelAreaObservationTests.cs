using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleIntelAreaObservationTests
    {
        private static readonly Guid SideId = new Guid("10000000-0000-0000-0000-000000000001");
        private static readonly Guid AreaId = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly Guid OtherAreaId = new Guid("20000000-0000-0000-0000-000000000002");

        [Test]
        public void OriginalSnapshotConstructorHasEmptyAreaRoster()
        {
            var snapshot = new BattleIntelSnapshot(SideId, 1, 1, Array.Empty<BattleIntelContact>());
            var intent = snapshot.Estimate(BattleAimTarget.AtWorldArea(Area(AreaId).Bounds));
            Assert.That(intent.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(snapshot.Areas, Is.Empty);
            Assert.That(snapshot.TryGetArea(AreaId, out var missing), Is.False);
            Assert.That(missing, Is.Null);
        }

        [Test]
        public void SnapshotCopiesAndSortsExplicitAreasWithoutInventingContacts()
        {
            var first = Area(AreaId, source: BattleIntelAreaSource.Acoustic);
            var second = Area(OtherAreaId, source: BattleIntelAreaSource.Reconnaissance);
            var input = new List<BattleIntelAreaObservation> { second, first };
            var snapshot = Snapshot(input);
            input.Clear();

            Assert.That(snapshot.Contacts, Is.Empty);
            Assert.That(snapshot.Areas.Count, Is.EqualTo(2));
            Assert.That(snapshot.Areas[0], Is.SameAs(first));
            Assert.That(snapshot.Areas[1], Is.SameAs(second));
            Assert.That(snapshot.TryGetArea(AreaId, out var found), Is.True);
            Assert.That(found.Source, Is.EqualTo(BattleIntelAreaSource.Acoustic));
            Assert.That(found.Bounds.Min, Is.EqualTo(new BattlePosition(70m, -5m)));
            Assert.That(found.Bounds.Max, Is.EqualTo(new BattlePosition(140m, 20m)));
            Assert.That(found.ObservedTurnNumber, Is.EqualTo(1));
            Assert.That(found.ObservedActionPhase, Is.EqualTo(1));
            Assert.That(snapshot.TryGetArea(Guid.Empty, out var missing), Is.False);
            Assert.That(missing, Is.Null);
            Assert.Throws<NotSupportedException>(() => ((IList<BattleIntelAreaObservation>)snapshot.Areas).Clear());
        }

        [Test]
        public void AreaIsNotAContactEvenWhenRawIdAndHiddenPositionCoincide()
        {
            // Deliberately use the same raw Guid to check lookup isolation.
            // Production area track ids must not come from hidden participant ids.
            var hidden = new BattleParticipant(AreaId, Guid.NewGuid(), "Hidden",
                new BattlePosition(100m, 0m), new BattleGeometry(10m, 4m, BattleFacing.Right));
            var area = Area(AreaId, source: BattleIntelAreaSource.Acoustic);
            var snapshot = Snapshot(new[] { area });
            var local = BattleAimTarget.AtParticipant(hidden.Id, new BattlePosition(1m, 1m));

            Assert.That(area.Bounds.Contains(hidden.Position), Is.True);
            Assert.That(local.Resolve(new BattleSpace(new[] { hidden })).IsSuccess, Is.True);
            Assert.That(snapshot.TryGetContact(hidden.Id, out _), Is.False);

            var unknown = snapshot.Estimate(local);
            Assert.That(unknown.Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(unknown.BattlePoint, Is.Null);
            Assert.That(unknown.BattleArea, Is.Null);
            Assert.That(unknown.Observation, Is.Null);

            var world = snapshot.Estimate(BattleAimTarget.AtWorldArea(area.Bounds));
            Assert.That(world.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(world.BattleArea, Is.EqualTo(area.Bounds));
            Assert.That(world.BattlePoint, Is.Null);
            Assert.That(world.Observation, Is.Null);
            Assert.That(snapshot.Areas[0], Is.SameAs(area));
        }

        [Test]
        public void AreaAndDisclosedPointContactHaveIndependentIdentity()
        {
            var area = Area(AreaId);
            var contact = new BattleIntelContact(AreaId, new BattlePosition(100m, 0m), 1, 1);
            var snapshot = new BattleIntelSnapshot(SideId, 1, 1, new[] { contact }, new[] { area });

            Assert.That(snapshot.TryGetContact(AreaId, out var foundContact), Is.True);
            Assert.That(snapshot.TryGetArea(AreaId, out var foundArea), Is.True);
            Assert.That(foundContact, Is.SameAs(contact));
            Assert.That(foundArea, Is.SameAs(area));
            Assert.That(snapshot.Estimate(BattleAimTarget.AtParticipant(AreaId, default)).Status,
                Is.EqualTo(BattleIntelAimStatus.GeometryUnknown));
        }

        [Test]
        public void NewAreaObservationDoesNotChangeEarlierBoundsOrFollowHiddenMovement()
        {
            var oldArea = Area(AreaId, source: BattleIntelAreaSource.Acoustic);
            var previous = Snapshot(new[] { oldArea });
            var participant = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Hidden",
                new BattlePosition(100m, 0m), new BattleGeometry(10m, 4m, BattleFacing.Right))
                .WithMovementLimits(new BattleMovementLimits(100m, 20m, 0m));
            var session = new BattleSession(new BattleSpace(new[] { participant }));
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime,
                new[] { new BattleMoveRequest(participant.Id, 30m) }).IsSuccess, Is.True);
            Assert.That(session.Space.TryGetParticipant(participant.Id, out var moved), Is.True);
            Assert.That(moved.Position, Is.EqualTo(new BattlePosition(130m, 0m)));

            var retained = new BattleIntelSnapshot(SideId, 1, 2, Array.Empty<BattleIntelContact>(),
                new[] { oldArea });
            Assert.That(retained.Areas[0].Bounds, Is.EqualTo(oldArea.Bounds));
            Assert.That(retained.Areas[0].ObservedActionPhase, Is.EqualTo(1));
            Assert.That(retained.Contacts, Is.Empty);

            var revisedBounds = new BattleBounds(new BattlePosition(125m, -1m), new BattlePosition(140m, 8m));
            var newArea = new BattleIntelAreaObservation(AreaId, revisedBounds, 1, 2, BattleIntelAreaSource.Reconnaissance);
            var updated = new BattleIntelSnapshot(SideId, 1, 2, Array.Empty<BattleIntelContact>(), new[] { newArea });

            Assert.That(updated.Areas[0].Bounds, Is.EqualTo(revisedBounds));
            Assert.That(updated.Areas[0].Source, Is.EqualTo(BattleIntelAreaSource.Reconnaissance));
            Assert.That(previous.Areas[0].Bounds, Is.EqualTo(oldArea.Bounds));
            Assert.That(previous.Areas[0].Source, Is.EqualTo(BattleIntelAreaSource.Acoustic));
        }

        [Test]
        public void InvalidAreaIdentityBoundsTimeAndSourceAreRejected()
        {
            var bounds = Area(AreaId).Bounds;
            Assert.Throws<ArgumentException>(() => new BattleIntelAreaObservation(Guid.Empty, bounds, 1, 1));
            Assert.Throws<ArgumentException>(() => new BattleIntelAreaObservation(AreaId, default, 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelAreaObservation(AreaId, bounds, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelAreaObservation(AreaId, bounds, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelAreaObservation(AreaId, bounds, 1, 1,
                (BattleIntelAreaSource)99));
            Assert.That(Area(AreaId).Source, Is.EqualTo(BattleIntelAreaSource.Unspecified));
        }

        [TestCase(1, 2)]
        [TestCase(2, 1)]
        public void FutureAreaObservationsAreRejected(int turn, int phase)
        {
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { Area(AreaId, turn, phase) }));
        }

        [Test]
        public void NullAndDuplicateAreasAreRejectedWithoutSilentlyChoosingOne()
        {
            Assert.Throws<ArgumentNullException>(() => Snapshot(null));
            Assert.Throws<ArgumentException>(() => Snapshot(new BattleIntelAreaObservation[] { null }));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { Area(AreaId), Area(AreaId) }));
        }

        private static BattleIntelAreaObservation Area(Guid id, int turn = 1, int phase = 1,
            BattleIntelAreaSource source = BattleIntelAreaSource.Unspecified)
        {
            return new BattleIntelAreaObservation(id,
                new BattleBounds(new BattlePosition(70m, -5m), new BattlePosition(140m, 20m)), turn, phase, source);
        }

        private static BattleIntelSnapshot Snapshot(IEnumerable<BattleIntelAreaObservation> areas)
        {
            return new BattleIntelSnapshot(SideId, 1, 1, Array.Empty<BattleIntelContact>(), areas);
        }
    }
}
