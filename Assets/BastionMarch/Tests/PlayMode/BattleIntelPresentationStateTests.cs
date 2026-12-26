using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BattleIntelPresentationStateTests
    {
        [Test]
        public void CapturePreservesDisclosedContactGeometryAndObservationAge()
        {
            Guid side = Guid.NewGuid();
            var current = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(70m, 4m), 3, 2,
                new BattleGeometry(30m, 12m, BattleFacing.Left));
            var previousPhase = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(130m, 3m), 3, 1);
            var previousTurn = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(150m, 2m), 2, 2,
                new BattleGeometry(20m, 8m, BattleFacing.Right));
            var inputs = new List<BattleIntelContact> { previousPhase, current, previousTurn };
            var intel = new BattleIntelSnapshot(side, 3, 2, inputs);
            var snapshot = BattleIntelPresentationState.Capture(side, intel);
            inputs.Clear();

            Assert.That(snapshot.ViewingSideId, Is.EqualTo(side));
            Assert.That(snapshot.ReferenceTurnNumber, Is.EqualTo(3));
            Assert.That(snapshot.ReferenceActionPhase, Is.EqualTo(2));
            Assert.That(snapshot.Contacts.Select(c => c.ParticipantId),
                Is.EqualTo(new[] { current.ParticipantId, previousPhase.ParticipantId, previousTurn.ParticipantId }
                    .OrderBy(id => id).ToArray()));

            Assert.That(snapshot.TryGetContact(current.ParticipantId, out var observed), Is.True);
            Assert.That(observed.ObservedPosition, Is.EqualTo(current.ObservedPosition));
            Assert.That(observed.HasObservedGeometry, Is.True);
            Assert.That(observed.ObservedWidth, Is.EqualTo(30m));
            Assert.That(observed.ObservedHeight, Is.EqualTo(12m));
            Assert.That(observed.ObservedFacing, Is.EqualTo(BattleFacing.Left));
            Assert.That(observed.ObservedTurnNumber, Is.EqualTo(3));
            Assert.That(observed.ObservedActionPhase, Is.EqualTo(2));
            Assert.That(observed.Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));

            Assert.That(snapshot.TryGetContact(previousPhase.ParticipantId, out var noGeometry), Is.True);
            Assert.That(noGeometry.Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(noGeometry.ObservedPosition, Is.EqualTo(previousPhase.ObservedPosition));
            Assert.That(noGeometry.HasObservedGeometry, Is.False);
            Assert.That(noGeometry.ObservedWidth, Is.Null);
            Assert.That(noGeometry.ObservedHeight, Is.Null);
            Assert.That(noGeometry.ObservedFacing, Is.Null);

            Assert.That(snapshot.TryGetContact(previousTurn.ParticipantId, out var older), Is.True);
            Assert.That(older.Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(older.ObservedPosition, Is.EqualTo(previousTurn.ObservedPosition));
            Assert.That(older.ObservedFacing, Is.EqualTo(BattleFacing.Right));
            Assert.That(older.ObservedTurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void UnknownContactsAreNotSynthesizedAndOtherSidesAreRejected()
        {
            Guid side = Guid.NewGuid();
            Guid undisclosed = Guid.NewGuid();
            var intel = new BattleIntelSnapshot(side, 1, 1, Array.Empty<BattleIntelContact>());
            var snapshot = BattleIntelPresentationState.Capture(side, intel);

            Assert.That(snapshot.Contacts, Is.Empty);
            Assert.That(snapshot.TryGetContact(undisclosed, out var missing), Is.False);
            Assert.That(missing, Is.Null);
            var estimate = snapshot.EstimateAim(BattleAimTarget.AtParticipant(undisclosed, new BattlePosition(1m, 1m)));
            Assert.That(estimate.Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(estimate.Observation, Is.Null);
            Assert.That(estimate.HasCoordinates, Is.False);
            Assert.That(estimate.BattlePoint, Is.Null);
            Assert.That(estimate.BattleArea, Is.Null);

            Assert.Throws<ArgumentException>(() => BattleIntelPresentationState.Capture(Guid.NewGuid(), intel));
            Assert.Throws<ArgumentException>(() => BattleIntelPresentationState.Capture(Guid.Empty, intel));
            Assert.Throws<ArgumentNullException>(() => BattleIntelPresentationState.Capture(side, null));
            Assert.Throws<ArgumentNullException>(() => snapshot.EstimateAim(null));
        }

        [Test]
        public void EstimateUsesOnlyObservedPositionAndFacingAndDoesNotAdvanceOldSnapshots()
        {
            Guid side = Guid.NewGuid();
            Guid participant = Guid.NewGuid();
            var observation = new BattleIntelContact(participant, new BattlePosition(100m, 5m), 1, 1,
                new BattleGeometry(20m, 10m, BattleFacing.Left));
            var current = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 1, new[] { observation }));
            var delayed = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, new[] { observation }));

            var target = BattleAimTarget.AtParticipant(participant, new BattlePosition(18m, 3m));
            var firstEstimate = current.EstimateAim(target);
            var oldEstimate = delayed.EstimateAim(target);

            Assert.That(firstEstimate.Status, Is.EqualTo(BattleIntelAimStatus.CurrentObservation));
            Assert.That(oldEstimate.Status, Is.EqualTo(BattleIntelAimStatus.LastKnownObservation));
            Assert.That(firstEstimate.HasCoordinates, Is.True);
            Assert.That(oldEstimate.HasCoordinates, Is.True);
            Assert.That(firstEstimate.BattlePoint, Is.EqualTo(new BattlePosition(92m, 8m)));
            Assert.That(oldEstimate.BattlePoint, Is.EqualTo(firstEstimate.BattlePoint));
            Assert.That(oldEstimate.BattleArea, Is.Null);
            Assert.That(oldEstimate.ReferenceTurnNumber, Is.EqualTo(1));
            Assert.That(oldEstimate.ReferenceActionPhase, Is.EqualTo(2));
            Assert.That(oldEstimate.Observation, Is.SameAs(delayed.Contacts.Single()));

            var renewed = BattleIntelPresentationState.Capture(side, new BattleIntelSnapshot(side, 1, 2,
                new[] { new BattleIntelContact(participant, new BattlePosition(120m, 5m), 1, 2,
                    new BattleGeometry(20m, 10m, BattleFacing.Right)) }));
            Assert.That(renewed.EstimateAim(target).BattlePoint, Is.EqualTo(new BattlePosition(128m, 8m)));
            Assert.That(renewed.Contacts.Single().Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));
            Assert.That(current.Contacts.Single().Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));
            Assert.That(delayed.Contacts.Single().Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(delayed.EstimateAim(target).BattlePoint, Is.EqualTo(new BattlePosition(92m, 8m)));
        }

        [Test]
        public void InvalidLocalEstimatesDoNotInventCoordinatesOrGeometry()
        {
            Guid side = Guid.NewGuid();
            var noGeometry = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(100m, 0m), 1, 1);
            var known = new BattleIntelContact(Guid.NewGuid(), new BattlePosition(decimal.MaxValue, 0m), 1, 1,
                new BattleGeometry(20m, 8m, BattleFacing.Right));
            var snapshot = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 1, new[] { known, noGeometry }));

            void AssertRejected(Guid participantId, BattlePosition point, BattleIntelAimStatus status)
            {
                var estimate = snapshot.EstimateAim(BattleAimTarget.AtParticipant(participantId, point));
                Assert.That(estimate.Status, Is.EqualTo(status));
                Assert.That(estimate.HasCoordinates, Is.False);
                Assert.That(estimate.BattlePoint, Is.Null);
                Assert.That(estimate.BattleArea, Is.Null);
                Assert.That(estimate.Observation.ParticipantId, Is.EqualTo(participantId));
            }

            AssertRejected(noGeometry.ParticipantId, new BattlePosition(2m, 2m), BattleIntelAimStatus.GeometryUnknown);
            AssertRejected(known.ParticipantId, new BattlePosition(21m, 2m), BattleIntelAimStatus.PointOutsideKnownEnvelope);
            AssertRejected(known.ParticipantId, new BattlePosition(20m, 2m), BattleIntelAimStatus.CoordinateOverflow);
        }

        [Test]
        public void WorldPointAndAreaAreIntentionsAndNeverCreateObservedContacts()
        {
            Guid side = Guid.NewGuid();
            var snapshot = BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 4, 1, Array.Empty<BattleIntelContact>()));
            var point = new BattlePosition(40m, 3m);
            var area = new BattleBounds(new BattlePosition(20m, 0m), new BattlePosition(60m, 6m));

            var atPoint = snapshot.EstimateAim(BattleAimTarget.AtWorldPoint(point));
            Assert.That(atPoint.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(atPoint.HasCoordinates, Is.True);
            Assert.That(atPoint.BattlePoint, Is.EqualTo(point));
            Assert.That(atPoint.BattleArea, Is.Null);
            Assert.That(atPoint.Observation, Is.Null);

            var atArea = snapshot.EstimateAim(BattleAimTarget.AtWorldArea(area));
            Assert.That(atArea.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(atArea.HasCoordinates, Is.True);
            Assert.That(atArea.BattlePoint, Is.Null);
            Assert.That(atArea.BattleArea.Value.Min, Is.EqualTo(area.Min));
            Assert.That(atArea.BattleArea.Value.Max, Is.EqualTo(area.Max));
            Assert.That(atArea.Observation, Is.Null);
            Assert.That(snapshot.Contacts, Is.Empty);
        }
    }
}
