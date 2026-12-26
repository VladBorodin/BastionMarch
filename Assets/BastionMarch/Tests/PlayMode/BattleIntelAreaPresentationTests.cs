using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BattleIntelAreaPresentationTests
    {
        [Test]
        public void CapturePreservesBoundsSourceAndAgeForIndependentAreas()
        {
            Guid side = Guid.NewGuid();
            var current = Area(Guid.NewGuid(), 3, 2, BattleIntelAreaSource.Acoustic);
            var previousPhase = Area(Guid.NewGuid(), 3, 1, BattleIntelAreaSource.Reconnaissance);
            var previousTurn = Area(Guid.NewGuid(), 2, 2, BattleIntelAreaSource.Unspecified);
            var inputs = new List<BattleIntelAreaObservation> { previousPhase, current, previousTurn };
            var contact = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(100m, 0m), 3, 2);
            var snapshot = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 3, 2, new[] { contact }, inputs));
            inputs.Clear();

            Assert.That(snapshot.Contacts.Count, Is.EqualTo(1));
            Assert.That(snapshot.Contacts[0].ParticipantId, Is.EqualTo(contact.ParticipantId));
            Assert.That(snapshot.Areas.Select(a => a.AreaId), Is.EqualTo(
                new[] { current.AreaId, previousPhase.AreaId, previousTurn.AreaId }.OrderBy(id => id).ToArray()));
            Assert.That(snapshot.TryGetArea(current.AreaId, out var observed), Is.True);
            Assert.That(observed.Bounds.Min, Is.EqualTo(current.Bounds.Min));
            Assert.That(observed.Bounds.Max, Is.EqualTo(current.Bounds.Max));
            Assert.That(observed.Source, Is.EqualTo(BattleIntelAreaSource.Acoustic));
            Assert.That(observed.ObservedTurnNumber, Is.EqualTo(3));
            Assert.That(observed.ObservedActionPhase, Is.EqualTo(2));
            Assert.That(observed.Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));

            Assert.That(snapshot.TryGetArea(previousPhase.AreaId, out var stale), Is.True);
            Assert.That(stale.Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(stale.Source, Is.EqualTo(BattleIntelAreaSource.Reconnaissance));
            Assert.That(snapshot.TryGetArea(previousTurn.AreaId, out var older), Is.True);
            Assert.That(older.Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(older.Source, Is.EqualTo(BattleIntelAreaSource.Unspecified));
            Assert.Throws<NotSupportedException>(() => ((IList<ObservedBattleAreaState>)snapshot.Areas).Clear());
        }

        [Test]
        public void AreaOnlyIntelDoesNotExposeAContactAndDoesNotConvertIntentToObservation()
        {
            Guid side = Guid.NewGuid();
            var area = Area(Guid.NewGuid(), 1, 1, BattleIntelAreaSource.Acoustic);
            var snapshot = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 1, Array.Empty<BattleIntelContact>(), new[] { area }));

            Assert.That(snapshot.Contacts, Is.Empty);
            Assert.That(snapshot.Areas.Count, Is.EqualTo(1));
            Assert.That(snapshot.TryGetContact(area.AreaId, out var missing), Is.False);
            Assert.That(missing, Is.Null);

            var unknown = snapshot.EstimateAim(BattleAimTarget.AtParticipant(area.AreaId, new BattlePosition(1m, 1m)));
            Assert.That(unknown.Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(unknown.HasCoordinates, Is.False);
            Assert.That(unknown.Observation, Is.Null);

            // Selecting a world area is still an intention, even when it
            // exactly matches one of the observed suspected regions.
            var world = snapshot.EstimateAim(BattleAimTarget.AtWorldArea(area.Bounds));
            Assert.That(world.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(world.BattleArea, Is.EqualTo(area.Bounds));
            Assert.That(world.BattlePoint, Is.Null);
            Assert.That(world.Observation, Is.Null);
            Assert.That(snapshot.Areas.Count, Is.EqualTo(1));
            Assert.That(snapshot.Contacts, Is.Empty);
        }

        [Test]
        public void ObservationBelongsToOneSideAndUnknownAreaIsNotAnEmptyBattle()
        {
            Guid side = Guid.NewGuid();
            Guid other = Guid.NewGuid();
            var area = Area(Guid.NewGuid(), 1, 1, BattleIntelAreaSource.Visual);
            var disclosed = new BattleIntelSnapshot(side, 1, 1, Array.Empty<BattleIntelContact>(), new[] { area });
            Assert.Throws<ArgumentException>(() => BattleIntelPresentationState.Capture(other, disclosed));

            var first = BattleIntelPresentationState.Capture(side, disclosed);
            var second = BattleIntelPresentationState.Capture(other,
                new BattleIntelSnapshot(other, 1, 1, Array.Empty<BattleIntelContact>()));

            Assert.That(first.TryGetArea(area.AreaId, out _), Is.True);
            Assert.That(second.Areas, Is.Empty);
            Assert.That(second.TryGetArea(area.AreaId, out var missing), Is.False);
            Assert.That(missing, Is.Null);
        }

        [Test]
        public void RetainedAndRevisedAreasNeverMutatePreviousPresentationSnapshots()
        {
            Guid side = Guid.NewGuid();
            Guid areaId = Guid.NewGuid();
            var old = Area(areaId, 1, 1, BattleIntelAreaSource.Acoustic);
            var initial = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 1, Array.Empty<BattleIntelContact>(), new[] { old }));
            var delayed = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, Array.Empty<BattleIntelContact>(), new[] { old }));

            var newerBounds = new BattleBounds(new BattlePosition(101m, 0m), new BattlePosition(109m, 5m));
            var refined = new BattleIntelAreaObservation(areaId, newerBounds, 1, 2, BattleIntelAreaSource.Combined);
            var renewed = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, Array.Empty<BattleIntelContact>(), new[] { refined }));

            Assert.That(initial.Areas[0].Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));
            Assert.That(delayed.Areas[0].Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(delayed.Areas[0].Bounds, Is.EqualTo(old.Bounds));
            Assert.That(renewed.Areas[0].Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));
            Assert.That(renewed.Areas[0].Bounds, Is.EqualTo(newerBounds));
            Assert.That(renewed.Areas[0].Source, Is.EqualTo(BattleIntelAreaSource.Combined));
            Assert.That(initial.Areas[0].Bounds, Is.EqualTo(old.Bounds));

            var withdrawn = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, Array.Empty<BattleIntelContact>()));
            Assert.That(withdrawn.TryGetArea(areaId, out _), Is.False);
            Assert.That(withdrawn.Contacts, Is.Empty);
            Assert.That(renewed.TryGetArea(areaId, out _), Is.True);
        }

        private static BattleIntelAreaObservation Area(Guid id, int turn, int phase, BattleIntelAreaSource source)
        {
            return new BattleIntelAreaObservation(id,
                new BattleBounds(new BattlePosition(70m, -5m), new BattlePosition(140m, 20m)), turn, phase, source);
        }
    }
}
