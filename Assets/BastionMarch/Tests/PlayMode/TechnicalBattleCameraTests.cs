using System;
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleCameraTests
    {
        private static BattleSceneCoordinateProjection Projection() =>
            new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);

        private static BattleIntelContact Contact(Guid id, decimal x, int phase = 1) =>
            new BattleIntelContact(id, new BattlePosition(x, 0m), 1, phase,
                new BattleGeometry(12m, 6m, BattleFacing.Left));

        private static TechnicalBattleIntelOutline[] Outlines(Guid side,
            BattleIntelContact[] contacts, params BattleIntelAreaObservation[] areas) =>
            TechnicalBattleSceneGeometry.GetIntelOutlines(BattleIntelPresentationState.Capture(side,
                new BattleIntelSnapshot(side, 1, 2, contacts, areas))).ToArray();

        [TestCase(800, 600)]
        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        [TestCase(3440, 1440)]
        [TestCase(720, 1280)]
        public void PaneFitKeepsDisclosedBoundsAtEverySupportedAspect(int width, int height)
        {
            float header = TechnicalBattleHud.HeaderFraction;
            float roster = TechnicalBattleHud.RosterFraction;
            var bounds = new[]
            {
                new BattleBounds(new BattlePosition(-60m, 0m), new BattlePosition(-30m, 12m)),
                new BattleBounds(new BattlePosition(25m, 0m), new BattlePosition(70m, 15m)),
                new BattleBounds(new BattlePosition(30m, 0m), new BattlePosition(35m, 18m))
            };
            var panes = new[]
            {
                new Rect(0f, 0f, 0.5f, 1f - header),
                new Rect(0.5f, 0f, 0.5f, 1f - header),
                new Rect(0f, roster, 0.5f, 1f - header - roster),
                new Rect(0f, 0f, 1f, 1f - header),
                new Rect(0f, roster, 1f, 1f - header - roster)
            };
            foreach (var bound in bounds)
            {
                Assert.That(TechnicalBattleCameraFrame.TryCreate(bound, Projection(), out var frame), Is.True);
                foreach (var pane in panes)
                {
                    float aspect = width * pane.width / (height * pane.height);
                    float fit = frame.GetOrthographicSize(aspect, 1f);
                    Assert.That(fit, Is.GreaterThan(frame.HalfSize.y));
                    Assert.That(fit * aspect, Is.GreaterThan(frame.HalfSize.x));
                    Assert.That(frame.GetOrthographicSize(aspect, 0.8f), Is.EqualTo(fit * 0.8f).Within(0.001f));
                    Assert.That(frame.GetOrthographicSize(aspect, 1.5f), Is.EqualTo(fit * 1.5f).Within(0.001f));
                }
            }
        }

        [Test]
        public void FrameSelectionUsesOnlyDrawableObservationsAndRetainsIdentityNotOldPosition()
        {
            Guid side = Guid.NewGuid(), target = Guid.NewGuid(), other = Guid.NewGuid();
            // The same Guid is legal in the independent area namespace.
            var area = new BattleIntelAreaObservation(target,
                new BattleBounds(new BattlePosition(20m, 0m), new BattlePosition(60m, 10m)), 1, 1);
            var pointOnly = new BattleIntelContact(other, new BattlePosition(300m, 0m), 1, 1);
            var options = Outlines(side, new[] { Contact(target, 40m), pointOnly }, area);
            var projection = Projection();
            Assert.That(TechnicalBattleCameraFrame.TryChooseObservedFrame(options, projection, null,
                out var selected, out var frame), Is.True);
            Assert.That(selected.ObservationId, Is.EqualTo(target));
            Assert.That(selected.IsArea, Is.False);
            Assert.That(frame.Center, Is.EqualTo(new Vector2(40f, 3f)));
            Assert.That(frame.HalfSize, Is.EqualTo(new Vector2(6f, 3f)));

            // A second drawable contact does not steal focus on refresh.
            var next = Outlines(side, new[] { Contact(other, 25m, 2), Contact(target, 55m, 2) }, area);
            Assert.That(TechnicalBattleCameraFrame.TryChooseObservedFrame(next, projection, selected,
                out selected, out frame), Is.True);
            Assert.That(selected.ObservationId, Is.EqualTo(target));
            Assert.That(frame.Center.x, Is.EqualTo(55f));

            var areaOnly = Outlines(side, new[] { pointOnly }, area);
            Assert.That(TechnicalBattleCameraFrame.TryChooseObservedFrame(areaOnly, projection, selected,
                out var fallback, out frame), Is.True);
            Assert.That(fallback.IsArea, Is.True);
            Assert.That(TechnicalBattleCameraFrame.SameObservation(selected, fallback), Is.False);
            Assert.That(frame.Center, Is.EqualTo(new Vector2(40f, 5f)));
            Assert.That(TechnicalBattleCameraFrame.TryChooseObservedFrame(Outlines(side, new[] { pointOnly }),
                projection, fallback, out _, out _), Is.False);
        }

        [TestCase(TechnicalBattleIntelMode.KnownContact, true, false)]
        [TestCase(TechnicalBattleIntelMode.KnownPartialStructure, true, false)]
        [TestCase(TechnicalBattleIntelMode.KnownFullStructure, true, false)]
        [TestCase(TechnicalBattleIntelMode.SuspectedArea, true, true)]
        [TestCase(TechnicalBattleIntelMode.Unobserved, false, false)]
        public void TechnicalScenarioFramesOnlyDisclosedGeometry(TechnicalBattleIntelMode mode,
            bool available, bool area)
        {
            var state = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase, mode).Capture();
            var outlines = TechnicalBattleSceneGeometry.GetIntelOutlines(state.Intel);
            Assert.That(TechnicalBattleCameraFrame.TryChooseObservedFrame(outlines, Projection(), null,
                out var focus, out var frame), Is.EqualTo(available));
            if (!available)
                return;
            Assert.That(focus.IsArea, Is.EqualTo(area));
            Assert.That(frame.Center, Is.EqualTo(area ? new Vector2(47.5f, 7.5f) : new Vector2(45f, 4f)));
        }

        [UnityTest]
        public IEnumerator SplitCamerasUseDistinctLayersAndIndependentZoomAndResetOnObservationLoss()
        {
            var root = new GameObject("Technical camera test");
            TechnicalBattleCameraRig rig = null;
            try
            {
                Transform Child(string name)
                {
                    var child = new GameObject(name).transform;
                    child.SetParent(root.transform, false);
                    return child;
                }

                var ownRoot = Child("Own");
                var ownRenderer = new GameObject("Own renderer").AddComponent<SpriteRenderer>();
                ownRenderer.transform.SetParent(ownRoot, false);
                var externalRoot = Child("Own external");
                var intelRoot = Child("Intel");
                var intelRenderer = new GameObject("Disclosed outline").AddComponent<LineRenderer>();
                intelRenderer.transform.SetParent(intelRoot, false);
                var camera = Child("Overview camera").gameObject.AddComponent<UnityCamera>();
                int originalMask = camera.cullingMask;
                rig = new TechnicalBattleCameraRig(camera, root.transform);
                var projection = Projection();
                var ownId = Guid.NewGuid();
                var ownBounds = new BattleBounds(new BattlePosition(-60m, 0m), new BattlePosition(-30m, 12m));
                Assert.That(TechnicalBattleCameraFrame.TryCreate(ownBounds, projection, out var ownFrame), Is.True);
                var contact = Contact(Guid.NewGuid(), 45m);
                Assert.That(TechnicalBattleCameraFrame.TryChooseObservedFrame(
                    Outlines(Guid.NewGuid(), new[] { contact }), projection, null, out var focus, out var targetFrame), Is.True);

                rig.SetPresentationLayers(ownRoot, externalRoot, intelRoot);
                rig.Configure(true, ownId, ownFrame, focus, targetFrame, 1f);
                yield return null;
                rig.Refresh();

                var target = rig.TargetCamera;
                Assert.That(target, Is.Not.Null);
                Assert.That(target.GetComponent<AudioListener>(), Is.Null);
                Assert.That(camera.rect, Is.EqualTo(new Rect(0f, 0f, 0.5f, 1f)));
                Assert.That(target.rect, Is.EqualTo(new Rect(0.5f, 0f, 0.5f, 1f)));
                Assert.That(camera.transform.position, Is.EqualTo(new Vector3(-45f, 6f, -100f)));
                Assert.That(target.transform.position, Is.EqualTo(new Vector3(45f, 3f, -100f)));

                int ownBit = 1 << LayerMask.NameToLayer(TechnicalBattleCameraRig.OwnLayerName);
                int intelBit = 1 << LayerMask.NameToLayer(TechnicalBattleCameraRig.IntelLayerName);
                Assert.That(1 << ownRenderer.gameObject.layer, Is.EqualTo(ownBit));
                Assert.That(1 << externalRoot.gameObject.layer, Is.EqualTo(ownBit));
                Assert.That(1 << intelRenderer.gameObject.layer, Is.EqualTo(intelBit));
                Assert.That(camera.cullingMask & ownBit, Is.EqualTo(ownBit));
                Assert.That(camera.cullingMask & intelBit, Is.Zero);
                Assert.That(target.cullingMask & ownBit, Is.Zero);
                Assert.That(target.cullingMask & intelBit, Is.EqualTo(intelBit));

                // Explicit camera projection remains in the same battle frame.
                Assert.That(projection.TryBattleToScreen(camera, ownBounds.Min, out _), Is.True);
                Assert.That(projection.TryBattleToScreen(camera, ownBounds.Max, out _), Is.True);
                Assert.That(projection.TryBattleToScreen(target, focus.Bounds.Min, out _), Is.True);
                Assert.That(projection.TryBattleToScreen(target, focus.Bounds.Max, out _), Is.True);
                var left = camera.pixelRect.center;
                var right = target.pixelRect.center;
                float ownSize = camera.orthographicSize, targetSize = target.orthographicSize;
                Assert.That(rig.TryZoomAt(left, 0.5f), Is.True);
                Assert.That(camera.orthographicSize, Is.EqualTo(ownSize * 0.5f).Within(0.001f));
                Assert.That(target.orthographicSize, Is.EqualTo(targetSize));
                Assert.That(rig.TryZoomAt(right, 1.5f), Is.True);
                Assert.That(camera.orthographicSize, Is.EqualTo(ownSize * 0.5f).Within(0.001f));
                Assert.That(target.orthographicSize, Is.EqualTo(targetSize * 1.5f).Within(0.001f));
                Assert.That(projection.TryScreenToBattle(camera, left, out var center), Is.True);
                Assert.That((float)center.X, Is.EqualTo(-45f).Within(0.01f));

                rig.Configure(true, ownId, ownFrame, focus, targetFrame, 1f);
                Assert.That(rig.OwnZoom, Is.EqualTo(0.5f));
                Assert.That(rig.TargetZoom, Is.EqualTo(1.5f));
                Assert.That(rig.TryResetAt(left), Is.True);
                Assert.That(rig.OwnZoom, Is.EqualTo(1f));
                Assert.That(rig.TargetZoom, Is.EqualTo(1.5f));
                rig.Configure(true, ownId, ownFrame, null, default, 1f);
                Assert.That(rig.TargetZoom, Is.EqualTo(1f));
                Assert.That(rig.HasTargetFrame, Is.False);
                Assert.That(target.transform.position, Is.EqualTo(new Vector3(0f, 0f, -100f)));
                Assert.That(rig.TryZoomAt(right, 0.8f), Is.True);
                Assert.That(target.orthographicSize, Is.EqualTo(8f).Within(0.001f));
                var beforePan = camera.transform.position;
                var to = right + new Vector2(target.pixelRect.width * 0.2f, target.pixelRect.height * 0.1f);
                Assert.That(rig.TryPanTarget(left, to), Is.False);
                Assert.That(rig.TryPanTarget(right, left), Is.False);
                Assert.That(rig.TryPanTarget(right, to), Is.True);
                var panned = target.transform.position;
                Assert.That(panned.x, Is.LessThan(0f));
                Assert.That(panned.y, Is.EqualTo(-1.6f).Within(0.01f));
                Assert.That(camera.transform.position, Is.EqualTo(beforePan));
                rig.Refresh();
                rig.Configure(true, ownId, ownFrame, null, default, 1f);
                Assert.That(target.transform.position, Is.EqualTo(panned));
                Assert.That(rig.TargetZoom, Is.EqualTo(0.8f));
                Assert.That(rig.TrySetTargetPaneVisible(false), Is.True);
                Assert.That(rig.TryPanTarget(right, to), Is.False);
                Assert.That(rig.TrySetTargetPaneVisible(true), Is.True);
                Assert.That(target.transform.position, Is.EqualTo(panned));
                Assert.That(rig.TryResetAt(right), Is.True);
                Assert.That(target.transform.position, Is.EqualTo(new Vector3(0f, 0f, -100f)));
                Assert.That(target.orthographicSize, Is.EqualTo(10f));

                // Explicit observation selection re-frames, not tracking
                // the manually selected empty region or hidden geometry.
                rig.Configure(true, ownId, ownFrame, focus, targetFrame, 1f);
                Assert.That(target.transform.position, Is.EqualTo(new Vector3(45f, 3f, -100f)));
                Assert.That(rig.TryPanTarget(right, to), Is.True);
                panned = target.transform.position;
                rig.Configure(true, ownId, ownFrame, focus, targetFrame, 1f);
                Assert.That(target.transform.position, Is.EqualTo(panned));
                rig.Configure(true, Guid.NewGuid(), ownFrame, focus, targetFrame, 1f);
                Assert.That(target.transform.position, Is.EqualTo(new Vector3(45f, 3f, -100f)));

                rig.Configure(false, ownId, ownFrame, null, default, 1f);
                Assert.That(target.enabled, Is.False);
                Assert.That(camera.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
                Assert.That(camera.cullingMask & ownBit, Is.EqualTo(ownBit));
                Assert.That(camera.cullingMask & intelBit, Is.EqualTo(intelBit));
                Assert.That(camera.transform.position, Is.EqualTo(new Vector3(0f, 6f, -100f)));
                rig.Dispose();
                Assert.That(camera.cullingMask, Is.EqualTo(originalMask));
            }
            finally
            {
                rig?.Dispose();
                Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator ObservedCutawayFilterNeverRetainsAnotherTarget()
        {
            var root = new GameObject("Filtered disclosed cutaway");
            try
            {
                var view = root.AddComponent<ObservedBattleStructureView>();
                Guid side = Guid.NewGuid(), first = Guid.NewGuid(), second = Guid.NewGuid();
                var plan = new BattleIntelStructurePlan(2, 1, 2m, 2m, default,
                    new[] { new BattleIntelModuleFootprint(default, new GridSize(2, 1), "known") },
                    Array.Empty<GridPosition>(), Array.Empty<GridPosition>());
                var reports = new[]
                {
                    BattleIntelStructureObservation.FromBattle(first, plan, BattleIntelStructureSource.TacticalScanner, 1, 1),
                    BattleIntelStructureObservation.FromBattle(second, plan, BattleIntelStructureSource.TacticalScanner, 1, 1)
                };
                var intel = BattleIntelPresentationState.Capture(side, new BattleIntelSnapshot(side, 1, 1,
                    new[] { Contact(first, 20m), Contact(second, 45m) }, Array.Empty<BattleIntelAreaObservation>(),
                    Array.Empty<BattleIntelThreatObservation>(), Array.Empty<BattleIntelCombatEventObservation>(), reports));

                view.Render(intel, Projection(), first);
                Assert.That(view.Regions.Single().ParticipantId, Is.EqualTo(first));
                var oldLine = root.GetComponentInChildren<LineRenderer>();
                view.Render(intel, Projection(), second);
                Assert.That(oldLine.enabled, Is.False);
                Assert.That(view.Regions.Single().ParticipantId, Is.EqualTo(second));
                view.Render(intel, Projection(), Guid.NewGuid());
                Assert.That(view.Regions, Is.Empty);
                Assert.That(root.GetComponentsInChildren<LineRenderer>().Any(line => line.enabled), Is.False);
                yield return null;
                Assert.That(root.GetComponentsInChildren<LineRenderer>(), Is.Empty);
            }
            finally
            {
                Object.Destroy(root);
            }
        }
    }
}
