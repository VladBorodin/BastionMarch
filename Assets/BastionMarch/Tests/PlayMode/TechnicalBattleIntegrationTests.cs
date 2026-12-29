using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.PlayModeTests
{
    /// <summary>
    /// Player-compatible integration fixture using the same serialized prefab
    /// references as the existing prototype. No Editor API, generated scene
    /// asset, build-settings modification, or mock HUD presentation source.
    /// </summary>
    public sealed class TechnicalBattleIntegrationTests
    {
        private Scene _scene;
        private GameObject _root;
        private BastionView _own;
        private BastionGridLayout _layout;
        private Transform _intel;
        private OwnedExternalParticipantRosterView _external;
        private TechnicalBattleSceneView _view;
        private TechnicalBattleHud _hud;

        private static FieldInfo Field(Component owner, string name)
        {
            var field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            return field;
        }

        private static void Set(Component owner, string name, object value) => Field(owner, name).SetValue(owner, value);

        private static GameObject Child(Transform parent, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child;
        }

        [UnitySetUp]
        public IEnumerator CreateIsolatedBattleViewFromExistingAssets()
        {
            var loading = SceneManager.LoadSceneAsync("BastionPrototype", LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null);
            yield return PresentationTestWait.Operation("Load assets for technical battle regression",
                () => loading.isDone, () => SceneManager.GetActiveScene().name == "BastionPrototype",
                () => "active=" + SceneManager.GetActiveScene().name);

            BastionView template = null;
            yield return PresentationTestWait.Operation("Wait for prototype view references",
                () =>
                {
                    template = Object.FindAnyObjectByType<BastionView>();
                    return template != null && template.IsBound && template.ModuleViews.Count > 0;
                }, () => template.IsBound, () => "prototype view=" + (template != null));
            var sprite = template.ModuleViews.SelectMany(module => module.GetComponentsInChildren<SpriteRenderer>(true))
                .Select(renderer => renderer.sprite).FirstOrDefault(candidate => candidate != null);
            Assert.That(sprite, Is.Not.Null, "The existing module art supplies the technical external sprite.");

            Scene prototype = SceneManager.GetActiveScene();
            _scene = SceneManager.CreateScene("TechnicalBattleRegression");
            Assert.That(SceneManager.SetActiveScene(_scene), Is.True);
            _root = new GameObject("TechnicalBattle regression root");
            _root.SetActive(false);

            var own = Child(_root.transform, "OwnStructure");
            _layout = own.AddComponent<BastionGridLayout>();
            var grid = Child(own.transform, "GridView").AddComponent<BastionGridView>();
            Set(grid, "_layout", _layout);
            Set(grid, "_renderPrototypeGridOnStart", false);
            _own = own.AddComponent<BastionView>();
            Set(_own, "_layout", _layout);
            Set(_own, "_gridView", grid);
            Set(_own, "_moduleContainer", Child(own.transform, "ModuleContainer").transform);
            Set(_own, "_passageContainer", Child(own.transform, "PassageContainer").transform);
            Set(_own, "_brigadeContainer", Child(own.transform, "BrigadeContainer").transform);
            foreach (string field in new[] { "_moduleViewPrefab", "_layeredModuleViewPrefab",
                "_moduleVisualCatalog", "_passageViewPrefab", "_brigadeViewPrefab" })
            {
                var asset = Field(template, field).GetValue(template) as Object;
                Assert.That(asset, Is.Not.Null, field);
                Set(_own, field, asset);
            }
            _external = Child(_root.transform, "OwnExternalParticipants").AddComponent<OwnedExternalParticipantRosterView>();
            _intel = Child(_root.transform, "DisclosedIntel").transform;
            var camera = Child(_root.transform, "BattleCamera").AddComponent<UnityCamera>();
            camera.orthographic = true;
            camera.transform.position = new Vector3(0f, 6f, -100f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            _view = _root.AddComponent<TechnicalBattleSceneView>();
            Set(_view, "_ownView", _own);
            Set(_view, "_ownLayout", _layout);
            Set(_view, "_externalView", _external);
            Set(_view, "_externalLightSprite", sprite);
            Set(_view, "_intelRoot", _intel);
            Set(_view, "_battleCamera", camera);

            // The new stand retains references to the original prefab assets,
            // not prototype entities, cameras, planners or its EventSystem.
            var unload = SceneManager.UnloadSceneAsync(prototype);
            Assert.That(unload, Is.Not.Null);
            yield return PresentationTestWait.Operation("Unload prototype",
                () => unload.isDone, () => !prototype.isLoaded, () => "prototype loaded=" + prototype.isLoaded);
            _root.SetActive(true);
        }

        [UnityTearDown]
        public IEnumerator DestroyIsolatedBattleView()
        {
            if (_hud != null)
                _hud.enabled = false;
            if (_root != null)
                Object.Destroy(_root);
            yield return null;
            if (_scene.IsValid() && _scene.isLoaded)
            {
                // Unity cannot unload the only loaded scene. Leave an empty
                // runtime scene rather than saving/modifying any project asset.
                if (SceneManager.sceneCount <= 1)
                    SceneManager.SetActiveScene(SceneManager.CreateScene("TechnicalBattleRegressionCleanup"));
                var unload = SceneManager.UnloadSceneAsync(_scene);
                if (unload != null)
                    yield return unload;
            }
        }

        private void Render(TechnicalBattleScenarioSnapshot snapshot)
        {
            _view.Render(snapshot);
            _hud = TechnicalBattleHud.Attach(_root.transform, _view);
            _hud.Refresh();
            Assert.That(_hud.OverlayCanvas.GetComponentsInChildren<Button>(true)
                .Any(button => button.name == "Confirm battle plan"), Is.False);
        }

        [UnityTest]
        public IEnumerator HudCanDisableAfterSceneCameraWasDestroyed()
        {
            Render(TechnicalBattleScenario.CreateDeliveryScenario().Capture());
            Assert.That(_view.SupportsTargetPane, Is.True);
            Object.Destroy(_view.OwnCamera.gameObject);
            yield return null; // Unity completes destruction at the end of the frame.

            Assert.That(_view.OwnCamera == null, Is.True);
            _hud.enabled = false;
            Assert.That(_view.TrySetHudTopFraction(0f), Is.False);
            Assert.That(_view.SupportsTargetPane, Is.False);
        }

        [UnityTest]
        public IEnumerator HudCanDisableAfterCanvasWasDestroyedWithWeaponsOpen() =>
            DisableAfterCanvasWasDestroyed("Toggle weapon roster");

        [UnityTest]
        public IEnumerator HudCanDisableAfterCanvasWasDestroyedWithBrigadesOpen() =>
            DisableAfterCanvasWasDestroyed("Toggle brigade roster");

        private IEnumerator DisableAfterCanvasWasDestroyed(string toggle)
        {
            Render(TechnicalBattleScenario.CreateDeliveryScenario().Capture());
            yield return null;
            Click(toggle);
            Assert.That(_view.OwnCamera.rect.yMin, Is.EqualTo(TechnicalBattleHud.RosterFraction));
            Assert.That(_view.OwnCamera.rect.yMax, Is.LessThan(1f));

            // The overlay and the HUD owner are separate scene roots. Unity can unload either first.
            Object.Destroy(_hud.OverlayCanvas.gameObject);
            yield return null;
            Assert.That(_hud.OverlayCanvas == null, Is.True);
            _hud.enabled = false;

            Assert.That(_view.OwnCamera.rect.yMin, Is.Zero);
            Assert.That(_view.OwnCamera.rect.yMax, Is.EqualTo(1f));
        }

        private Button ButtonNamed(string name) =>
            _hud.OverlayCanvas.GetComponentsInChildren<Button>(true).Single(button => button.name == name);

        private static Vector2 ScreenCenter(Button button)
        {
            var rect = (RectTransform)button.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        private void Click(string name)
        {
            var button = ButtonNamed(name);
            Assert.That(button.gameObject.activeInHierarchy && button.interactable, Is.True, name);
            Assert.That(EventSystem.current, Is.Not.Null);
            Canvas.ForceUpdateCanvases();
            var data = new PointerEventData(EventSystem.current)
            {
                position = ScreenCenter(button),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            Assert.That(hits.Any(hit => hit.gameObject.GetComponentInParent<Button>() == button), Is.True, name);
            Assert.That(ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler), Is.True, name);
        }

        private LineRenderer[] ActiveLines(Transform root, string name = null) =>
            root.GetComponentsInChildren<LineRenderer>(true).Where(line =>
                line.enabled && line.gameObject.activeInHierarchy && (name == null || line.name == name)).ToArray();

        private static void AssertFits(UnityCamera camera, BattleBounds bounds)
        {
            var projection = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
            Assert.That(projection.TryBattleToScene(bounds.Min, out var min), Is.True);
            Assert.That(projection.TryBattleToScene(bounds.Max, out var max), Is.True);
            foreach (var corner in new[] { min, max, new Vector3(min.x, max.y, min.z),
                new Vector3(max.x, min.y, min.z) })
            {
                var point = camera.WorldToViewportPoint(corner);
                Assert.That(point.x, Is.InRange(0f, 1f), "Frame horizontal fit");
                Assert.That(point.y, Is.InRange(0f, 1f), "Frame vertical fit");
            }
        }

        private void AssertOwnFits()
        {
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(_view.OwnBastion, out var pose), Is.True);
            Assert.That(pose.TryGetBattleBounds(out var bounds), Is.True);
            AssertFits(_view.OwnCamera, bounds);
        }

        private void AssertOwnRoute(BrigadeTaskPresentationState task)
        {
            Assert.That(_view.SelectedBrigadeId, Is.EqualTo(task.BrigadeId));
            Assert.That(_view.IsBrigadeRouteVisible, Is.True);
            var line = ActiveLines(_own.transform, "Selected registered route").Single();
            Assert.That(line.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer(TechnicalBattleCameraRig.OwnLayerName)));
            Assert.That(TechnicalBattleRegisteredRouteGeometry.TryBuild(_view.OwnBastion.Bastion,
                _layout, task, out var expected), Is.True);
            var points = new Vector3[line.positionCount];
            line.GetPositions(points);
            Assert.That(points, Is.EqualTo(expected));
            Assert.That(ActiveLines(_own.transform, "Selected brigade").Length, Is.EqualTo(1));
            Assert.That(ActiveLines(_intel, "Selected registered route"), Is.Empty);
        }

        private static void AssertNoOrderMutation(TechnicalBattleScenarioSnapshot before, TechnicalBattleScenarioSnapshot after)
        {
            Assert.That(after.Owned.Phase.TurnNumber, Is.EqualTo(before.Owned.Phase.TurnNumber));
            Assert.That(after.Owned.Phase.Stage, Is.EqualTo(before.Owned.Phase.Stage));
            Assert.That(after.Owned.Phase.CurrentActionPhase, Is.EqualTo(before.Owned.Phase.CurrentActionPhase));
            var original = before.Owned.Bastions.Single().BrigadeTasks.Tasks;
            var later = after.Owned.Bastions.Single().BrigadeTasks;
            Assert.That(later.Tasks.Count, Is.EqualTo(original.Count));
            foreach (var task in original)
            {
                Assert.That(later.TryGetTask(task.BrigadeId, out var current), Is.True);
                Assert.That(current.ActualPosition, Is.EqualTo(task.ActualPosition));
                Assert.That(current.AssignedWorkModuleId, Is.EqualTo(task.AssignedWorkModuleId));
                Assert.That(current.RouteForDisplay?.Target, Is.EqualTo(task.RouteForDisplay?.Target));
                Assert.That(current.RouteForDisplay?.CompletedStepCount, Is.EqualTo(task.RouteForDisplay?.CompletedStepCount));
                Assert.That(current.RouteForDisplay?.RemainingPath.Select(step => (step.From, step.To)),
                    Is.EqualTo(task.RouteForDisplay?.RemainingPath.Select(step => (step.From, step.To))));
                Assert.That(current.ScheduledActions.Select(action => (action.OrderId, action.IsConfirmed, action.CompletedPhases)),
                    Is.EqualTo(task.ScheduledActions.Select(action => (action.OrderId, action.IsConfirmed, action.CompletedPhases))));
                for (int i = 0; i < task.ScheduledActions.Count; i++)
                    Assert.That(current.ScheduledActions[i].ReservedPhases, Is.EqualTo(task.ScheduledActions[i].ReservedPhases));
            }
        }

        [UnityTest]
        public IEnumerator AimModesUseRightPaneAndOnlyDisclosedContactGeometry()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                TechnicalBattleScenarioKind.AssaultBase, TechnicalBattleIntelMode.MixedObservations);
            var state = scenario.Capture();
            Render(state);
            yield return null;
            var weapons = state.Owned.Bastions.Single().WeaponRoster.Weapons;
            int loaded = Enumerable.Range(0, weapons.Count).Single(i => weapons[i].HasAmmunitionForDefaultAction);
            Click("Toggle weapon roster");
            yield return null;
            Click("Weapon row " + (loaded + 1));
            yield return null;

            var report = state.Intel.Contacts.Single(item =>
                state.Intel.Structures.Any(structure => structure.ParticipantId == item.ParticipantId));
            Assert.That(_view.TrySelectObservation(report.ParticipantId, false), Is.True);
            yield return null;
            Assert.That(ButtonNamed("Aim at contact point").interactable, Is.True);
            var projection = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
            var point = new BattlePosition(report.ObservedPosition.X, report.ObservedHeight.Value / 2m);
            Assert.That(projection.TryBattleToScreen(_view.TargetCamera, point, out var screen), Is.True);
            Assert.That(_view.TryAimAtScreen(_view.OwnCamera.pixelRect.center), Is.False);
            Assert.That(_view.TryAimAtScreen(ScreenCenter(ButtonNamed("Aim at world point"))), Is.False);
            Assert.That(_view.AimDraft, Is.Null);

            // Exercise the same screen-entry method whenever the runner has
            // application focus. Headless/other-focused Player runs must
            // reject the pointer; use the explicit world coordinate entry
            // after verifying the camera conversion instead.
            bool applicationFocused = Application.isFocused;
            Assert.That(_view.TryAimAtScreen(screen), Is.EqualTo(applicationFocused));
            if (!applicationFocused)
            {
                Assert.That(projection.TryScreenToBattle(_view.TargetCamera, screen, out var converted), Is.True);
                Assert.That(_view.TrySetAimPoint(converted), Is.True);
            }
            yield return null;
            var original = _view.AimDraft;
            Assert.That(original.Target.Kind, Is.EqualTo(BattleAimKind.WorldPoint));
            Assert.That(original.Target.ParticipantId, Is.Null);
            var marker = ActiveLines(_intel, "Aim intention point").Single();
            Assert.That(marker.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer(TechnicalBattleCameraRig.IntelLayerName)));
            Assert.That(ActiveLines(_own.transform, "Aim intention point"), Is.Empty);
            Assert.That(marker.GetComponent<Collider2D>(), Is.Null);
            Assert.That(ButtonNamed("Clear aim point").interactable, Is.True);

            Click("Toggle target pane");
            Assert.That(_view.AimDraft, Is.SameAs(original));
            Assert.That(marker.enabled, Is.False);
            Assert.That(_view.TrySetAimPoint(point), Is.False);
            Click("Toggle target pane");
            yield return null;
            Assert.That(ActiveLines(_intel, "Aim intention point").Single(), Is.SameAs(marker));
            Click("Aim at contact point");
            Assert.That(_view.AimDraft, Is.Null);
            Assert.That(_view.AimMode, Is.EqualTo(BattleAimKind.ParticipantLocalPoint));
            Assert.That(_view.TrySetAimPoint(point), Is.True);
            Assert.That(_view.AimDraft.Target.ParticipantId, Is.EqualTo(report.ParticipantId));
            Assert.That(_view.AimDraft.Target.Point,
                Is.EqualTo(new BattlePosition(report.ObservedWidth.Value / 2m, report.ObservedHeight.Value / 2m)));
            Assert.That(_view.AimDraft.Estimate.BattlePoint, Is.EqualTo(point));
            Assert.That(_view.TrySetAimPoint(new BattlePosition(report.ObservedPosition.X +
                report.ObservedWidth.Value, point.Y)), Is.False);
            Assert.That(_view.AimDraft.Estimate.BattlePoint, Is.EqualTo(point));

            var area = state.Intel.Areas.Single();
            Assert.That(_view.TrySelectObservation(area.AreaId, true), Is.True);
            yield return null;
            Assert.That(_view.AimMode, Is.EqualTo(BattleAimKind.WorldPoint));
            Assert.That(_view.AimDraft, Is.Null);
            Assert.That(ButtonNamed("Aim at contact point").interactable, Is.False);
            Assert.That(marker.enabled, Is.False);
            Assert.That(_view.TrySetAimPoint(point), Is.True);
            Assert.That(_view.AimDraft.Target.ParticipantId, Is.Null);
            yield return null;
            Click("Clear aim point");
            Assert.That(_view.AimDraft, Is.Null);
            Assert.That(marker.enabled, Is.False);

            Assert.That(_view.TrySetAimPoint(point), Is.True);
            var after = scenario.Capture();
            AssertNoOrderMutation(state, after);
            Assert.That(after.Owned.Bastions.Single().WeaponRoster.Weapons.Select(item =>
                (item.ModuleId, item.MountKey, item.RemainingRounds, item.Stage, item.RecordedShotCount)),
                Is.EqualTo(weapons.Select(item =>
                    (item.ModuleId, item.MountKey, item.RemainingRounds, item.Stage, item.RecordedShotCount))));
            Render(after);
            Assert.That(_view.AimDraft.Target.Point, Is.EqualTo(point));
            Click("Toggle brigade roster");
            yield return null;
            Assert.That(_view.AimDraft, Is.Null);
            Assert.That(marker.enabled, Is.False);
            Assert.That(_view.TrySetAimPoint(point), Is.False);
        }

        [UnityTest]
        public IEnumerator UnobservedRightPaneAllowsWorldPointWithoutCreatingAnObservation()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                TechnicalBattleScenarioKind.BastionDuel, TechnicalBattleIntelMode.Unobserved);
            var snapshot = scenario.Capture();
            Render(snapshot);
            yield return null;
            Click("Toggle weapon roster");
            yield return null;
            Click("Weapon row 1");
            yield return null;
            Assert.That(_view.AvailableObservations, Is.Empty);
            Assert.That(_view.FocusedObservation, Is.Null);
            Assert.That(ButtonNamed("Aim at contact point").interactable, Is.False);
            Assert.That(ButtonNamed("Aim at world point").interactable, Is.True);
            var projection = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
            Assert.That(projection.TryScreenToBattle(_view.TargetCamera, _view.TargetCamera.pixelRect.center,
                out var point), Is.True);
            Assert.That(_view.TrySetAimPoint(point), Is.True);
            Assert.That(_view.AimDraft.Estimate.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(_view.AimDraft.Target.ParticipantId, Is.Null);
            Assert.That(ActiveLines(_intel).Select(line => line.name), Is.EqualTo(new[] { "Aim intention point" }));
            Assert.That(_view.AvailableObservations, Is.Empty);
            Assert.That(_view.State.Intel.Contacts, Is.Empty);

            Render(TechnicalBattleScenario.CreateWeaponSelectionScenario(
                TechnicalBattleScenarioKind.DefendBase, TechnicalBattleIntelMode.Unobserved).Capture());
            Assert.That(_view.AimDraft, Is.Null);
            Assert.That(ActiveLines(_intel), Is.Empty);
        }

        [UnityTest]
        public IEnumerator UnobservedRightPanePansAndAcceptsOnlyAnExplicitWorldArea()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                TechnicalBattleScenarioKind.BastionDuel, TechnicalBattleIntelMode.Unobserved);
            var snapshot = scenario.Capture();
            Render(snapshot);
            yield return null;
            Click("Toggle weapon roster");
            yield return null;
            Click("Weapon row 1");
            yield return null;
            Assert.That(ButtonNamed("Aim at world area").interactable, Is.True);
            Click("Aim at world area");
            Assert.That(_view.AimMode, Is.EqualTo(BattleAimKind.WorldArea));
            Assert.That(_view.AimDraft, Is.Null);
            Assert.That(_view.TrySetAimPoint(default), Is.False);
            Assert.That(_view.TrySetAimArea(default), Is.False);

            var target = _view.TargetCamera;
            var rect = target.pixelRect;
            var center = rect.center;
            var ownCenter = _view.OwnCamera.transform.position;
            var panEnd = center + new Vector2(rect.width * 0.30f, rect.height * 0.15f);
            Assert.That(_view.TryPanTarget(_view.OwnCamera.pixelRect.center, center), Is.False);
            Assert.That(_view.TryPanTarget(center, ScreenCenter(ButtonNamed("Aim at world area"))), Is.False);
            bool focused = Application.isFocused;
            Assert.That(_view.TryPanTarget(center, panEnd), Is.EqualTo(focused));
            var pannedPosition = target.transform.position;
            Assert.That(_view.OwnCamera.transform.position, Is.EqualTo(ownCenter));
            Assert.That(_view.AvailableObservations, Is.Empty);

            // Reverse both axes to verify canonical world bounds. The two
            // points are well inside the right viewport, not on HUD controls.
            var start = center + new Vector2(rect.width * 0.20f, rect.height * 0.20f);
            var end = center - new Vector2(rect.width * 0.20f, rect.height * 0.20f);
            var projection = new BattleSceneCoordinateProjection(default, Vector3.zero, 1f);
            Assert.That(projection.TryScreenToBattle(target, start, out var max), Is.True);
            Assert.That(projection.TryScreenToBattle(target, end, out var min), Is.True);
            var bounds = new BattleBounds(min, max);
            Assert.That(_view.TryBeginAimAreaAtScreen(_view.OwnCamera.pixelRect.center), Is.False);
            Assert.That(_view.TryBeginAimAreaAtScreen(ScreenCenter(ButtonNamed("Aim at world area"))), Is.False);
            Assert.That(_view.TryBeginAimAreaAtScreen(start), Is.EqualTo(focused));
            if (focused)
            {
                Assert.That(_view.TryUpdateAimAreaAtScreen(end), Is.True);
                Assert.That(_view.AimDraft, Is.Null, "Dragging previews rather than commits an intention.");
                Assert.That(ActiveLines(_intel, "Aim intention area").Count(), Is.EqualTo(1));
                Assert.That(_view.TryEndAimAreaAtScreen(end), Is.True);
                Assert.That(_view.TryBeginAimAreaAtScreen(start), Is.True);
                Assert.That(_view.TryEndAimAreaAtScreen(start), Is.False);
                Assert.That(_view.TryBeginAimAreaAtScreen(start), Is.True);
                Assert.That(_view.TryEndAimAreaAtScreen(_view.OwnCamera.pixelRect.center), Is.False);
                Assert.That(_view.TryEndAimAreaAtScreen(end), Is.False);
            }
            else
            {
                Assert.That(_view.TryEndAimAreaAtScreen(end), Is.False);
                Assert.That(_view.TrySetAimArea(bounds), Is.True);
            }

            var draft = _view.AimDraft;
            Assert.That(draft.Target.ParticipantId, Is.Null);
            Assert.That(draft.Target.Area.Value.Min, Is.EqualTo(bounds.Min));
            Assert.That(draft.Target.Area.Value.Max, Is.EqualTo(bounds.Max));
            Assert.That(draft.Estimate.Observation, Is.Null);
            Assert.That(draft.Estimate.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            var marker = ActiveLines(_intel, "Aim intention area").Single();
            Assert.That(marker.positionCount, Is.EqualTo(4));
            Assert.That(marker.loop, Is.True);
            Assert.That(marker.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer(TechnicalBattleCameraRig.IntelLayerName)));
            Assert.That(marker.GetComponent<Collider2D>(), Is.Null);
            Assert.That(projection.TryBattleToScene(bounds.Min, out var sceneMin), Is.True);
            Assert.That(projection.TryBattleToScene(bounds.Max, out var sceneMax), Is.True);
            Assert.That(marker.GetPosition(0), Is.EqualTo(sceneMin));
            Assert.That(marker.GetPosition(2), Is.EqualTo(sceneMax));

            Click("Toggle target pane");
            Assert.That(marker.enabled, Is.False);
            Assert.That(_view.TrySetAimArea(bounds), Is.False);
            Assert.That(_view.AimDraft, Is.SameAs(draft));
            Click("Toggle target pane");
            Assert.That(marker.enabled, Is.True);
            Assert.That(target.transform.position, Is.EqualTo(pannedPosition));

            var next = scenario.Capture();
            AssertNoOrderMutation(snapshot, next);
            Render(next);
            Assert.That(_view.AimDraft.Target.HasSameIntent(draft.Target), Is.True);
            Assert.That(target.transform.position, Is.EqualTo(pannedPosition));
            Assert.That(_view.State.Intel.Contacts, Is.Empty);
            Assert.That(_view.State.Intel.Areas, Is.Empty);
            Assert.That(_view.AvailableObservations, Is.Empty);

            Click("Aim at world point");
            Assert.That(_view.AimDraft, Is.Null);
            Assert.That(marker.enabled, Is.False);
            Assert.That(_view.TrySetAimArea(bounds), Is.False);
        }

        [UnityTest]
        public IEnumerator WeaponRosterSelectsOnlyActualLoadedAmmunitionAndSharesOwnPanel()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                TechnicalBattleScenarioKind.AssaultBase, TechnicalBattleIntelMode.MixedObservations);
            var state = scenario.Capture();
            Render(state);
            yield return null;
            var weapons = state.Owned.Bastions.Single().WeaponRoster.Weapons;
            int loaded = Enumerable.Range(0, weapons.Count).Single(i => weapons[i].HasAmmunitionForDefaultAction);
            int empty = Enumerable.Range(0, weapons.Count).Single(i => weapons[i].HasMagazine && weapons[i].LoadedAmmunitionId == null);
            int energy = Enumerable.Range(0, weapons.Count).Single(i => !weapons[i].HasMagazine);
            Assert.That(ActiveLines(_own.transform, "Selected weapon module"), Is.Empty);
            Rect targetRect = _view.TargetCamera.rect;
            Click("Toggle weapon roster");
            yield return null;
            Assert.That(_view.OwnCamera.rect.yMin, Is.EqualTo(TechnicalBattleHud.RosterFraction));
            Assert.That(_view.TargetCamera.rect, Is.EqualTo(targetRect));
            AssertOwnFits();
            Click("Weapon row " + (loaded + 1));
            yield return null;
            Assert.That(_view.SelectedWeapon.ModuleId, Is.EqualTo(weapons[loaded].ModuleId));
            Assert.That(_view.SelectedWeapon.MountKey, Is.EqualTo(weapons[loaded].MountKey));
            Assert.That(_view.SelectedAmmunitionId, Is.EqualTo(weapons[loaded].LoadedAmmunitionId));
            Assert.That(_view.WeaponReadiness.Aim, Is.EqualTo(TechnicalBattleAimCheck.Missing));
            Assert.That(_view.WeaponReadiness.Weapon.AmmunitionFailure,
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(_view.WeaponReadiness.HasKnownBlockers, Is.True);
            Assert.That(_view.WeaponReadiness.RequiresExecutionValidation, Is.True);
            var detail = _hud.OverlayCanvas.GetComponentsInChildren<Text>(true)
                .Single(item => item.name == "Selected weapon detail");
            string TextFor(string key, string fallback) => BastionTexts.IsReady ? BastionTexts.Ui(key) : fallback;
            _hud.Refresh();
            Assert.That(detail.text, Does.Contain(TextFor(UiTextKeys.BattleReadinessNoAim, "No aim selected")));
            Assert.That(detail.text, Does.Contain(TextFor(UiTextKeys.BattleReadinessPending, "Execution preflight pending")));
            Assert.That(_view.TrySetAimPoint(new BattlePosition(43m, 4m)), Is.True);
            _hud.Refresh();
            Assert.That(_view.WeaponReadiness.Aim, Is.EqualTo(TechnicalBattleAimCheck.NeedsPreparation));
            Assert.That(detail.text, Does.Contain(TextFor(UiTextKeys.BattleReadinessReaim, "Aim work required for target")));
            var spatial = _view.WeaponSpatialAssessment;
            Assert.That(spatial.Status, Is.EqualTo(TechnicalBattleSpatialStatus.Estimated));
            Assert.That(spatial.Nominal.MaximumRange, Is.EqualTo(110m));
            Assert.That(spatial.Nominal.IsWithinRange, Is.True);
            Assert.That(spatial.Nominal.IsWithinSector, Is.True);
            Assert.That(detail.text, Does.Contain(TextFor(UiTextKeys.BattleSpatialRange, "Nominal range")));
            Assert.That(detail.text, Does.Contain(TextFor(UiTextKeys.BattleSpatialModuleCenter, "module center")));
            Assert.That(spatial.RequiresExecutionValidation, Is.True);
            var marker = ActiveLines(_own.transform, "Selected weapon module").Single();
            Assert.That(marker.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer(TechnicalBattleCameraRig.OwnLayerName)));
            Assert.That(ActiveLines(_intel, "Selected weapon module"), Is.Empty);
            Assert.That(ButtonNamed("Weapon row 4").gameObject.activeSelf, Is.False);
            Assert.That(ButtonNamed("Next weapon page").interactable, Is.False);
            Assert.That(_view.TrySelectWeapon(Guid.NewGuid(), weapons[loaded].MountKey), Is.False);

            Click("Next observation");
            Assert.That(_view.SelectedAmmunitionId, Is.EqualTo(weapons[loaded].LoadedAmmunitionId));
            Click("Toggle target pane");
            yield return null;
            Assert.That(_view.OwnCamera.rect.width, Is.EqualTo(1f));
            Click("Weapon row " + (empty + 1));
            yield return null;
            Assert.That(_view.SelectedWeapon.ModuleId, Is.EqualTo(weapons[empty].ModuleId));
            Assert.That(_view.SelectedAmmunitionId, Is.Null);
            Assert.That(_view.WeaponReadiness.Weapon.AmmunitionFailure,
                Is.EqualTo(WeaponResourceReadinessFailureReason.MagazineNotLoaded));
            Assert.That(_view.WeaponReadiness.Aim, Is.EqualTo(TechnicalBattleAimCheck.Missing));
            _hud.Refresh();
            Assert.That(detail.text, Does.Contain(TextFor(UiTextKeys.BattleWeaponEmptyMagazine, "No loaded ammunition")));
            Assert.That(ActiveLines(_own.transform, "Selected weapon module").Single(), Is.SameAs(marker));
            Click("Weapon row " + (energy + 1));
            yield return null;
            Assert.That(_view.SelectedWeapon.HasMagazine, Is.False);
            Assert.That(_view.SelectedAmmunitionId, Is.Null);
            Assert.That(_view.WeaponReadiness.Weapon.AmmunitionFailure,
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(_view.WeaponReadiness.Energy, Is.EqualTo(
                weapons[energy].LocalEnergyFailure == WeaponEnergyReadinessFailureReason.GridNotActive
                    ? TechnicalBattleEnergyCheck.BlockedAtSnapshot : TechnicalBattleEnergyCheck.AwaitingGridBudget));

            var after = scenario.Capture();
            AssertNoOrderMutation(state, after);
            Assert.That(after.Owned.Bastions.Single().WeaponRoster.Weapons.Select(item =>
                (item.ModuleId, item.MountKey, item.LoadedAmmunitionId, item.RemainingRounds, item.Stage, item.RecordedShotCount)),
                Is.EqualTo(weapons.Select(item =>
                (item.ModuleId, item.MountKey, item.LoadedAmmunitionId, item.RemainingRounds, item.Stage, item.RecordedShotCount))));
            Render(after);
            Assert.That(_view.SelectedWeapon.MountKey, Is.EqualTo(weapons[energy].MountKey));

            Click("Toggle brigade roster");
            yield return null;
            Assert.That(_view.SelectedWeapon, Is.Null);
            Assert.That(_view.WeaponReadiness, Is.Null);
            Assert.That(_view.WeaponSpatialAssessment, Is.Null);
            Assert.That(marker.enabled, Is.False);
            Assert.That(ButtonNamed("Weapon row 1").gameObject.activeInHierarchy, Is.False);
            Assert.That(ButtonNamed("Brigade row 1").gameObject.activeInHierarchy, Is.True);
            Assert.That(_view.OwnCamera.rect.yMin, Is.EqualTo(TechnicalBattleHud.RosterFraction));
            Click("Toggle weapon roster");
            yield return null;
            Assert.That(ButtonNamed("Brigade row 1").gameObject.activeInHierarchy, Is.False);
            Click("Weapon row " + (loaded + 1));
            Render(TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.DefendBase).Capture());
            yield return null;
            Assert.That(_view.SelectedWeapon, Is.Null);
            Assert.That(ActiveLines(_own.transform, "Selected weapon module"), Is.Empty);
            Assert.That(ButtonNamed("Weapon row 1").gameObject.activeSelf, Is.False);
            Assert.That(_view.TrySelectWeapon(weapons[loaded].ModuleId, weapons[loaded].MountKey), Is.False);
            Click("Toggle weapon roster");
            yield return null;
            Assert.That(_view.OwnCamera.rect.yMin, Is.Zero);
        }

        [UnityTest]
        public IEnumerator BusyRosterOnlyDrawsSelectedRegisteredRouteAcrossRealHudAndPaneChanges()
        {
            var scenario = TechnicalBattleScenario.CreateRosterStressScenario();
            var state = scenario.Capture();
            Render(state);
            yield return null;
            var tasks = state.Owned.Bastions.Single().BrigadeTasks.Tasks;
            Assert.That(tasks.Count, Is.EqualTo(27));
            var routeIndices = Enumerable.Range(0, tasks.Count).Where(i => tasks[i].RouteForDisplay != null).ToArray();
            Assert.That(routeIndices.Length, Is.EqualTo(3));
            Assert.That(routeIndices.First(), Is.GreaterThanOrEqualTo(4));
            Assert.That(ActiveLines(_own.transform, "Selected registered route"), Is.Empty);
            Rect targetRect = _view.TargetCamera.rect;
            AssertOwnFits();
            AssertFits(_view.TargetCamera, _view.FocusedObservation.Value.Bounds);

            Click("Toggle brigade roster");
            yield return null;
            Assert.That(_view.OwnCamera.rect.y, Is.EqualTo(TechnicalBattleHud.RosterFraction));
            Assert.That(_view.TargetCamera.rect, Is.EqualTo(targetRect));
            AssertOwnFits();
            AssertFits(_view.TargetCamera, _view.FocusedObservation.Value.Bounds);
            Assert.That(new TechnicalBattleInputGate().BlocksWorldInput(ScreenCenter(ButtonNamed("Brigade row 1"))), Is.True);

            int page = 0;
            IEnumerator SelectIndex(int index)
            {
                while (page < index / 4)
                {
                    Click("Next brigade page");
                    page++;
                    yield return null; // actual canvas geometry updates between user clicks
                }
                while (page > index / 4)
                {
                    Click("Previous brigade page");
                    page--;
                    yield return null;
                }
                Click("Brigade row " + (index % 4 + 1));
                yield return null;
                Assert.That(_view.SelectedBrigadeId, Is.EqualTo(tasks[index].BrigadeId));
            }

            yield return SelectIndex(routeIndices[0]);
            Assert.That(ActiveLines(_own.transform, "Selected registered route"), Is.Empty);
            Click("Toggle selected route");
            AssertOwnRoute(tasks[routeIndices[0]]);
            var firstLine = ActiveLines(_own.transform, "Selected registered route").Single();
            float ownSize = _view.OwnCamera.orthographicSize;

            foreach (var mode in new[] { TechnicalBattleDiagnosticMode.ModuleCondition, TechnicalBattleDiagnosticMode.Power,
                TechnicalBattleDiagnosticMode.HullProtection, TechnicalBattleDiagnosticMode.PartitionProtection,
                TechnicalBattleDiagnosticMode.Control, TechnicalBattleDiagnosticMode.Normal })
            {
                Click("Cycle diagnostic mode");
                Assert.That(_view.DiagnosticMode, Is.EqualTo(mode));
                Assert.That(_view.OwnCamera.orthographicSize, Is.EqualTo(ownSize));
                AssertOwnRoute(tasks[routeIndices[0]]);
            }

            var targetBefore = _view.FocusedObservation.Value;
            Click("Next observation");
            Assert.That(TechnicalBattleCameraFrame.SameObservation(targetBefore, _view.FocusedObservation.Value), Is.False);
            Assert.That(_view.OwnCamera.orthographicSize, Is.EqualTo(ownSize));
            AssertOwnRoute(tasks[routeIndices[0]]);
            Click("Toggle target pane");
            Assert.That(_view.TargetCamera.enabled, Is.False);
            Assert.That(_view.OwnCamera.rect.width, Is.EqualTo(1f));
            AssertOwnFits();
            AssertOwnRoute(tasks[routeIndices[0]]);
            Click("Toggle target pane");
            Assert.That(_view.TargetCamera.enabled, Is.True);
            Assert.That(_view.TargetCamera.rect, Is.EqualTo(targetRect));
            Assert.That(_view.OwnCamera.orthographicSize, Is.EqualTo(ownSize));

            yield return SelectIndex(routeIndices[1]);
            Assert.That(_view.IsBrigadeRouteVisible, Is.False);
            Assert.That(ActiveLines(_own.transform, "Selected registered route"), Is.Empty);
            Click("Toggle selected route");
            AssertOwnRoute(tasks[routeIndices[1]]);
            Assert.That(ActiveLines(_own.transform, "Selected registered route").Single(), Is.SameAs(firstLine));
            while (page < (tasks.Count - 1) / 4)
            {
                Click("Next brigade page");
                page++;
                yield return null;
            }
            Assert.That(ButtonNamed("Next brigade page").interactable, Is.False);
            Assert.That(ButtonNamed("Brigade row 4").gameObject.activeSelf, Is.False);
            AssertOwnRoute(tasks[routeIndices[1]]);

            var nextBoundary = scenario.Capture();
            AssertNoOrderMutation(state, nextBoundary);
            Render(nextBoundary);
            AssertOwnRoute(tasks[routeIndices[1]]);
            Click("Toggle brigade roster");
            Assert.That(_view.IsBrigadeRouteVisible, Is.False);
            Assert.That(ActiveLines(_own.transform, "Selected registered route"), Is.Empty);
            Assert.That(ActiveLines(_own.transform, "Selected brigade"), Is.Empty);
            Assert.That(_view.OwnCamera.rect.y, Is.Zero);
            AssertNoOrderMutation(state, scenario.Capture());

            Click("Toggle brigade roster");
            yield return null;
            var smallerRoster = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.DefendBase,
                TechnicalBattleIntelMode.Unobserved).Capture();
            Render(smallerRoster);
            yield return null;
            Assert.That(_view.SelectedBrigadeId, Is.Null);
            Assert.That(ButtonNamed("Brigade row 1").gameObject.activeSelf, Is.True);
            Assert.That(ButtonNamed("Brigade row 2").gameObject.activeSelf, Is.False);
            Assert.That(ButtonNamed("Previous brigade page").interactable, Is.False);
            Assert.That(ButtonNamed("Next brigade page").interactable, Is.False);
            Assert.That(ButtonNamed("Toggle selected route").interactable, Is.False);
            Assert.That(ActiveLines(_own.transform, "Selected registered route"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator ActualViewReplacesDisclosureAndOwnGridWithoutRetainingForeignOrStaleHitTargets()
        {
            var mixed = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase,
                TechnicalBattleIntelMode.MixedObservations, true).Capture();
            Render(mixed);
            yield return null;
            int ownLayer = LayerMask.NameToLayer(TechnicalBattleCameraRig.OwnLayerName);
            int intelLayer = LayerMask.NameToLayer(TechnicalBattleCameraRig.IntelLayerName);
            Assert.That(_view.OwnCamera.cullingMask & (1 << intelLayer), Is.Zero);
            Assert.That(_view.TargetCamera.cullingMask & (1 << ownLayer), Is.Zero);
            Assert.That(_own.GetComponentsInChildren<Renderer>().All(renderer => renderer.gameObject.layer == ownLayer), Is.True);
            Assert.That(_external.ViewCount, Is.EqualTo(mixed.Owned.ExternalRoster.Participants.Count));
            var report = mixed.Intel.Structures.Single();
            var structure = _intel.GetComponent<ObservedBattleStructureView>();
            Assert.That(_view.TrySelectObservation(report.ParticipantId, false), Is.True);
            Assert.That(structure.Regions, Is.Not.Empty);
            Assert.That(ActiveLines(_intel).All(line => line.gameObject.layer == intelLayer), Is.True);
            Assert.That(_intel.GetComponentsInChildren<ModuleView>(true), Is.Empty);
            Assert.That(_intel.GetComponentsInChildren<BrigadeView>(true), Is.Empty);
            Assert.That(_intel.GetComponentsInChildren<Collider2D>(true), Is.Empty);
            var area = mixed.Intel.Areas.Single();
            Assert.That(_view.TrySelectObservation(area.AreaId, true), Is.True);
            Assert.That(structure.Regions, Is.Empty);
            Assert.That(ActiveLines(_intel).Length, Is.EqualTo(1)); // only disclosed area envelope

            Assert.That(_view.TrySelectObservation(report.ParticipantId, false), Is.True);
            Click("Toggle brigade roster");
            yield return null;
            var routed = mixed.Owned.Bastions.Single().BrigadeTasks.Tasks.Single(task => task.RouteForDisplay != null);
            Assert.That(_view.TrySelectBrigade(routed.BrigadeId), Is.True);
            Assert.That(_view.TrySetBrigadeRouteVisible(true), Is.True);
            AssertOwnRoute(routed);
            var oldModules = _own.ModuleViews.ToArray();
            var oldPassages = _own.PassageViews.ToArray();
            var oldBrigades = _own.BrigadeViews.ToArray();

            var hiddenAssault = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase,
                TechnicalBattleIntelMode.Unobserved).Capture();
            Render(hiddenAssault);
            Assert.That(oldModules.All(item => !item.gameObject.activeSelf), Is.True);
            Assert.That(oldPassages.All(item => !item.gameObject.activeSelf), Is.True);
            Assert.That(oldBrigades.All(item => !item.gameObject.activeSelf), Is.True);
            Assert.That(_view.SelectedBrigadeId, Is.Null);
            Assert.That(ActiveLines(_own.transform, "Selected registered route"), Is.Empty);
            Assert.That(_view.FocusedObservation, Is.Null);
            Assert.That(structure.Regions, Is.Empty);
            Assert.That(ActiveLines(_intel), Is.Empty);
            Assert.That(_view.TrySelectObservation(report.ParticipantId, false), Is.False);
            yield return null;

            var hiddenDefence = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.DefendBase,
                TechnicalBattleIntelMode.Unobserved).Capture();
            Render(hiddenDefence);
            yield return null;
            Assert.That(_own.State.BastionId, Is.EqualTo(hiddenDefence.Owned.Bastions.Single().Bastion.BastionId));
            Assert.That(_own.ModuleViews.Count, Is.EqualTo(_own.State.ModuleCount));
            Assert.That(_view.AvailableObservations, Is.Empty);
            Assert.That(_view.FocusedObservation, Is.Null);
            Assert.That(ActiveLines(_intel), Is.Empty);
            Assert.That(_intel.GetComponentsInChildren<ModuleView>(true), Is.Empty);
            Assert.That(_intel.GetComponentsInChildren<BrigadeView>(true), Is.Empty);
            Assert.That(Object.FindObjectsByType<BastionView>().Length, Is.EqualTo(1));
            Assert.That(ButtonNamed("Previous observation").interactable, Is.False);
            Assert.That(ButtonNamed("Next brigade page").interactable, Is.False);
        }
        [UnityTest]
        public IEnumerator LiveHudPlansWeaponWorkAndExecutesConfirmedPhasesThroughRealButtons()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            var controller = new TechnicalBattleCommandController(scenario, _view);
            _hud = TechnicalBattleHud.Attach(_root.transform, _view, controller);
            Assert.That(TechnicalBattleHud.Attach(_root.transform, _view, controller), Is.SameAs(_hud));
            Assert.Throws<InvalidOperationException>(() => TechnicalBattleHud.Attach(_root.transform, _view));
            yield return null;
            var initial = _view.State;
            var weapons = initial.Owned.Bastions.Single().WeaponRoster.Weapons;
            int loaded = Enumerable.Range(0, weapons.Count).Single(index => weapons[index].HasAmmunitionForDefaultAction);
            OwnedWeaponPresentationState Current() => _view.State.Owned.Bastions.Single().WeaponRoster.Weapons
                .Single(item => item.ModuleId == weapons[loaded].ModuleId && item.MountKey == weapons[loaded].MountKey);

            Assert.That(ButtonNamed("Resolve battle phase").interactable, Is.False);
            Assert.That(ButtonNamed("Begin next battle turn").interactable, Is.False);
            Assert.That(ButtonNamed("Confirm battle plan").interactable, Is.True);
            float closedHeight = _view.OwnCamera.rect.height;
            Click("Toggle weapon roster");
            yield return null;
            Assert.That(_view.OwnCamera.rect.height, Is.LessThan(closedHeight));
            Click("Weapon row " + (loaded + 1));
            Assert.That(_view.TrySetAimPoint(new BattlePosition(43m, 4m)), Is.True);
            Assert.That(ButtonNamed("Queue weapon preparation").interactable, Is.False);
            Assert.That(ButtonNamed("Queue weapon fire").interactable, Is.False);
            Assert.That(ButtonNamed("Queue weapon reload").interactable, Is.False);
            Click("Choose weapon crew");
            Assert.That(ButtonNamed("Queue weapon preparation").interactable, Is.True);
            Assert.That(ButtonNamed("Queue weapon fire").interactable, Is.True);
            Click("Queue weapon preparation");
            var first = _view.State;
            Assert.That(first.OwnWeaponWork.Count, Is.EqualTo(1));
            Assert.That(first.OwnWeaponWork[0].ActionPhase, Is.EqualTo(1));
            Assert.That(first.OwnWeaponWork[0].Kind, Is.EqualTo(TechnicalBattleWeaponWorkKind.Preparation));
            Assert.That(first.OwnWeaponWork[0].Target.HasSameIntent(_view.AimDraft.Target), Is.True);
            Assert.That(Current().Stage, Is.EqualTo(WeaponMountStage.Idle));

            // Competing fire/work is rejected through the actual scenario,
            // not silently applied or substituted by a different action.
            Click("Queue weapon fire");
            Assert.That(_view.State.OwnFirePlan, Is.Empty);
            Assert.That(_view.State.OwnWeaponWork.Single().OrderId, Is.EqualTo(first.OwnWeaponWork.Single().OrderId));
            Click("Cancel own weapon order");
            Assert.That(_view.State.OwnWeaponWork, Is.Empty);
            Click("Queue weapon preparation");
            Click("Choose planned action phase");
            Click("Queue weapon preparation");
            Assert.That(_view.State.OwnWeaponWork.Select(item => item.ActionPhase), Is.EqualTo(new[] { 1, 2 }));
            Click("Next own weapon order");
            Click("Cancel own weapon order");
            Assert.That(_view.State.OwnWeaponWork.Single().ActionPhase, Is.EqualTo(1));
            Click("Queue weapon preparation");
            Assert.That(_view.State.OwnWeaponWork.Count, Is.EqualTo(2));

            Click("Confirm battle plan");
            Assert.That(ButtonNamed("Confirm battle plan").interactable, Is.False);
            Assert.That(ButtonNamed("Cancel own weapon order").interactable, Is.False);
            Assert.That(ButtonNamed("Queue weapon preparation").interactable, Is.False);
            Assert.That(Current().Stage, Is.EqualTo(WeaponMountStage.Idle));
            Click("Resolve battle phase");
            Assert.That(Current().Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Click("Resolve battle phase");
            Assert.That(Current().Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(Current().RemainingRounds, Is.EqualTo(8));
            Assert.That(ButtonNamed("Resolve battle phase").interactable, Is.False);
            Assert.That(ButtonNamed("Begin next battle turn").interactable, Is.True);

            Click("Begin next battle turn");
            Assert.That(_view.TurnNumber, Is.EqualTo(2));
            Assert.That(_view.State.OwnWeaponWork, Is.Empty);
            Assert.That(_view.State.Intel.Contacts.Single().Freshness, Is.EqualTo(BattleContactFreshness.LastKnown));
            Assert.That(_view.WeaponReadiness.Aim, Is.EqualTo(TechnicalBattleAimCheck.Compatible));
            Click("Queue weapon fire");
            var cancelledFire = _view.State.OwnFirePlan.Single().OrderId;
            Click("Cancel own weapon order");
            Assert.That(_view.State.OwnFirePlan, Is.Empty);
            Click("Queue weapon fire");
            var queued = _view.State;
            Assert.That(queued.OwnFirePlan.Single().OrderId, Is.Not.EqualTo(cancelledFire));
            Assert.That(queued.OwnFirePlan.Single().ActionPhase, Is.EqualTo(1));
            Assert.That(queued.OwnFirePlan.Single().BrigadeId, Is.EqualTo(first.OwnWeaponWork.Single().BrigadeId));
            Assert.That(Current().RecordedShotCount, Is.Zero);
            Click("Confirm battle plan");
            Assert.That(Current().RemainingRounds, Is.EqualTo(8));
            Click("Resolve battle phase");
            Assert.That(_view.State.OwnFireOutcomes.Single().Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Fired));
            Assert.That(_view.State.OwnFireOutcomes.Single().OrderId, Is.EqualTo(queued.OwnFirePlan.Single().OrderId));
            Assert.That(Current().RemainingRounds, Is.EqualTo(6));
            Assert.That(Current().RecordedShotCount, Is.EqualTo(1));
            Click("Resolve battle phase");
            Click("Begin next battle turn");
            Assert.That(Current().Stage, Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(_view.State.OwnFireOutcomes, Is.Empty);
            Click("Queue weapon reload");
            Click("Choose planned action phase");
            Click("Queue weapon reload");
            Assert.That(_view.State.OwnWeaponWork.All(item => item.Kind == TechnicalBattleWeaponWorkKind.Reload), Is.True);
            Click("Confirm battle plan");
            Click("Resolve battle phase");
            Assert.That(Current().RemainingReloadPhases, Is.EqualTo(1));
            Click("Resolve battle phase");
            Assert.That(Current().Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(Current().RemainingRounds, Is.EqualTo(6), "Reload work does not create ammunition.");
            Assert.That(Current().RecordedShotCount, Is.EqualTo(1));

            Click("Toggle weapon roster");
            yield return null;
            Assert.That(ButtonNamed("Queue weapon fire").gameObject.activeInHierarchy, Is.False);
            Assert.That(_view.SelectedWeapon, Is.Null);
            var commandPoint = ScreenCenter(ButtonNamed("Begin next battle turn"));
            Assert.That(new TechnicalBattleInputGate().BlocksWorldInput(commandPoint), Is.True);
            Assert.That(_view.OwnCamera.rect.height, Is.EqualTo(closedHeight).Within(0.001f));
            Click("Begin next battle turn");
            Assert.That(_view.TurnNumber, Is.EqualTo(4));
            Assert.That(initial.OwnWeaponWork, Is.Empty);
            Assert.That(initial.Owned.Bastions.Single().WeaponRoster.Weapons[loaded].RemainingRounds, Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator LiveHudDisplaysIndependentWeaponOutcomesThroughRealButtons()
        {
            yield return PresentationTestWait.Localization();
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            var controller = new TechnicalBattleCommandController(scenario, _view);
            _hud = TechnicalBattleHud.Attach(_root.transform, _view, controller);
            yield return null;
            Click("Toggle weapon roster");
            yield return null;

            var own = _view.State.Owned.Bastions.Single();
            var weapons = own.WeaponRoster.Weapons;
            int loaded = Enumerable.Range(0, weapons.Count).Single(i => weapons[i].HasAmmunitionForDefaultAction);
            int empty = Enumerable.Range(0, weapons.Count).Single(i => weapons[i].HasMagazine && weapons[i].LoadedAmmunitionId == null);
            Assert.That(weapons[loaded].MountKey, Is.EqualTo(weapons[empty].MountKey));
            Assert.That(weapons[loaded].ModuleId, Is.Not.EqualTo(weapons[empty].ModuleId));
            OwnedWeaponPresentationState Current(int row) => _view.State.Owned.Bastions
                .Single(item => item.ParticipantId == own.ParticipantId).WeaponRoster.Weapons
                .Single(item => item.ModuleId == weapons[row].ModuleId && item.MountKey == weapons[row].MountKey);

            void SelectAndAim(int row)
            {
                Click("Weapon row " + (row + 1));
                Assert.That(_view.SelectedWeapon, Is.SameAs(Current(row)));
                Assert.That(_view.TrySetAimPoint(new BattlePosition(43m, 4m)), Is.True);
                Click("Choose weapon crew");
            }

            // Both cycles must reach readiness before an empty magazine can be the cause of the skip.
            foreach (int row in new[] { loaded, empty })
            {
                SelectAndAim(row);
                Click("Queue weapon preparation");
                Click("Choose planned action phase");
                Click("Queue weapon preparation");
            }
            Assert.That(_view.State.OwnWeaponWork.Count, Is.EqualTo(4));
            Click("Confirm battle plan");
            Click("Resolve battle phase");
            Assert.That(Current(loaded).Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(Current(empty).Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Click("Resolve battle phase");
            Click("Begin next battle turn");
            Assert.That(Current(loaded).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(Current(empty).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));

            SelectAndAim(loaded);
            Click("Queue weapon fire");
            SelectAndAim(empty);
            Click("Queue weapon fire");
            var orders = _view.State.OwnFirePlan;
            TechnicalBattlePlannedFireState Order(int row) => orders.Single(item =>
                item.SourceParticipantId == own.ParticipantId && item.ModuleId == weapons[row].ModuleId &&
                item.MountKey == weapons[row].MountKey && item.ActionPhase == 1);
            Assert.That(Order(loaded).BrigadeId, Is.Not.EqualTo(Order(empty).BrigadeId));
            Click("Confirm battle plan");
            Assert.That(Current(loaded).RemainingRounds, Is.EqualTo(8));
            Click("Resolve battle phase");
            var resolved = _view.State;
            Assert.That(resolved.Owned.Phase.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(resolved.OwnFireOutcomes.Count, Is.EqualTo(2));
            var outcomes = resolved.OwnFireOutcomes.ToDictionary(item => item.OrderId, item => item.Outcome);
            Assert.That(outcomes[Order(loaded).OrderId], Is.EqualTo(TechnicalBattleFireOutcome.Fired));
            Assert.That(outcomes[Order(empty).OrderId], Is.EqualTo(TechnicalBattleFireOutcome.Skipped));
            Assert.That(Current(loaded).RecordedShotCount, Is.EqualTo(1));
            Assert.That(Current(loaded).RemainingRounds, Is.EqualTo(6));
            Assert.That(Current(empty).RecordedShotCount, Is.Zero);
            Assert.That(Current(empty).Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));

            var status = _hud.OverlayCanvas.GetComponentsInChildren<Text>()
                .Single(item => item.name == "Selected own weapon order");
            string Address(int row) => weapons[row].MountKey +
                " [" + weapons[row].Position.X + "," + weapons[row].Position.Deck + "]";
            string reason = BastionTexts.Ui(UiTextKeys.BattleWeaponEmptyMagazine);
            if (!status.text.Contains(Address(empty)))
                Click("Next own weapon order");
            Assert.That(status.text, Does.Contain(Address(empty)));
            Assert.That(status.text, Does.Contain(BastionTexts.Ui(UiTextKeys.BattleCommandSkipped)));
            Assert.That(status.text, Does.Contain(reason));
            Click("Next own weapon order");
            Assert.That(status.text, Does.Contain(Address(loaded)));
            Assert.That(status.text, Does.Contain(BastionTexts.Ui(UiTextKeys.BattleCommandFired)));
            Assert.That(status.text, Does.Not.Contain(reason));
            Click("Next own weapon order");
            var original = PresentationTestWait.CaptureLanguage();
            try
            {
                Assert.That(BastionTexts.TrySetLanguage(original == "ru" ? "en" : "ru"), Is.True);
                _hud.Refresh();
                Assert.That(status.text, Does.Contain(BastionTexts.Ui(UiTextKeys.BattleWeaponEmptyMagazine)));
                Assert.That(status.text, Does.Not.Contain(reason));
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }
            _hud.Refresh();
            _hud.Refresh();
            Assert.That(_view.State, Is.SameAs(resolved));
            Click("Resolve battle phase");
            Assert.That(_view.State.OwnFireOutcomes.Count, Is.EqualTo(2));
            Assert.That(status.text, Does.Contain(Address(empty)));
            Assert.That(status.text, Does.Contain(reason));
            Assert.That(Current(loaded).RecordedShotCount, Is.EqualTo(1));
            Assert.That(Current(loaded).RemainingRounds, Is.EqualTo(6));
            Assert.That(Current(empty).RecordedShotCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator LiveHudDistinguishesPlanningConflictsFromResolvedWeaponWork()
        {
            yield return PresentationTestWait.Localization();
            var scenario = TechnicalBattleScenario.CreateWeaponExecutionScenario();
            var controller = new TechnicalBattleCommandController(scenario, _view);
            _hud = TechnicalBattleHud.Attach(_root.transform, _view, controller);
            yield return null;
            Click("Toggle weapon roster");
            yield return null;

            var weapons = _view.State.Owned.Bastions.Single().WeaponRoster.Weapons;
            string Row(Func<OwnedWeaponPresentationState, bool> match) =>
                "Weapon row " + (Enumerable.Range(0, weapons.Count).Single(i => match(weapons[i])) + 1);
            var loaded = Row(item => item.HasAmmunitionForDefaultAction);
            var empty = Row(item => item.HasMagazine && item.LoadedAmmunitionId == null);
            var labels = _hud.OverlayCanvas.GetComponentsInChildren<Text>();
            var command = labels.Single(item => item.name == "Battle command status");
            var status = labels.Single(item => item.name == "Selected own weapon order");
            var detail = labels.Single(item => item.name == "Selected weapon detail");
            string needsCrew = BastionTexts.Ui(UiTextKeys.BattleReadinessAssignCrew);
            void PrepareLoaded()
            {
                Click(loaded);
                Assert.That(detail.text, Does.Contain(needsCrew));
                Assert.That(_view.TrySetAimPoint(new BattlePosition(43m, 4m)), Is.True);
                Click("Choose weapon crew");
                Assert.That(detail.text, Does.Not.Contain(needsCrew));
                Click("Queue weapon preparation");
            }

            PrepareLoaded();
            var work = _view.State.OwnWeaponWork.Single();
            Click("Queue weapon preparation");
            Assert.That(command.text, Does.Contain(BastionTexts.EnumLabel(TechnicalBattlePlanningFailure.DuplicateMount)));
            Assert.That(_view.State.OwnWeaponWork.Single().OrderId, Is.EqualTo(work.OrderId));
            Click("Confirm battle plan");
            string applied = BastionTexts.Ui(UiTextKeys.BattleWorkApplied);
            Assert.That(_view.State.OwnWeaponWork.Single().Result, Is.Null);
            Assert.That(status.text, Does.Not.Contain(applied));
            Click("Resolve battle phase");
            Assert.That(_view.State.OwnWeaponWork.Single().Result.WasCommitted, Is.True);
            Assert.That(status.text, Does.Contain(applied));
            string aiming = BastionTexts.Ui(UiTextKeys.BattleReadinessAiming) + " 0/1";
            Assert.That(ButtonNamed(loaded).GetComponentInChildren<Text>().text, Does.Contain(aiming));
            Click(empty);
            Assert.That(ButtonNamed(loaded).GetComponentInChildren<Text>().text, Does.Contain(aiming));
            Assert.That(ButtonNamed(empty).GetComponentInChildren<Text>().text, Does.Not.Contain(aiming));
            Click("Resolve battle phase");
            Click("Begin next battle turn");

            // Both orders can be planned while aiming. The first finishes aiming at this target.
            PrepareLoaded();
            Click("Choose planned action phase");
            Click("Queue weapon preparation");
            Click("Confirm battle plan");
            Click("Resolve battle phase");
            Assert.That(status.text, Does.Contain(applied));
            Click("Next own weapon order");
            var pending = _view.State.OwnWeaponWork.Single(item => item.ActionPhase == 2);
            Assert.That(pending.Result, Is.Null);
            Assert.That(status.text, Does.Not.Contain(applied));
            Click("Resolve battle phase");
            var resolved = _view.State;
            var failure = resolved.OwnWeaponWork.Single(item => item.OrderId == pending.OrderId).Result;
            const WeaponMountPreparationFailureReason reason = WeaponMountPreparationFailureReason.MountUnavailable;
            Assert.That(failure, Is.Not.Null);
            Assert.That(failure.OrderId, Is.EqualTo(pending.OrderId));
            Assert.That(failure.ActionPhase, Is.EqualTo(2));
            Assert.That(failure.WasCommitted, Is.False);
            Assert.That(failure.PreparationFailureReason, Is.EqualTo(reason));
            Assert.That(status.text, Does.Contain(BastionTexts.Ui(UiTextKeys.BattleCommandSkipped)));
            string original = PresentationTestWait.CaptureLanguage();
            string message = BastionTexts.EnumLabel(reason);
            Assert.That(status.text, Does.Contain(message));
            try
            {
                Assert.That(BastionTexts.TrySetLanguage(original == "ru" ? "en" : "ru"), Is.True);
                _hud.Refresh();
                Assert.That(status.text, Does.Contain(BastionTexts.EnumLabel(reason)).And.Not.Contain(message));
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }
            _hud.Refresh();
            Assert.That(status.text, Does.Contain(message));
            Click("Next own weapon order");
            Assert.That(status.text, Does.Contain(applied).And.Not.Contain(message));
            Assert.That(_view.State, Is.SameAs(resolved));
            Assert.That(pending.Result, Is.Null);
        }

        [UnityTest]
        public IEnumerator LiveHudShowsForecastAndResolvedPathsWithoutReplayingThePhase()
        {
            yield return PresentationTestWait.Localization();
            var scenario = TechnicalBattleScenario.CreateDeliveryScenario();
            var controller = new TechnicalBattleCommandController(scenario, _view);
            _hud = TechnicalBattleHud.Attach(_root.transform, _view, controller);
            // Both masked panes and the overview need a renderer even before the first aim.
            var paths = _hud.OverlayCanvas.GetComponentsInChildren<TechnicalBattleTrajectoryGraphic>(true);
            Assert.That(paths.Length, Is.EqualTo(3));
            foreach (var path in paths)
                Assert.That(path.GetComponent<CanvasRenderer>() != null, Is.True, path.transform.parent.name);
            yield return null;
            Click("Toggle weapon roster");
            yield return null; // Let Unity render the newly active rows before the first raycast.
            var roster = _view.OwnBastion.WeaponRoster.Weapons;
            Click("Weapon row " + (1 + Enumerable.Range(0, roster.Count).Single(i => roster[i].HasMagazine)));
            Assert.That(_view.TrySetAimPoint(new BattlePosition(45m, 5m)), Is.True);
            _hud.Refresh();
            yield return null;
            Canvas.ForceUpdateCanvases();
            var canvas = _hud.OverlayCanvas;
            var graphics = canvas.GetComponentsInChildren<TechnicalBattleTrajectoryGraphic>();
            Assert.That(graphics.Length, Is.EqualTo(2));
            foreach (var graphic in graphics)
            {
                Assert.That(graphic.raycastTarget, Is.False);
                Assert.That(graphic.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0));
            }
            var legend = canvas.GetComponentsInChildren<Text>().Single(t => t.name == "Trajectory legend");
            Assert.That(legend.text, Does.Contain(BastionTexts.Ui(UiTextKeys.BattleForecast))
                .And.Contain(BastionTexts.EnumLabel(TechnicalBattleForecastKind.PossibleProtection)));
            Assert.That(legend.raycastTarget, Is.False);

            Click("Choose weapon crew");
            Click("Queue weapon preparation");
            Click("Choose planned action phase");
            Click("Queue weapon preparation");
            Click("Confirm battle plan");
            Assert.That(legend.gameObject.activeInHierarchy, Is.False);
            Click("Resolve battle phase");
            Click("Resolve battle phase");
            Click("Begin next battle turn");
            Click("Queue weapon fire");
            Click("Confirm battle plan");
            Click("Resolve battle phase");
            var launch = _view.State;
            Assert.That(launch.LastDelivery.Traces, Has.Count.EqualTo(2));
            var overview = canvas.GetComponentsInChildren<TechnicalBattleTrajectoryGraphic>()
                .Single(g => g.transform.parent.name == "Delivery overview");
            Assert.That(overview.raycastTarget, Is.False);
            Assert.That(legend.text, Does.Contain(BastionTexts.EnumLabel(TechnicalBattleDeliveryStatus.InFlight))
                .And.Contain("×2").And.Not.Contain(BastionTexts.Ui(UiTextKeys.BattleForecast)));
            Click("Toggle weapon roster");
            Click("Toggle target pane");
            Assert.That(legend.gameObject.activeInHierarchy, Is.False);
            Click("Toggle target pane");
            Assert.That(legend.gameObject.activeInHierarchy, Is.True);
            string original = PresentationTestWait.CaptureLanguage();
            try
            {
                foreach (string code in new[] { "ru", "en" })
                {
                    Assert.That(BastionTexts.TrySetLanguage(code), Is.True);
                    _hud.Refresh();
                    _hud.Refresh();
                    Assert.That(legend.text, Does.Contain(BastionTexts.Ui(UiTextKeys.BattleObservedStep))
                        .And.Contain(BastionTexts.EnumLabel(TechnicalBattleDeliveryStatus.InFlight)));
                    Assert.That(_view.State, Is.SameAs(launch));
                    Assert.That(canvas.GetComponentsInChildren<TechnicalBattleTrajectoryGraphic>(),
                        Is.EquivalentTo(graphics.Concat(new[] { overview })));
                }
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }

            Click("Resolve battle phase");
            Click("Begin next battle turn");
            Assert.That(legend.text, Does.Contain("2/2"));
            // This phase step (-3 to 27) is between the normal close-up views.
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(overview.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0));
            Click("Confirm battle plan");
            Click("Resolve battle phase");
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(legend.text, Does.Contain("3/1")
                .And.Contain(BastionTexts.EnumLabel(TechnicalBattleDeliveryStatus.Stopped))
                .And.Contain(BastionTexts.Ui(UiTextKeys.BattlePathContacts) + " 2"));
            var target = graphics.Single(g => g.transform.parent.name == "Target trajectory pane");
            Assert.That(target.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0));
            Assert.That(_view.State.LastDelivery.Traces.Select(t => t.Id),
                Is.EquivalentTo(launch.LastDelivery.Traces.Select(t => t.Id)));
            Click("Resolve battle phase");
            Assert.That(legend.gameObject.activeInHierarchy, Is.False);
            Assert.That(canvas.GetComponentsInChildren<TechnicalBattleTrajectoryGraphic>(), Is.Empty);
            Assert.That(_view.OwnBastion.WeaponRoster.Weapons.Single(w => w.HasMagazine).RemainingRounds,
                Is.EqualTo(6));
        }

        [UnityTest]
        public IEnumerator LiveHudRecallsEachGunsOwnAimAndShowsOverlappingRecovery()
        {
            yield return PresentationTestWait.Localization();
            var scenario = TechnicalBattleScenario.CreateIndependentWeaponScenario();
            var controller = new TechnicalBattleCommandController(scenario, _view);
            _hud = TechnicalBattleHud.Attach(_root.transform, _view, controller);
            yield return null;
            Click("Toggle weapon roster");
            yield return null;

            var initial = _view.State.Owned.Bastions.Single().WeaponRoster.Weapons;
            string Row(int duration) => "Weapon row " + (1 + Enumerable.Range(0, initial.Count)
                .Single(i => initial[i].HasMagazine && initial[i].PreparationPhases == duration));
            string Caption(int duration) => ButtonNamed(Row(duration)).GetComponentInChildren<Text>().text;
            var fast = new BattlePosition(43.125m, 4.375m);
            var slow = new BattlePosition(42.625m, 3.875m);
            void BothPhases(string button)
            {
                Click(button);
                Click("Choose planned action phase");
                Click(button);
            }
            void ResolveFirst()
            {
                Click("Confirm battle plan");
                Click("Resolve battle phase");
            }
            void FinishTurn()
            {
                Click("Resolve battle phase");
                Click("Begin next battle turn");
            }
            void Recall(int duration, BattlePosition expected)
            {
                Click(Row(duration));
                Assert.That(_view.AimDraft, Is.Null);
                var before = _view.State;
                Click("Recall weapon aim");
                Assert.That(_view.State, Is.SameAs(before));
                Assert.That(_view.AimDraft.Target.Point, Is.EqualTo(expected));
                Assert.That(ButtonNamed("Recall weapon aim").interactable, Is.False);
                Click("Choose weapon crew");
            }

            foreach (int duration in new[] { 2, 1 })
            {
                Click(Row(duration));
                Assert.That(ButtonNamed("Recall weapon aim").interactable, Is.False);
                Assert.That(_view.TrySetAimPoint(duration == 1 ? fast : slow), Is.True);
                Click("Choose weapon crew");
                BothPhases("Queue weapon preparation");
            }
            ResolveFirst();
            Assert.That(Caption(1), Does.Contain(BastionTexts.Ui(UiTextKeys.BattleReadinessAiming) + " 0/1"));
            Assert.That(Caption(2), Does.Contain(BastionTexts.Ui(UiTextKeys.BattleReadinessPreparing)));
            FinishTurn();

            Recall(2, slow);
            BothPhases("Queue weapon preparation");
            Recall(1, fast);
            Click("Choose planned action phase");
            Click("Queue weapon fire");
            ResolveFirst();
            Assert.That(_view.SelectedWeapon.RemainingRounds, Is.EqualTo(6));
            Assert.That(Caption(2), Does.Contain(BastionTexts.Ui(UiTextKeys.BattleReadinessAiming)));
            FinishTurn();

            Click("Queue weapon reload");
            Recall(2, slow);
            Click("Queue weapon fire");
            ResolveFirst();
            Assert.That(_view.SelectedWeapon.RemainingRounds, Is.EqualTo(6));
            Assert.That(ButtonNamed("Recall weapon aim").interactable, Is.False);
            string reload = BastionTexts.Ui(UiTextKeys.BattleReadinessReload);
            string cooldown = BastionTexts.Ui(UiTextKeys.BattleReadinessCooldown);
            Assert.That(Caption(1), Does.Contain(reload).And.Not.Contain(cooldown));
            Assert.That(Caption(2), Does.Contain(reload + ": 1").And.Contain(cooldown + ": 2"));
            FinishTurn();
            Assert.That(Caption(2), Does.Contain(cooldown + ": 1"));

            // The second reload is now redundant. A reload has no target line to carry its reason.
            BothPhases("Queue weapon reload");
            ResolveFirst();
            Click("Next own weapon order");
            Click("Resolve battle phase");
            var status = _hud.OverlayCanvas.GetComponentsInChildren<Text>()
                .Single(item => item.name == "Selected own weapon order");
            Assert.That(status.text, Does.Contain(BastionTexts.EnumLabel(WeaponMountReloadFailureReason.MountNotReloading)));
            var totals = _hud.OverlayCanvas.GetComponentsInChildren<Text>()
                .Single(item => item.name == "Own fire outcome count");
            Assert.That(totals.text, Does.Contain(BastionTexts.Ui(UiTextKeys.BattleOrdersCompleted) + ": 1")
                .And.Contain(BastionTexts.Ui(UiTextKeys.BattleCommandSkipped) + ": 1"));
            Assert.That(_view.State.OwnFireOutcomes, Is.Empty);
            Assert.That(_view.SelectedWeapon.RemainingRounds, Is.EqualTo(6));
        }

    }
}
