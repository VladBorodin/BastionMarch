using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleHudTests
    {
        private sealed class HudSource : ITechnicalBattleHudSource, ITechnicalBattleBrigadeHudSource, ITechnicalBattleDiagnosticHudSource
        {
            private readonly TechnicalBattleObservationSelection _selection = new();
            public int TurnNumber => 1;
            public bool SupportsTargetPane => true;
            public bool IsTargetPaneVisible { get; private set; } = true;
            public float TopFraction { get; private set; }
            public IReadOnlyList<TechnicalBattleIntelOutline> AvailableObservations => _selection.Available;
            public TechnicalBattleIntelOutline? FocusedObservation => _selection.Selected;

            private readonly TechnicalBattleBrigadeSelection _brigades = new();
            public OwnedBattleBastionState OwnBastion { get; }
            public Guid? SelectedBrigadeId => _brigades.SelectedId;
            public bool IsBrigadeRouteVisible => _brigades.RouteVisible;
            public bool RosterVisible { get; private set; }
            public TechnicalBattleDiagnosticMode DiagnosticMode { get; private set; }
            public bool HasDiagnosticData => TechnicalBattleDiagnosticPalette.HasData(DiagnosticMode, OwnBastion.Bastion);
            public bool TrySetDiagnosticMode(TechnicalBattleDiagnosticMode mode)
            {
                if (!Enum.IsDefined(typeof(TechnicalBattleDiagnosticMode), mode))
                    return false;
                DiagnosticMode = mode;
                return true;
            }

            public bool TrySelectBrigade(Guid id) => _brigades.TrySelect(id);
            public bool TrySetBrigadeRouteVisible(bool visible) => _brigades.TrySetRouteVisible(visible);
            public bool TrySetRosterVisible(bool visible)
            {
                RosterVisible = visible;
                if (!visible)
                    _brigades.TrySetRouteVisible(false);
                return true;
            }

            public HudSource(TechnicalBattleIntelMode mode, bool demoBrigadeRoute = false)
            {
                var state = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase, mode, demoBrigadeRoute).Capture();
                OwnBastion = state.Owned.Bastions.Single();
                _brigades.Reconcile(OwnBastion.BrigadeTasks);
                _selection.Reconcile(state.Intel, new BattleSceneCoordinateProjection(default, Vector3.zero, 1f));
            }

            public bool TryCycleObservation(int direction) =>
                IsTargetPaneVisible && _selection.TryCycle(direction);

            public bool TrySetTargetPaneVisible(bool visible)
            {
                IsTargetPaneVisible = visible;
                return true;
            }

            public bool TrySetHudTopFraction(float fraction)
            {
                TopFraction = fraction;
                return true;
            }
        }

        private static Button ButtonNamed(TechnicalBattleHud hud, string name) =>
            hud.OverlayCanvas.GetComponentsInChildren<Button>(true).Single(button => button.name == name);

        private static Vector2 ScreenCenter(Button button)
        {
            var rect = (RectTransform)button.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        private static void ClickThroughUi(Button button)
        {
            // Use the real raycaster and UGUI click handler, not a direct
            // invocation of the callback or the presentation source.
            Assert.That(EventSystem.current, Is.Not.Null);
            Canvas.ForceUpdateCanvases();
            var data = new PointerEventData(EventSystem.current)
            {
                position = ScreenCenter(button),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            Assert.That(hits.Any(hit => hit.gameObject.GetComponentInParent<Button>() == button), Is.True);
            Assert.That(ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler), Is.True);
        }

        [UnityTest]
        public IEnumerator ToolbarButtonsCycleAndCollapseThroughRealUiAndBlockWorldPointer()
        {
            var root = new GameObject("Technical HUD test");
            try
            {
                var source = new HudSource(TechnicalBattleIntelMode.MixedObservations);
                var hud = TechnicalBattleHud.Attach(root.transform, source);
                Assert.That(TechnicalBattleHud.Attach(root.transform, source), Is.SameAs(hud));
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(hud.OverlayCanvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
                Assert.That(source.TopFraction, Is.EqualTo(TechnicalBattleHud.HeaderFraction));

                var previous = ButtonNamed(hud, "Previous observation");
                var next = ButtonNamed(hud, "Next observation");
                var toggle = ButtonNamed(hud, "Toggle target pane");
                Assert.That(previous.interactable && next.interactable, Is.True);
                var gate = new TechnicalBattleInputGate();
                Assert.That(gate.BlocksWorldInput(ScreenCenter(next)), Is.True);
                var raycaster = hud.OverlayCanvas.GetComponent<GraphicRaycaster>();
                var lowerPoint = new Vector2(Screen.width * 0.25f, Screen.height * 0.5f);
                var result = new List<RaycastResult>();
                raycaster.Raycast(new PointerEventData(EventSystem.current) { position = lowerPoint }, result);
                Assert.That(result, Is.Empty, "The HUD canvas must not block unoccupied world space.");

                var first = source.FocusedObservation.Value;
                ClickThroughUi(next);
                Assert.That(TechnicalBattleCameraFrame.SameObservation(first, source.FocusedObservation.Value), Is.False);
                ClickThroughUi(previous);
                Assert.That(TechnicalBattleCameraFrame.SameObservation(first, source.FocusedObservation.Value), Is.True);

                ClickThroughUi(toggle);
                Assert.That(source.IsTargetPaneVisible, Is.False);
                Assert.That(next.gameObject.activeSelf, Is.False);
                Assert.That(previous.gameObject.activeSelf, Is.False);
                Assert.That(TechnicalBattleCameraFrame.SameObservation(first, source.FocusedObservation.Value), Is.True);
                Assert.That(gate.BlocksWorldInput(ScreenCenter(toggle)), Is.True);

                ClickThroughUi(toggle);
                Assert.That(source.IsTargetPaneVisible, Is.True);
                Assert.That(next.gameObject.activeSelf && next.interactable, Is.True);
                Assert.That(TechnicalBattleCameraFrame.SameObservation(first, source.FocusedObservation.Value), Is.True);
                Assert.That(source.TurnNumber, Is.EqualTo(1));
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator NoObservationsLeavesNavigationDisabledButAllowsHideAndShow()
        {
            var root = new GameObject("Empty technical HUD");
            try
            {
                var source = new HudSource(TechnicalBattleIntelMode.Unobserved);
                var hud = TechnicalBattleHud.Attach(root.transform, source);
                yield return null;
                var next = ButtonNamed(hud, "Next observation");
                var previous = ButtonNamed(hud, "Previous observation");
                var toggle = ButtonNamed(hud, "Toggle target pane");
                Assert.That(next.interactable, Is.False);
                Assert.That(previous.interactable, Is.False);
                Assert.That(toggle.interactable, Is.True);
                ClickThroughUi(toggle);
                Assert.That(source.IsTargetPaneVisible, Is.False);
                ClickThroughUi(toggle);
                Assert.That(source.FocusedObservation, Is.Null);
                Assert.That(next.interactable, Is.False);
                Assert.That(previous.interactable, Is.False);
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator RosterSelectionAndRouteToggleUseRealButtonsAndClearWhenClosed()
        {
            var root = new GameObject("Technical brigade HUD test");
            try
            {
                var source = new HudSource(TechnicalBattleIntelMode.MixedObservations, true);
                var hud = TechnicalBattleHud.Attach(root.transform, source);
                yield return null;
                var toggle = ButtonNamed(hud, "Toggle brigade roster");
                var route = ButtonNamed(hud, "Toggle selected route");
                Assert.That(route.gameObject.activeInHierarchy, Is.False);
                ClickThroughUi(toggle);
                yield return null;
                Assert.That(source.RosterVisible, Is.True);
                Assert.That(route.interactable, Is.False);
                var tasks = source.OwnBastion.BrigadeTasks.Tasks;
                int index = Enumerable.Range(0, tasks.Count).Single(i => tasks[i].RouteForDisplay != null);
                for (int page = 0; page < index / 4; page++)
                    ClickThroughUi(ButtonNamed(hud, "Next brigade page"));
                var row = ButtonNamed(hud, "Brigade row " + (index % 4 + 1));
                ClickThroughUi(row);
                Assert.That(source.SelectedBrigadeId, Is.EqualTo(tasks[index].BrigadeId));
                Assert.That(source.IsBrigadeRouteVisible, Is.False);
                Assert.That(route.interactable, Is.True);
                ClickThroughUi(route);
                Assert.That(source.IsBrigadeRouteVisible, Is.True);
                ClickThroughUi(toggle);
                Assert.That(source.RosterVisible, Is.False);
                Assert.That(source.IsBrigadeRouteVisible, Is.False);
                Assert.That(source.SelectedBrigadeId, Is.EqualTo(tasks[index].BrigadeId));
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator DiagnosticButtonsSwitchOnlyOwnDisplayAndResetWithoutBlockingWorldSpace()
        {
            var root = new GameObject("Technical diagnostic HUD test");
            try
            {
                var source = new HudSource(TechnicalBattleIntelMode.MixedObservations);
                var hud = TechnicalBattleHud.Attach(root.transform, source);
                yield return null;
                var cycle = ButtonNamed(hud, "Cycle diagnostic mode");
                var reset = ButtonNamed(hud, "Reset diagnostics");
                var initialObservation = source.FocusedObservation.Value;
                var gate = new TechnicalBattleInputGate();
                Assert.That(source.DiagnosticMode, Is.EqualTo(TechnicalBattleDiagnosticMode.Normal));
                Assert.That(reset.interactable, Is.False);
                Assert.That(gate.BlocksWorldInput(ScreenCenter(cycle)), Is.True);
                foreach (var mode in new[] { TechnicalBattleDiagnosticMode.ModuleCondition,
                    TechnicalBattleDiagnosticMode.Power, TechnicalBattleDiagnosticMode.HullProtection,
                    TechnicalBattleDiagnosticMode.PartitionProtection, TechnicalBattleDiagnosticMode.Control,
                    TechnicalBattleDiagnosticMode.Normal })
                {
                    ClickThroughUi(cycle);
                    Assert.That(source.DiagnosticMode, Is.EqualTo(mode));
                    Assert.That(reset.interactable, Is.EqualTo(mode != TechnicalBattleDiagnosticMode.Normal));
                    Assert.That(TechnicalBattleCameraFrame.SameObservation(initialObservation,
                        source.FocusedObservation.Value), Is.True);
                    Assert.That(source.SelectedBrigadeId, Is.Null);
                    Assert.That(source.IsBrigadeRouteVisible, Is.False);
                    Assert.That(source.TurnNumber, Is.EqualTo(1));
                }
                ClickThroughUi(cycle);
                ClickThroughUi(reset);
                Assert.That(source.DiagnosticMode, Is.EqualTo(TechnicalBattleDiagnosticMode.Normal));
                var worldPoint = new Vector2(Screen.width * 0.25f, Screen.height * 0.5f);
                Assert.That(gate.BlocksWorldInput(worldPoint), Is.False);
                Assert.That(gate.AllowsWorldPointer(worldPoint, true), Is.True);
                Assert.That(gate.AllowsWorldPointer(worldPoint, false), Is.False);
                Assert.That(gate.AllowsWorldPointer(ScreenCenter(cycle), true), Is.False);

                EventSystem.current.SetSelectedGameObject(cycle.gameObject);
                Assert.That(gate.HasUiKeyboardCapture, Is.False);
                var inputObject = new GameObject("Text edit focus", typeof(RectTransform));
                inputObject.transform.SetParent(hud.OverlayCanvas.transform, false);
                var label = new GameObject("Text", typeof(RectTransform), typeof(Text));
                label.transform.SetParent(inputObject.transform, false);
                var inputText = label.GetComponent<Text>();
                inputText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                inputText.raycastTarget = false;
                var field = inputObject.AddComponent<InputField>();
                field.textComponent = inputText;
                EventSystem.current.SetSelectedGameObject(inputObject);
                Assert.That(gate.HasUiKeyboardCapture, Is.True);
                EventSystem.current.SetSelectedGameObject(null);
                Assert.That(gate.HasUiKeyboardCapture, Is.False);
                Object.Destroy(inputObject);

                ClickThroughUi(cycle);
                hud.enabled = false;
                Assert.That(source.DiagnosticMode, Is.EqualTo(TechnicalBattleDiagnosticMode.Normal));
            }
            finally
            {
                Object.Destroy(root);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CollapsedPaneKeepsOwnOnlyCameraMaskZoomAndSharedFrame()
        {
            var root = new GameObject("Collapsible camera test");
            TechnicalBattleCameraRig rig = null;
            try
            {
                var camera = new GameObject("Own camera").AddComponent<UnityCamera>();
                camera.transform.SetParent(root.transform, false);
                rig = new TechnicalBattleCameraRig(camera, root.transform);
                var state = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase).Capture();
                var projection = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
                var ownBounds = new BattleBounds(new BattlePosition(-60m, 0m), new BattlePosition(-30m, 12m));
                Assert.That(TechnicalBattleCameraFrame.TryCreate(ownBounds, projection, out var ownFrame), Is.True);
                Assert.That(TechnicalBattleCameraFrame.TryChooseObservedFrame(
                    TechnicalBattleSceneGeometry.GetIntelOutlines(state.Intel), projection, null,
                    out var focus, out var targetFrame), Is.True);
                var ownId = state.Owned.Bastions.Single().ParticipantId;
                rig.Configure(true, ownId, ownFrame, focus, targetFrame, 1f);
                Assert.That(rig.TrySetReservedTopFraction(TechnicalBattleHud.HeaderFraction), Is.True);
                yield return null;
                float height = 1f - TechnicalBattleHud.HeaderFraction;
                Assert.That(camera.rect, Is.EqualTo(new Rect(0f, 0f, 0.5f, height)));
                Assert.That(rig.TargetCamera.rect, Is.EqualTo(new Rect(0.5f, 0f, 0.5f, height)));
                Assert.That(rig.TrySetReservedOwnBottomFraction(TechnicalBattleHud.RosterFraction), Is.True);
                Assert.That(camera.rect, Is.EqualTo(new Rect(0f, TechnicalBattleHud.RosterFraction,
                    0.5f, height - TechnicalBattleHud.RosterFraction)));
                Assert.That(rig.TargetCamera.rect, Is.EqualTo(new Rect(0.5f, 0f, 0.5f, height)));
                Assert.That(rig.TrySetReservedOwnBottomFraction(0f), Is.True);
                Assert.That(rig.TryZoomAt(camera.pixelRect.center, 0.8f), Is.True);
                Assert.That(rig.TryZoomAt(rig.TargetCamera.pixelRect.center, 0.6f), Is.True);
                int ownBit = 1 << LayerMask.NameToLayer(TechnicalBattleCameraRig.OwnLayerName);
                int intelBit = 1 << LayerMask.NameToLayer(TechnicalBattleCameraRig.IntelLayerName);

                var oldRightPixel = rig.TargetCamera.pixelRect.center;
                Assert.That(rig.TrySetTargetPaneVisible(false), Is.True);
                Assert.That(rig.IsTargetPaneVisible, Is.False);
                Assert.That(rig.TargetCamera.enabled, Is.False);
                Assert.That(camera.rect, Is.EqualTo(new Rect(0f, 0f, 1f, height)));
                Assert.That(camera.cullingMask & ownBit, Is.EqualTo(ownBit));
                Assert.That(camera.cullingMask & intelBit, Is.Zero);
                Assert.That(rig.OwnZoom, Is.EqualTo(0.8f));
                Assert.That(rig.TargetZoom, Is.EqualTo(0.6f));

                // A refresh while collapsed cannot open the other view.
                rig.Configure(true, ownId, ownFrame, focus, targetFrame, 1f);
                Assert.That(rig.TargetCamera.enabled, Is.False);
                Assert.That(rig.TargetZoom, Is.EqualTo(0.6f));
                Assert.That(rig.TryZoomAt(oldRightPixel, 0.75f), Is.True);
                Assert.That(rig.OwnZoom, Is.EqualTo(0.6f).Within(0.001f));
                Assert.That(rig.TargetZoom, Is.EqualTo(0.6f));

                Assert.That(rig.TrySetTargetPaneVisible(true), Is.True);
                Assert.That(rig.TargetCamera.enabled, Is.True);
                Assert.That(camera.rect, Is.EqualTo(new Rect(0f, 0f, 0.5f, height)));
                Assert.That(rig.TargetZoom, Is.EqualTo(0.6f));
                Assert.That(camera.transform.position.x, Is.EqualTo(-45f));
                Assert.That(rig.TargetCamera.transform.position.x, Is.EqualTo(45f));
                Assert.That(rig.TryZoomAt(new Vector2(Screen.width * 0.25f, Screen.height - 1f), 0.8f), Is.False);
                Assert.That(rig.TrySetReservedTopFraction(float.NaN), Is.False);

                rig.Configure(false, ownId, ownFrame, focus, targetFrame, 1f);
                Assert.That(rig.TrySetTargetPaneVisible(true), Is.False);
                Assert.That(camera.rect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
                Assert.That(camera.cullingMask & intelBit, Is.EqualTo(intelBit));
            }
            finally
            {
                rig?.Dispose();
                Object.Destroy(root);
            }
        }
    }
}
