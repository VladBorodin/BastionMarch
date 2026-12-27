using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BattleIntelCombatPresentationTests
    {
        [Test]
        public void OnlyDisclosedThreatsAndReportsAreProjectedWithTheirKnowledgePrecision()
        {
            Guid side = Guid.NewGuid();
            var point = new BattlePosition(25m, 2m);
            var area = new BattleBounds(new BattlePosition(40m, 0m), new BattlePosition(60m, 8m));
            var current = new BattleIntelThreatObservation(Guid.NewGuid(), BattleIntelCombatLocation.AtPoint(point),
                2, 2, BattleIntelCombatSource.Visual);
            var lastKnown = new BattleIntelThreatObservation(Guid.NewGuid(), BattleIntelCombatLocation.InArea(area),
                2, 1, BattleIntelCombatSource.Acoustic);
            var unknown = new BattleIntelThreatObservation(Guid.NewGuid(), BattleIntelCombatLocation.Unknown,
                1, 2);
            var report = new BattleIntelCombatEventObservation(Guid.NewGuid(), BattleIntelCombatEventKind.ImpactObserved,
                BattleIntelCombatLocation.InArea(area), 2, 2, BattleIntelCombatSource.Reconnaissance, 1, 2);
            var oldReport = new BattleIntelCombatEventObservation(Guid.NewGuid(), BattleIntelCombatEventKind.DamageReported,
                BattleIntelCombatLocation.Unknown, 2, 1, BattleIntelCombatSource.OwnTelemetry);
            var tracks = new List<BattleIntelThreatObservation> { lastKnown, current, unknown };
            var events = new List<BattleIntelCombatEventObservation> { report, oldReport };
            var snapshot = BattleIntelPresentationState.Capture(side, Intel(side, 2, 2, tracks, events));
            tracks.Clear();
            events.Clear();

            Assert.That(snapshot.Contacts, Is.Empty);
            Assert.That(snapshot.Areas, Is.Empty);
            Assert.That(snapshot.Threats.Count, Is.EqualTo(3));
            Assert.That(snapshot.TryGetThreat(current.TrackId, out var observed), Is.True);
            Assert.That(observed.Location.Point, Is.EqualTo(point));
            Assert.That(observed.Location.Area, Is.Null);
            Assert.That(observed.Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));
            Assert.That(observed.Source, Is.EqualTo(BattleIntelCombatSource.Visual));
            Assert.That(snapshot.TryGetThreat(lastKnown.TrackId, out var stale), Is.True);
            Assert.That(stale.Location.Point, Is.Null);
            Assert.That(stale.Location.Area, Is.EqualTo(area));
            Assert.That(stale.Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(snapshot.TryGetThreat(unknown.TrackId, out var noLocation), Is.True);
            Assert.That(noLocation.Location.Point, Is.Null);
            Assert.That(noLocation.Location.Area, Is.Null);

            Assert.That(snapshot.CombatEvents.Select(e => e.EventId), Is.EqualTo(new[] { oldReport.EventId, report.EventId }));
            Assert.That(snapshot.TryGetCombatEvent(report.EventId, out var latest), Is.True);
            Assert.That(latest.Kind, Is.EqualTo(BattleIntelCombatEventKind.ImpactObserved));
            Assert.That(latest.Location.Area, Is.EqualTo(area));
            Assert.That(latest.Location.Point, Is.Null);
            Assert.That(latest.ObservedAtReferencePhase, Is.True);
            Assert.That(latest.OccurredTurnNumber, Is.EqualTo(1));
            Assert.That(latest.OccurredActionPhase, Is.EqualTo(2));
            Assert.That(snapshot.CombatEvents[0].ObservedAtReferencePhase, Is.False);
            Assert.That(snapshot.CombatEvents[0].OccurredTurnNumber, Is.Null);
            Assert.That(snapshot.CombatEvents[0].OccurredActionPhase, Is.Null);
            Assert.Throws<NotSupportedException>(() => ((IList<ObservedBattleThreatState>)snapshot.Threats).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<ObservedBattleCombatEventState>)snapshot.CombatEvents).Clear());
        }

        [Test]
        public void RefreshRetainsObservationIdentityWithoutUpdatingOldSnapshotsOrInventingTermination()
        {
            Guid side = Guid.NewGuid();
            Guid trackId = Guid.NewGuid();
            Guid eventId = Guid.NewGuid();
            var firstPoint = new BattlePosition(10m, 2m);
            var nextPoint = new BattlePosition(40m, 2m);
            var track = new BattleIntelThreatObservation(trackId, BattleIntelCombatLocation.AtPoint(firstPoint), 1, 1);
            var report = new BattleIntelCombatEventObservation(eventId, BattleIntelCombatEventKind.LaunchObserved,
                BattleIntelCombatLocation.Unknown, 1, 1);
            var initial = BattleIntelPresentationState.Capture(side, Intel(side, 1, 1, new[] { track }, new[] { report }));
            var delayed = BattleIntelPresentationState.Capture(side, Intel(side, 1, 2, new[] { track }, new[] { report }));
            var renewedTrack = new BattleIntelThreatObservation(trackId, BattleIntelCombatLocation.AtPoint(nextPoint), 1, 2);
            var renewed = BattleIntelPresentationState.Capture(side, Intel(side, 1, 2, new[] { renewedTrack }, new[] { report }));
            var empty = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, Array.Empty<BattleIntelContact>()));

            Assert.That(initial.Threats[0].Location.Point, Is.EqualTo(firstPoint));
            Assert.That(delayed.Threats[0].Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(delayed.Threats[0].Location.Point, Is.EqualTo(firstPoint));
            Assert.That(renewed.Threats[0].TrackId, Is.EqualTo(trackId));
            Assert.That(renewed.Threats[0].Location.Point, Is.EqualTo(nextPoint));
            Assert.That(renewed.CombatEvents.Single().EventId, Is.EqualTo(eventId));
            Assert.That(renewed.CombatEvents.Single().ObservedAtReferencePhase, Is.False);
            Assert.That(empty.Threats, Is.Empty);
            Assert.That(empty.CombatEvents, Is.Empty);
            Assert.That(empty.TryGetThreat(trackId, out _), Is.False);
            Assert.That(empty.TryGetCombatEvent(eventId, out _), Is.False);
        }

        [Test]
        public void CrossSideCaptureIsRejectedAndNoObservationIsNotAnEmptyBattle()
        {
            Guid side = Guid.NewGuid();
            Guid otherSide = Guid.NewGuid();
            var threat = new BattleIntelThreatObservation(Guid.NewGuid(), BattleIntelCombatLocation.Unknown, 1, 1);
            var report = new BattleIntelCombatEventObservation(Guid.NewGuid(), BattleIntelCombatEventKind.ImpactObserved,
                BattleIntelCombatLocation.Unknown, 1, 1);
            var disclosed = Intel(side, 1, 1, new[] { threat }, new[] { report });
            Assert.Throws<ArgumentException>(() => BattleIntelPresentationState.Capture(otherSide, disclosed));
            var other = BattleIntelPresentationState.Capture(otherSide,
                new BattleIntelSnapshot(otherSide, 1, 1, Array.Empty<BattleIntelContact>()));
            Assert.That(other.TryGetThreat(threat.TrackId, out var missingTrack), Is.False);
            Assert.That(missingTrack, Is.Null);
            Assert.That(other.TryGetCombatEvent(report.EventId, out var missingReport), Is.False);
            Assert.That(missingReport, Is.Null);
        }

        [Test]
        public void DifferentHiddenWorldsWithTheSameDisclosuresYieldTheSamePlayerInformation()
        {
            Guid side = Guid.NewGuid();
            Guid foreign = Guid.NewGuid();
            Guid hiddenId = Guid.NewGuid();
            var geometry = new BattleGeometry(20m, 10m, BattleFacing.Left);
            var firstWorld = new BattleSpace(new[] {
                new BattleParticipant(hiddenId, foreign, "Hidden", new BattlePosition(100m, 0m), geometry) });
            var secondWorld = new BattleSpace(new[] {
                new BattleParticipant(hiddenId, foreign, "Hidden", new BattlePosition(300m, 0m), geometry),
                new BattleParticipant(Guid.NewGuid(), foreign, "Hidden reinforcement", new BattlePosition(500m, 0m), geometry) });
            var local = BattleAimTarget.AtParticipant(hiddenId, new BattlePosition(5m, 2m));
            var actual1 = local.Resolve(firstWorld);
            var actual2 = local.Resolve(secondWorld);
            Assert.That(actual1.IsSuccess && actual2.IsSuccess, Is.True);
            Assert.That(actual1.BattlePoint, Is.Not.EqualTo(actual2.BattlePoint));

            var area = new BattleBounds(new BattlePosition(30m, 0m), new BattlePosition(80m, 6m));
            var track = new BattleIntelThreatObservation(Guid.NewGuid(), BattleIntelCombatLocation.InArea(area),
                1, 1, BattleIntelCombatSource.Acoustic);
            var report = new BattleIntelCombatEventObservation(Guid.NewGuid(), BattleIntelCombatEventKind.DetonationObserved,
                BattleIntelCombatLocation.Unknown, 1, 1);
            // Capture accepts only the disclosed input, never either world.
            var first = BattleIntelPresentationState.Capture(side, Intel(side, 1, 1, new[] { track }, new[] { report }));
            var second = BattleIntelPresentationState.Capture(side, Intel(side, 1, 1, new[] { track }, new[] { report }));
            Assert.That(first.Contacts, Is.Empty);
            Assert.That(second.Contacts, Is.Empty);
            Assert.That(first.Threats.Single().TrackId, Is.EqualTo(second.Threats.Single().TrackId));
            Assert.That(first.Threats.Single().Location.Area, Is.EqualTo(second.Threats.Single().Location.Area));
            Assert.That(first.Threats.Single().Location.Point, Is.Null);
            Assert.That(second.Threats.Single().Location.Point, Is.Null);
            Assert.That(first.CombatEvents.Single().EventId, Is.EqualTo(second.CombatEvents.Single().EventId));
            Assert.That(first.CombatEvents.Single().Kind, Is.EqualTo(second.CombatEvents.Single().Kind));
            Assert.That(first.CombatEvents.Single().Location.Point, Is.Null);
            Assert.That(second.CombatEvents.Single().Location.Point, Is.Null);
            Assert.That(first.EstimateAim(local).Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(second.EstimateAim(local).Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(first.EstimateAim(local).HasCoordinates, Is.False);
            Assert.That(second.EstimateAim(local).HasCoordinates, Is.False);
        }

        private static BattleIntelSnapshot Intel(Guid side, int turn, int phase,
            IEnumerable<BattleIntelThreatObservation> threats, IEnumerable<BattleIntelCombatEventObservation> reports) =>
            new BattleIntelSnapshot(side, turn, phase, Array.Empty<BattleIntelContact>(),
                Array.Empty<BattleIntelAreaObservation>(), threats, reports);
    }
}
