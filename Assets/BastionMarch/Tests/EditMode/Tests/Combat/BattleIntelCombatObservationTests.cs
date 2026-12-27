using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleIntelCombatObservationTests
    {
        private static readonly Guid Side = Guid.NewGuid();
        private static readonly Guid First = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly Guid Second = new Guid("20000000-0000-0000-0000-000000000002");

        [Test]
        public void LegacyConstructorsDoNotInventThreatsOrCombatEvents()
        {
            var empty = new BattleIntelSnapshot(Side, 2, 2, Array.Empty<BattleIntelContact>());
            var areas = new BattleIntelSnapshot(Side, 2, 2, Array.Empty<BattleIntelContact>(),
                new[] { new BattleIntelAreaObservation(First, Bounds(), 1, 1) });
            foreach (var snapshot in new[] { empty, areas })
            {
                Assert.That(snapshot.Threats, Is.Empty);
                Assert.That(snapshot.CombatEvents, Is.Empty);
                Assert.That(snapshot.TryGetThreat(First, out var threat), Is.False);
                Assert.That(threat, Is.Null);
                Assert.That(snapshot.TryGetCombatEvent(First, out var observation), Is.False);
                Assert.That(observation, Is.Null);
            }
        }

        [Test]
        public void DisclosedLocationsAreUnknownPointOrAreaNeverAnInventedCenter()
        {
            var point = BattleIntelCombatLocation.AtPoint(default);
            var area = BattleIntelCombatLocation.InArea(Bounds());
            var unknown = BattleIntelCombatLocation.Unknown;
            Assert.That(point.Point, Is.EqualTo(default(BattlePosition)));
            Assert.That(point.Area, Is.Null);
            Assert.That(area.Point, Is.Null);
            Assert.That(area.Area, Is.EqualTo(Bounds()));
            Assert.That(unknown.Point, Is.Null);
            Assert.That(unknown.Area, Is.Null);
            Assert.Throws<ArgumentException>(() => BattleIntelCombatLocation.InArea(default));
        }

        [Test]
        public void SnapshotCopiesAndOrdersThreatTracksAndReportsIndependently()
        {
            // Different namespaces: a track and an unrelated report can share raw IDs.
            var firstTrack = Threat(First);
            var secondTrack = Threat(Second);
            var lateReport = Report(First, 2, 2);
            var earlyReport = Report(Second, 1, 1);
            var threats = new List<BattleIntelThreatObservation> { secondTrack, firstTrack };
            var reports = new List<BattleIntelCombatEventObservation> { lateReport, earlyReport };
            var snapshot = Snapshot(threats, reports);
            threats.Clear();
            reports.Clear();

            Assert.That(snapshot.Threats.Select(t => t.TrackId), Is.EqualTo(new[] { First, Second }));
            Assert.That(snapshot.CombatEvents.Select(r => r.EventId), Is.EqualTo(new[] { Second, First }));
            Assert.That(snapshot.TryGetThreat(First, out var track), Is.True);
            Assert.That(track, Is.SameAs(firstTrack));
            Assert.That(snapshot.TryGetCombatEvent(First, out var report), Is.True);
            Assert.That(report, Is.SameAs(lateReport));
            Assert.That(snapshot.TryGetContact(First, out _), Is.False);
            Assert.That(snapshot.TryGetArea(First, out _), Is.False);
            Assert.That(snapshot.Estimate(BattleAimTarget.AtParticipant(First, default)).Status,
                Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleIntelThreatObservation>)snapshot.Threats).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<BattleIntelCombatEventObservation>)snapshot.CombatEvents).Clear());
        }

        [Test]
        public void DelayedReportKeepsOptionalOccurrenceDistinctFromDisclosureTime()
        {
            var late = new BattleIntelCombatEventObservation(First, BattleIntelCombatEventKind.ImpactObserved,
                BattleIntelCombatLocation.InArea(Bounds()), 2, 2, BattleIntelCombatSource.Reconnaissance, 1, 2);
            var unknown = Report(Second, 2, 1);
            Assert.That(late.OccurredTurnNumber, Is.EqualTo(1));
            Assert.That(late.OccurredActionPhase, Is.EqualTo(2));
            Assert.That(late.ObservedTurnNumber, Is.EqualTo(2));
            Assert.That(late.ObservedActionPhase, Is.EqualTo(2));
            Assert.That(late.Kind, Is.EqualTo(BattleIntelCombatEventKind.ImpactObserved));
            Assert.That(unknown.OccurredTurnNumber, Is.Null);
            Assert.That(unknown.OccurredActionPhase, Is.Null);
        }

        [Test]
        public void InvalidIdentitiesSourcesAndTimesAreRejected()
        {
            Assert.Throws<ArgumentException>(() => Threat(Guid.Empty));
            Assert.Throws<ArgumentOutOfRangeException>(() => Threat(First, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Threat(First, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelThreatObservation(First,
                BattleIntelCombatLocation.Unknown, 1, 1, (BattleIntelCombatSource)99));
            Assert.Throws<ArgumentException>(() => Report(Guid.Empty));
            Assert.Throws<ArgumentOutOfRangeException>(() => Report(First, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Report(First, 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelCombatEventObservation(First,
                (BattleIntelCombatEventKind)99, BattleIntelCombatLocation.Unknown, 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelCombatEventObservation(First,
                BattleIntelCombatEventKind.ImpactObserved, BattleIntelCombatLocation.Unknown, 1, 1,
                (BattleIntelCombatSource)99));
        }

        [Test]
        public void OccurrenceTimeMustBeCompletePositiveAndNotLaterThanObservation()
        {
            BattleIntelCombatEventObservation Create(int? turn, int? phase) =>
                new BattleIntelCombatEventObservation(First, BattleIntelCombatEventKind.ImpactObserved,
                    BattleIntelCombatLocation.Unknown, 2, 1, occurredTurnNumber: turn, occurredActionPhase: phase);

            Assert.Throws<ArgumentException>(() => Create(1, null));
            Assert.Throws<ArgumentException>(() => Create(null, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(1, 0));
            Assert.Throws<ArgumentException>(() => Create(2, 2));
            Assert.Throws<ArgumentException>(() => Create(3, 1));
            Assert.That(Create(2, 1).OccurredActionPhase, Is.EqualTo(1));
        }

        [TestCase(2, 3)]
        [TestCase(3, 1)]
        public void ObservationsFromTheFutureAreRejected(int turn, int phase)
        {
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { Threat(First, turn, phase) },
                Array.Empty<BattleIntelCombatEventObservation>()));
            Assert.Throws<ArgumentException>(() => Snapshot(Array.Empty<BattleIntelThreatObservation>(),
                new[] { Report(First, turn, phase) }));
        }

        [Test]
        public void NullAndDuplicateObservationsDoNotProducePartialRosters()
        {
            var noThreats = Array.Empty<BattleIntelThreatObservation>();
            var noEvents = Array.Empty<BattleIntelCombatEventObservation>();
            Assert.Throws<ArgumentNullException>(() => Snapshot(null, noEvents));
            Assert.Throws<ArgumentNullException>(() => Snapshot(noThreats, null));
            Assert.Throws<ArgumentException>(() => Snapshot(new BattleIntelThreatObservation[] { null }, noEvents));
            Assert.Throws<ArgumentException>(() => Snapshot(noThreats, new BattleIntelCombatEventObservation[] { null }));
            Assert.Throws<ArgumentException>(() => Snapshot(new[] { Threat(First), Threat(First) }, noEvents));
            Assert.Throws<ArgumentException>(() => Snapshot(noThreats, new[] { Report(First), Report(First) }));
        }

        private static BattleIntelSnapshot Snapshot(IEnumerable<BattleIntelThreatObservation> threats,
            IEnumerable<BattleIntelCombatEventObservation> events) =>
            new BattleIntelSnapshot(Side, 2, 2, Array.Empty<BattleIntelContact>(),
                Array.Empty<BattleIntelAreaObservation>(), threats, events);

        private static BattleBounds Bounds() => new BattleBounds(new BattlePosition(20m, 1m), new BattlePosition(40m, 5m));

        private static BattleIntelThreatObservation Threat(Guid id, int turn = 1, int phase = 1) =>
            new BattleIntelThreatObservation(id, BattleIntelCombatLocation.InArea(Bounds()), turn, phase,
                BattleIntelCombatSource.Acoustic);

        private static BattleIntelCombatEventObservation Report(Guid id, int turn = 1, int phase = 1) =>
            new BattleIntelCombatEventObservation(id, BattleIntelCombatEventKind.ImpactObserved,
                BattleIntelCombatLocation.Unknown, turn, phase);
    }
}
