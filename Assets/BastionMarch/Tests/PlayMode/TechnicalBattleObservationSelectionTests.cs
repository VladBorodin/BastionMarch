using System;
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleObservationSelectionTests
    {
        private static BattleSceneCoordinateProjection Projection() =>
            new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);

        private static BattleIntelContact Contact(Guid id, decimal x = 40m) =>
            new BattleIntelContact(id, new BattlePosition(x, 0m), 1, 1,
                new BattleGeometry(12m, 6m, BattleFacing.Left));

        private static BattleIntelAreaObservation Area(Guid id, decimal left = 20m, decimal right = 60m) =>
            new BattleIntelAreaObservation(id,
                new BattleBounds(new BattlePosition(left, 0m), new BattlePosition(right, 10m)),
                1, 1, BattleIntelAreaSource.Reconnaissance);

        private static BattleIntelPresentationState Intel(Guid side, BattleIntelContact[] contacts,
            params BattleIntelAreaObservation[] areas) =>
            BattleIntelPresentationState.Capture(side, new BattleIntelSnapshot(side, 1, 1, contacts, areas));

        [Test]
        public void MixedFixtureCyclesDisclosedContactContactAreaWithoutAdvancingBattle()
        {
            var scenario = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase,
                TechnicalBattleIntelMode.MixedObservations);
            var state = scenario.Capture();
            Assert.That(state.Intel.Contacts.Count, Is.EqualTo(2));
            Assert.That(state.Intel.Areas.Count, Is.EqualTo(1));
            Assert.That(state.Intel.Structures.Count, Is.EqualTo(1));
            Assert.That(state.Owned.Bastions.Count, Is.EqualTo(1));
            Assert.That(state.Owned.ExternalRoster.Participants.Count, Is.EqualTo(1));
            var selection = new TechnicalBattleObservationSelection();
            selection.Reconcile(state.Intel, Projection());
            Assert.That(selection.Available.Count, Is.EqualTo(3));
            Assert.That(selection.Available[0].IsArea, Is.False);
            Assert.That(selection.Available[1].IsArea, Is.False);
            Assert.That(selection.Available[2].IsArea, Is.True);

            var first = selection.Selected.Value;
            Assert.That(selection.TryCycle(1), Is.True);
            Assert.That(selection.Selected.Value.ObservationId, Is.Not.EqualTo(first.ObservationId));
            Assert.That(selection.Selected.Value.IsArea, Is.False);
            Assert.That(selection.TryCycle(1), Is.True);
            Assert.That(selection.Selected.Value.IsArea, Is.True);
            Assert.That(selection.Selected.Value.ObservationId, Is.EqualTo(state.Intel.Areas.Single().AreaId));
            Assert.That(selection.TryCycle(1), Is.True);
            Assert.That(TechnicalBattleCameraFrame.SameObservation(first, selection.Selected.Value), Is.True);
            Assert.That(selection.TryCycle(-1), Is.True);
            Assert.That(selection.Selected.Value.IsArea, Is.True);

            var refresh = scenario.Capture();
            Assert.That(refresh.Owned.Phase.TurnNumber, Is.EqualTo(state.Owned.Phase.TurnNumber));
            Assert.That(refresh.Owned.Phase.Stage, Is.EqualTo(state.Owned.Phase.Stage));
            Assert.That(refresh.Owned.Bastions.Single().ParticipantId,
                Is.EqualTo(state.Owned.Bastions.Single().ParticipantId));
            Assert.That(refresh.Intel.Contacts.Select(item => item.ParticipantId),
                Is.EqualTo(state.Intel.Contacts.Select(item => item.ParticipantId)));
            Assert.That(refresh.Intel.ReferenceActionPhase, Is.EqualTo(state.Intel.ReferenceActionPhase));
        }

        [Test]
        public void ExplicitSelectionDistinguishesContactAndAreaWithSameRawIdAndRejectsAbsentKeys()
        {
            Guid side = Guid.NewGuid(), shared = Guid.NewGuid(), pointOnly = Guid.NewGuid();
            var intel = Intel(side, new[] { Contact(shared),
                new BattleIntelContact(pointOnly, new BattlePosition(70m, 0m), 1, 1) }, Area(shared));
            var selection = new TechnicalBattleObservationSelection();
            selection.Reconcile(intel, Projection());
            Assert.That(selection.Available.Count, Is.EqualTo(2));
            Assert.That(selection.Selected.Value.IsArea, Is.False);
            Assert.That(selection.TrySelect(shared, true), Is.True);
            Assert.That(selection.Selected.Value.IsArea, Is.True);
            Assert.That(selection.TrySelect(pointOnly, false), Is.False);
            Assert.That(selection.TrySelect(Guid.NewGuid(), true), Is.False);
            Assert.That(selection.Selected.Value.IsArea, Is.True);
            Assert.That(selection.TrySelect(shared, false), Is.True);
            Assert.That(selection.Selected.Value.IsArea, Is.False);
            Assert.That(selection.TryCycle(0), Is.False);
        }

        [Test]
        public void InspectOnlyWithinSelectedAreaAndNeverPromoteItToContact()
        {
            Guid side = Guid.NewGuid(), contact = Guid.NewGuid(), area = Guid.NewGuid();
            var selection = new TechnicalBattleObservationSelection();
            var intel = Intel(side, new[] { Contact(contact) }, Area(area));
            selection.Reconcile(intel, Projection());
            var point = new BattlePosition(30m, 4m);
            Assert.That(selection.TryInspectArea(point), Is.False);
            Assert.That(selection.TrySelect(area, true), Is.True);
            Assert.That(selection.TryInspectArea(point), Is.True);
            Assert.That(selection.InspectedAreaPoint, Is.EqualTo(point));
            Assert.That(selection.TryInspectArea(new BattlePosition(61m, 4m)), Is.False);
            Assert.That(selection.InspectedAreaPoint, Is.EqualTo(point));
            Assert.That(selection.TryInspectArea(new BattlePosition(20m, 0m)), Is.True);
            Assert.That(intel.TryGetContact(area, out _), Is.False);
            Assert.That(intel.Structures, Is.Empty);

            // Selecting the same observation is idempotent.
            Assert.That(selection.TrySelect(area, true), Is.True);
            Assert.That(selection.InspectedAreaPoint, Is.EqualTo(new BattlePosition(20m, 0m)));
            selection.ClearInspection();
            Assert.That(selection.InspectedAreaPoint, Is.Null);
            Assert.That(selection.TryInspectArea(point), Is.True);
            Assert.That(selection.TrySelect(contact, false), Is.True);
            Assert.That(selection.InspectedAreaPoint, Is.Null);
        }

        [Test]
        public void ReconcileUsesNewBoundsRetiresLostGeometryAndNeverKeepsAnOldInspection()
        {
            Guid side = Guid.NewGuid(), contact = Guid.NewGuid(), area = Guid.NewGuid();
            var selection = new TechnicalBattleObservationSelection();
            var projection = Projection();
            selection.Reconcile(Intel(side, new[] { Contact(contact) }, Area(area)), projection);
            Assert.That(selection.TrySelect(area, true), Is.True);
            var point = new BattlePosition(40m, 4m);
            Assert.That(selection.TryInspectArea(point), Is.True);
            // Same identity and bounds preserve the temporary point even
            // when the unrelated contact has moved.
            selection.Reconcile(Intel(side, new[] { Contact(contact, 55m) }, Area(area)), projection);
            Assert.That(selection.Selected.Value.IsArea, Is.True);
            Assert.That(selection.InspectedAreaPoint, Is.EqualTo(point));

            selection.Reconcile(Intel(side, new[] { Contact(contact, 55m) }, Area(area, 30m, 70m)), projection);
            Assert.That(selection.Selected.Value.IsArea, Is.True);
            Assert.That(selection.InspectedAreaPoint, Is.Null);
            Assert.That(selection.TryInspectArea(point), Is.True);
            selection.Reconcile(Intel(side, new[] { Contact(contact, 55m) }), projection);
            Assert.That(selection.Selected.Value.IsArea, Is.False);
            Assert.That(selection.Selected.Value.Bounds.Min.X, Is.EqualTo(49m));
            Assert.That(selection.InspectedAreaPoint, Is.Null);
            selection.Reconcile(Intel(side, new[] { new BattleIntelContact(contact, default, 1, 1) }), projection);
            Assert.That(selection.Available, Is.Empty);
            Assert.That(selection.Selected, Is.Null);
            Assert.That(selection.TryCycle(1), Is.False);
        }

        [Test]
        public void DifferentObserverDoesNotInheritSelectionEvenIfRawIdsCoincide()
        {
            Guid side = Guid.NewGuid(), contact = Guid.NewGuid(), area = Guid.NewGuid();
            var selection = new TechnicalBattleObservationSelection();
            selection.Reconcile(Intel(side, new[] { Contact(contact) }, Area(area)), Projection());
            Assert.That(selection.TrySelect(area, true), Is.True);
            Assert.That(selection.TryInspectArea(new BattlePosition(30m, 3m)), Is.True);
            selection.Reconcile(Intel(Guid.NewGuid(), new[] { Contact(contact) }, Area(area)), Projection());
            Assert.That(selection.Selected.Value.ObservationId, Is.EqualTo(contact));
            Assert.That(selection.Selected.Value.IsArea, Is.False);
            Assert.That(selection.InspectedAreaPoint, Is.Null);
            Assert.That(selection.TryCycle(-1), Is.True);
            Assert.That(selection.Selected.Value.IsArea, Is.True);
        }

        [Test]
        public void UnprojectableObservationsRemainInIntelButAreNotSelectable()
        {
            Guid side = Guid.NewGuid(), area = Guid.NewGuid(), unknown = Guid.NewGuid();
            // The tiny difference near decimal.MaxValue is lost in Unity float coordinates.
            var impossible = new BattleIntelAreaObservation(area,
                new BattleBounds(new BattlePosition(decimal.MaxValue - 1m, 0m),
                    new BattlePosition(decimal.MaxValue, 1m)), 1, 1);
            var intel = Intel(side, new[] { new BattleIntelContact(unknown, default, 1, 1) }, impossible);
            var selection = new TechnicalBattleObservationSelection();
            selection.Reconcile(intel, Projection());
            Assert.That(selection.Available, Is.Empty);
            Assert.That(selection.Selected, Is.Null);
            Assert.That(selection.TrySelect(area, true), Is.False);
            Assert.That(intel.TryGetArea(area, out _), Is.True);
            Assert.That(intel.TryGetContact(unknown, out _), Is.True);
        }

        [UnityTest]
        public IEnumerator SwitchingFromStructureToAreaRetiresCutawayAndScreenPointUsesRightCamera()
        {
            var root = new GameObject("Observation switch test");
            TechnicalBattleCameraRig rig = null;
            try
            {
                var cameraObject = new GameObject("Own camera");
                cameraObject.transform.SetParent(root.transform, false);
                var camera = cameraObject.AddComponent<UnityCamera>();
                rig = new TechnicalBattleCameraRig(camera, root.transform);
                var structureObject = new GameObject("Observed cutaway");
                structureObject.transform.SetParent(root.transform, false);
                var view = structureObject.AddComponent<ObservedBattleStructureView>();
                var state = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase,
                    TechnicalBattleIntelMode.MixedObservations).Capture();
                var projection = Projection();
                var selection = new TechnicalBattleObservationSelection();
                selection.Reconcile(state.Intel, projection);
                var report = state.Intel.Structures.Single();
                Assert.That(selection.TrySelect(report.ParticipantId, false), Is.True);
                view.Render(state.Intel, projection, selection.Selected.Value.ObservationId);
                Assert.That(view.Regions, Is.Not.Empty);
                var original = view.GetComponentsInChildren<LineRenderer>();
                Assert.That(original.Length, Is.GreaterThan(0));

                var ownBounds = new BattleBounds(new BattlePosition(-60m, 0m), new BattlePosition(-30m, 12m));
                Assert.That(TechnicalBattleCameraFrame.TryCreate(ownBounds, projection, out var ownFrame), Is.True);
                Assert.That(TechnicalBattleCameraFrame.TryCreate(selection.Selected.Value.Bounds, projection, out var frame), Is.True);
                var ownId = state.Owned.Bastions.Single().ParticipantId;
                rig.Configure(true, ownId, ownFrame, selection.Selected, frame, 1f);
                yield return null;
                rig.Refresh();
                Assert.That(rig.TryZoomAt(camera.pixelRect.center, 0.8f), Is.True);
                Assert.That(rig.TryZoomAt(rig.TargetCamera.pixelRect.center, 0.5f), Is.True);

                Assert.That(selection.TrySelect(state.Intel.Areas.Single().AreaId, true), Is.True);
                view.Clear();
                Assert.That(view.Regions, Is.Empty);
                Assert.That(original.All(line => !line.enabled), Is.True);
                Assert.That(TechnicalBattleCameraFrame.TryCreate(selection.Selected.Value.Bounds, projection, out frame), Is.True);
                rig.Configure(true, ownId, ownFrame, selection.Selected, frame, 1f);
                Assert.That(rig.OwnZoom, Is.EqualTo(0.8f));
                Assert.That(rig.TargetZoom, Is.EqualTo(1f));

                var sample = new BattlePosition(40m, 5m);
                Assert.That(projection.TryBattleToScreen(rig.TargetCamera, sample, out var screen), Is.True);
                Assert.That(projection.TryScreenToBattle(rig.TargetCamera, screen, out var clicked), Is.True);
                Assert.That(selection.TryInspectArea(clicked), Is.True);
                Assert.That((float)selection.InspectedAreaPoint.Value.X, Is.EqualTo(40f).Within(0.01f));
                Assert.That((float)selection.InspectedAreaPoint.Value.Y, Is.EqualTo(5f).Within(0.01f));
                Assert.That(projection.TryScreenToBattle(rig.TargetCamera, camera.pixelRect.center, out _), Is.False);

                yield return null;
                Assert.That(view.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                rig?.Dispose();
                Object.Destroy(root);
            }
        }
    }
}
