#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.PlayModeTests
{
    // This scene deliberately stays out of the player's build list.
    public sealed class FirstMarchTests
    {
        private BastionMarchDemo _view;
        private string _original;
        private string _output;
        private const string PathToScene = "Assets/BastionMarch/Scenes/BastionMarchDemo.unity";

        [UnitySetUp]
        public IEnumerator OpenScene()
        {
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(PathToScene,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return PresentationTestWait.Operation("FirstMarch scene",()=> load.isDone,
                ()=>SceneManager.GetActiveScene().path==PathToScene,()=>SceneManager.GetActiveScene().path);
            yield return PresentationTestWait.Localization();
            _original = PresentationTestWait.CaptureLanguage();
            _view = PresentationTestWait.FindUnique<BastionMarchDemo>();
            Assert.That(_view,Is.Not.Null);
            yield return PresentationTestWait.Operation("FirstMarch state",()=>_view.Ready,
                ()=>_view.Status.CanMarch,()=>_view.name);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator CloseScene()
        {
            if (!string.IsNullOrEmpty(_original)) BastionTexts.TrySetLanguage(_original);
            var active = SceneManager.GetActiveScene();
            if (active.path == PathToScene)
            {
                var empty = SceneManager.CreateScene("FirstMarchCleanup");
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(active);
            }
            yield return null;
        }

        private Button Command(string key) => _view.GetComponentsInChildren<Button>(true)
            .Single(button=>button.name=="Command "+key);

        private void Press(string key)
        {
            var button=Command(key);
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(),Is.True,key);
            Assert.That(EventSystem.current,Is.Not.Null);
            var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
            ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerClickHandler);
        }


        [UnityTest]
        public IEnumerator RoadHasIndependentSuspensionAndMovingTreadsOnAllThreeStations()
        {
            Assert.That(_view.TrackCount, Is.EqualTo(3));
            Assert.That(_view.RoadWheelCount, Is.EqualTo(20));
            Assert.That(_view.LinkCount, Is.GreaterThan(200));
            var parts = _view.GetComponentsInChildren<Transform>();
            var wheels = parts.Where(p => p.name.StartsWith("March wheel ")).ToArray();
            Assert.That(wheels, Has.Length.EqualTo(20));
            var chain = parts.First(t => t.name == "March links").GetComponent<MeshFilter>().sharedMesh;
            var atRest = chain.vertices;
            var angle = wheels[0].localRotation;
            Press("forward");
            _view.AdvancePlayback(3.2);
            Assert.That(_view.Travel, Is.GreaterThan(10));
            Assert.That(Quaternion.Angle(angle,wheels[0].localRotation), Is.GreaterThan(.1f));
            Assert.That(chain.vertices, Is.Not.EqualTo(atRest));
            float separation = 0;
            for (int i = 0; i < 30; i++)
            {
                _view.AdvancePlayback(.1);
                separation = Mathf.Max(separation, wheels.Max(w => w.localPosition.y)-wheels.Min(w => w.localPosition.y));
            }
            Assert.That(separation, Is.GreaterThan(.16f));
            _view.AdvancePlayback(12);
            Assert.That(_view.Pitch, Is.InRange(2f,5.75f));
            _view.AdvancePlayback(13);
            Assert.That(_view.Pitch, Is.InRange(-5.75f,-2f));
            Press("pause");
            var x = _view.Travel;
            yield return null;
            Assert.That(_view.Travel, Is.EqualTo(x));
        }

        [UnityTest]
        public IEnumerator SameOrderAcrossFrameRatesAndInspectionDoesNotSpendASecondPhase()
        {
            Press("forward");
            for (int i = 0; i < 293; i++) _view.AdvancePlayback(1d/30);
            Press("pause");
            var s = _view.Scenario;
            var plan = s.Habitation;
            float position = _view.Travel;
            var fuel = s.Battery.FuelUnits;
            Press("living");
            Press("detail");
            Press("posts");
            Press("language");
            yield return null;
            Assert.That(_view.Travel, Is.EqualTo(position));
            Assert.That(_view.Scenario, Is.SameAs(s));
            Assert.That(s.Habitation, Is.SameAs(plan));
            Assert.That(s.Battery.FuelUnits, Is.EqualTo(fuel));
            Press("reset");
            Press("forward");
            for (int i = 0; i < 1172; i++) _view.AdvancePlayback(1d/120);
            Assert.That(_view.Scenario.Phase, Is.EqualTo(s.Phase));
            Assert.That(_view.Scenario.Distance, Is.EqualTo(s.Distance));
            Assert.That(_view.Travel, Is.EqualTo(position).Within(.0001f));
            Assert.That(_view.Scenario.Battery.FuelUnits, Is.EqualTo(fuel));
            Assert.That(_view.Scenario.Crew.Assignments.Select(a=>a.Current?.Position),
                Is.EqualTo(s.Crew.Assignments.Select(a=>a.Current?.Position)));
        }

        [UnityTest]
        public IEnumerator FiniteOrdersPauseAfterRequestedNumberAndBrakingCompletes()
        {
            Press("duration");
            Press("duration");
            Assert.That(_view.Duration, Is.EqualTo(4));
            Press("forward");
            _view.AdvancePlayback(12);
            Assert.That(_view.Scenario.Phase, Is.EqualTo(4));
            Assert.That(_view.Playing, Is.False);
            Assert.That(_view.Scenario.Speed, Is.Positive);
            Press("hold");
            _view.AdvancePlayback(12);
            Assert.That(_view.Scenario.Speed, Is.Zero);
            Assert.That(_view.Playing, Is.False);
            Press("step");
            Assert.That(_view.Scenario.Last.End, Is.EqualTo(_view.Scenario.Last.Start));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RefitRemovesActualEquipmentAndDeniesAnIncompleteVehicle()
        {
            var s = _view.Scenario;
            Press("posts");
            Press("refit");
            Assert.That(s.Battery.Helm, Is.Null);
            Assert.That(_view.Status.CanMarch, Is.False);
            Press("forward");
            _view.AdvancePlayback(2);
            Assert.That(s.Distance, Is.Zero);
            Press("refit");
            Assert.That(_view.Status.CanMarch, Is.True);
            _view.Inspect(s.Battery.Drives.Last().Position);
            Press("refit");
            Assert.That(_view.TrackCount, Is.EqualTo(2));
            Assert.That(_view.Status.AvailableHorsePower, Is.EqualTo(2400));
            Press("refit");
            Assert.That(_view.TrackCount, Is.EqualTo(3));
            _view.Inspect(s.Battery.Automation.Position);
            Press("refit");
            Assert.That(_view.Status.Automatic, Is.False);
            Assert.That(_view.Status.CanFire, Is.True);
            Press("refit");
            Assert.That(_view.Status.Automatic, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CrewOrdersSurviveViewChangesAndCanBeReleased()
        {
            var s = _view.Scenario;
            Press("posts");
            var driver = _view.Team;
            _view.Inspect(s.Battery.Radio.Position);
            Press("assign");
            Assert.That(driver.PlayerPriority, Is.True);
            Press("living");
            Assert.That(_view.GetComponentsInChildren<SpriteRenderer>().Any(a => a.name.StartsWith("Watch ")), Is.False);
            Press("step");
            Assert.That(driver.Current, Is.SameAs(s.Battery.Headquarters));
            Press("step");
            Press("step");
            Assert.That(driver.Current, Is.SameAs(s.Battery.Radio));
            Assert.That(driver.Working, Is.True);
            Press("posts");
            Press("release");
            Assert.That(driver.PlayerPriority, Is.False);
            Press("step");
            Press("step");
            Press("step");
            Assert.That(driver.Current, Is.SameAs(s.Battery.Helm));
            Assert.That(driver.Working, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EmergencyPatchRestoresOnlyASlowWithdrawalAndDisableReleasesPlayback()
        {
            var s = _view.Scenario;
            Press("forward");
            _view.AdvancePlayback(8);
            Press("damage");
            Assert.That(s.Crew.Panicked, Is.True);
            Assert.That(_view.Status.CanMarch, Is.False);
            _view.AdvancePlayback(6);
            Assert.That(s.Crew.IsPatched(s.Battery.Helm), Is.True);
            Assert.That(s.Speed, Is.Zero);
            decimal at = s.Distance;
            Press("forward");
            _view.AdvancePlayback(2);
            Assert.That(s.Distance, Is.GreaterThan(at));
            Assert.That(s.Speed, Is.EqualTo(FirstMarchScenario.WithdrawalSpeed));
            Press("reverse");
            _view.AdvancePlayback(5);
            Assert.That(s.Distance, Is.LessThan(at));
            Assert.That(-s.Speed, Is.LessThanOrEqualTo(FirstMarchScenario.WithdrawalSpeed));
            int phase = s.Phase;
            _view.enabled = false;
            yield return null;
            Assert.That(s.Phase, Is.EqualTo(phase));
            _view.enabled = true;
            Press("reset");
            Assert.That(_view.Scenario.Crew.SlowOnly, Is.False);
            Assert.That(_view.Status.CanMarch, Is.True);
        }

        [UnityTest]
        public IEnumerator RenderMarchEvidenceAndVerifyBothLanguages()
        {
            _output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Library","BastionMarch","FirstMarch",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)));
            Directory.CreateDirectory(_output);
            Debug.Log("First March frames: "+_output);
            IEnumerator Frame(string label, int w=1920, int h=1080) =>
                ShowcaseRecording.Frame(_view.ViewCamera, _output, label, w, h);
            foreach (var language in new[] { "en", "ru" })
            {
                BastionTexts.TrySetLanguage(language);
                yield return null;
                Press("posts");
                foreach (var module in _view.Scenario.Battery.Hull.Modules)
                {
                    _view.Inspect(module.Position);
                    string name = BastionTexts.ModuleName(module.Definition.NameLocalizationKey);
                    Assert.That(name, Is.Not.Empty.And.Not.Contains("module."));
                    Assert.That(_view.GetComponentsInChildren<Text>().All(t =>
                        !string.IsNullOrEmpty(t.text) && !t.text.Contains("march.") && !t.text.Contains("{")), Is.True, name);
                }
            }
            Press("reset");
            yield return Frame("01-start",1280,720);
            Press("forward");
            _view.AdvancePlayback(3.65);
            Press("pause");
            _view.ToggleHud();
            _view.SetCamera(new Vector2(42,-1.05f), 4.0f);
            yield return Frame("02-suspension");
            _view.Fit();
            PressWhenVisible("pause");
            _view.AdvancePlayback(14.55);
            Press("pause");
            _view.ToggleHud();
            yield return Frame("03-ascent");
            _view.ToggleHud();
            Press("posts");
            yield return Frame("04-watch");
            _view.SetCamera(new Vector2(30,4.87f), 4.1f);
            _view.ToggleHud();
            yield return Frame("05-bridge");
            _view.ToggleHud();
            _view.Fit();
            Press("living");
            yield return Frame("06-living");
            Press("outer");
            Press("pause");
            _view.AdvancePlayback(13);
            Press("pause");
            yield return Frame("07-descent");
            Press("posts");
            Press("damage");
            yield return Frame("08-alarm",1280,720);
            Press("pause");
            _view.AdvancePlayback(6);
            Press("language");
            yield return Frame("09-patched-en",1280,720);
            Press("language");
            Press("reset");
            Press("posts");
            Press("refit");
            yield return Frame("10-no-helm");
            if (Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_MARCH")=="1")
                yield return ShowcaseRecording.March(_view,_output);

            void PressWhenVisible(string key)
            {
                if (!_view.HudVisible) _view.ToggleHud();
                Press(key);
            }
        }
    }
}
#endif
