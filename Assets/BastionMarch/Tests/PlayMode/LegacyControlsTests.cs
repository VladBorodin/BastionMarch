#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.Localization;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    // One profile lives through each sequence of real scene loads.
    public sealed class LegacyControlsTests
    {
        private Keyboard _keyboard, _oldKeyboard;
        private Mouse _mouse, _oldMouse;
        private string _scene;
        private System.IDisposable _profile;

        [SetUp]
        public void Prepare()
        {
            _profile = new SceneInputProfile();
            _oldKeyboard = Keyboard.current;
            _oldMouse = Mouse.current;
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            var active = SceneManager.GetActiveScene();
            if (active.path == _scene)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("LegacyControlsCleanup"));
                yield return SceneManager.UnloadSceneAsync(active);
            }
            InputSystem.RemoveDevice(_keyboard);
            InputSystem.RemoveDevice(_mouse);
            _oldKeyboard?.MakeCurrent();
            _oldMouse?.MakeCurrent();
            _profile.Dispose();
            yield return null;
        }

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator Open(string name)
        {
            _scene = "Assets/BastionMarch/Scenes/" + name + ".unity";
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(_scene,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return PresentationTestWait.Operation(name, () => load.isDone,
                () => SceneManager.GetActiveScene().path == _scene, () => SceneManager.GetActiveScene().path);
            yield return PresentationTestWait.Localization();
            yield return null;
            Assert.IsNotNull(PresentationTestWait.FindUnique<GameSettingsPanel>(), name);
            yield return Tap(Key.F10);
            Assert.IsTrue(GameInput.MenuOpen, name);
            yield return Tap(Key.T);
            yield return Tap(Key.Escape);
            Assert.IsFalse(GameInput.MenuOpen, name);
        }

        private static void Bind(GameCommand command, string token) =>
            Assert.AreEqual(BindResult.Applied, GameInput.Bind(command, token, out _));

        private static void CheckShaft(Component view, bool cutaway)
        {
            bool Active(string name) => view.GetComponentsInChildren<Transform>().Any(t => t.name == name);
            Assert.AreEqual(cutaway, Active("Cargo shaft section"));
            Assert.AreEqual(!cutaway, Active("Freight corridor"));
        }

        [UnityTest]
        public IEnumerator LiftBindingSurvivesSceneChangesAndSwitchesBothAccommodationViews()
        {
            Bind(GameCommand.Lift, "T");
            yield return Open("BastionPrototype");
            var hull = PresentationTestWait.FindUnique<BastionView>();
            Assert.IsTrue(hull.ShowCargoShaftCutaway);
            yield return Tap(Key.V);
            Assert.IsTrue(hull.ShowCargoShaftCutaway);
            yield return Tap(Key.T);
            Assert.IsFalse(hull.ShowCargoShaftCutaway);

            yield return Open("BastionShowcase");
            var stand = PresentationTestWait.FindUnique<BastionShowcase>();
            yield return Tap(Key.Tab);
            CheckShaft(stand, true);
            stand.InspectPhase(1);
            int phase = stand.PreviewPhase;
            yield return Tap(Key.T);
            Assert.AreEqual(phase, stand.PreviewPhase);
            CheckShaft(stand, false);
            yield return Tap(Key.B);
            CheckShaft(stand, false);
            yield return Tap(Key.T);
            CheckShaft(stand, true);
            Assert.IsTrue(stand.Living);

            foreach (string scene in new[] { "BastionMarchDemo", "BastionConvoy" })
            {
                yield return Open(scene);
                var march = PresentationTestWait.FindUnique<BastionMarchDemo>();
                yield return Tap(Key.Digit2);
                Assert.AreEqual(MarchView.Posts, march.View);
                CheckShaft(march, true);
                yield return Tap(Key.T);
                CheckShaft(march, false);
                yield return Tap(Key.Digit3);
                Assert.AreEqual(MarchView.Living, march.View);
                CheckShaft(march, false);
                Bind(GameCommand.Lift, "Y");
                yield return null;
                var button = march.GetComponentsInChildren<Button>()
                    .Single(b => b.name == (march.InConvoy ? "Command cLift" : "Command lift"));
                Assert.That(button.GetComponentInChildren<Text>().text, Does.Contain("Y"));
                yield return Tap(Key.T);
                CheckShaft(march, false);
                yield return Tap(Key.Y);
                CheckShaft(march, true);
                Bind(GameCommand.Lift, "T");
            }
        }

        [UnityTest]
        public IEnumerator ManeuverTitleAndMagazineFireCommandHaveDistinctLabels()
        {
            yield return Open("BastionManeuver");
            yield return Tap(Key.B);
            string language = BastionTexts.CurrentLanguageCode;
            try
            {
                foreach (var code in new[] { "ru", "en" })
                {
                    Assert.IsTrue(BastionTexts.TrySetLanguage(code));
                    yield return null;
                    Assert.That(BastionTexts.Ui("arty.drill"),
                        Does.Contain(code == "ru" ? "ПРИСТРЕЛКА" : "CALIBRATION"));
                    var range = PresentationTestWait.FindUnique<BastionArtillery>();
                    var label = range.GetComponentsInChildren<Button>(true)
                        .Single(b => b.name == "Command bDrill").GetComponentInChildren<Text>(true);
                    Assert.That(label.text, Is.EqualTo(code == "ru" ? "Учебный поджог погреба" : "Ignite magazine drill"));
                }
            }
            finally { BastionTexts.TrySetLanguage(language); }
        }

        [UnityTest]
        public IEnumerator AlternateKeysNavigateDuelAndArtilleryWithoutStartingANewTurn()
        {
            Bind(GameCommand.Issue, "T");
            Bind(GameCommand.ZoomIn, "U");
            foreach (string scene in new[] { "BastionDuel", "BastionArtillery", "BastionManeuver" })
            {
                yield return Open(scene);
                var duel = PresentationTestWait.FindUnique<BastionDuel>();
                var range = PresentationTestWait.FindUnique<BastionArtillery>();
                Assert.IsTrue(duel != null || range != null);
                Assert.IsTrue(duel ? duel.Planning : range.Planning);
                var camera = duel ? duel.ViewCamera : range.ViewCamera;
                yield return Tap(Key.Enter);
                Assert.IsTrue(duel ? duel.Range.Last == null : range.Battle.Last == null);
                yield return Tap(Key.H);
                float size = camera.orthographicSize;
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = camera.pixelRect.center });
                yield return null;
                yield return Tap(Key.U);
                Assert.That(camera.orthographicSize, Is.LessThan(size), scene);
                yield return Tap(Key.Home);
                Assert.That(camera.orthographicSize, Is.EqualTo(size).Within(.0001f), scene);
                yield return Tap(Key.H);
                if (range)
                {
                    yield return Tap(Key.Digit2);
                    CheckShaft(range, true);
                    var button = range.GetComponentsInChildren<Button>().Single(b => b.name == "Command aLift");
                    Assert.IsTrue(button.IsInteractable());
                    button.onClick.Invoke();
                    CheckShaft(range, false);
                    Assert.IsNull(range.Battle.Last);
                    Assert.IsFalse(range.FollowScout);
                }
                else
                {
                    yield return Tap(Key.T);
                    Assert.IsNotNull(duel.Range.Last);
                }
            }
        }

        [UnityTest]
        public IEnumerator TechnicalBattleAndRangeUseReboundPointerAndRespectSettings()
        {
            Bind(GameCommand.Select, "T");
            yield return Open("TechnicalBattle");
            Assert.IsNotNull(PresentationTestWait.FindUnique<TechnicalBattleSceneView>());
            Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimDragArea), Does.Contain("T").And.Not.Contains("[key:"));

            yield return Open("BastionArtillery");
            var range = PresentationTestWait.FindUnique<BastionArtillery>();
            var plot = range.GetComponentsInChildren<Graphic>().Single(t => t.name == "Firing coordinates");
            var rect = plot.rectTransform;
            var center = RectTransformUtility.WorldToScreenPoint(range.ViewCamera, rect.TransformPoint(rect.rect.center));
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = center });
            yield return null;
            yield return Tap(Key.T);
            Assert.AreEqual(800m, range.Order.X);
            Assert.IsNull(range.Battle.Last);
        }
    }
}
#endif
