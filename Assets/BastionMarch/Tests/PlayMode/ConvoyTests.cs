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
    public sealed class ConvoyTests
    {
        private BastionMarchDemo _view;
        private string _original;
        private string _output;
        private const string PathToScene = "Assets/BastionMarch/Scenes/BastionConvoy.unity";

        [UnitySetUp]
        public IEnumerator OpenScene()
        {
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(PathToScene,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return PresentationTestWait.Operation("Convoy scene",()=> load.isDone,
                ()=>SceneManager.GetActiveScene().path==PathToScene,()=>SceneManager.GetActiveScene().path);
            yield return PresentationTestWait.Localization();
            _original = PresentationTestWait.CaptureLanguage();
            _view = PresentationTestWait.FindUnique<BastionMarchDemo>();
            Assert.That(_view,Is.Not.Null);
            yield return PresentationTestWait.Operation("Convoy state",()=>_view.Ready,
                ()=>_view.Status.CanMarch,()=>_view.name);
            yield return null;
            Assert.That(_view.InConvoy, Is.True);
        }

        [UnityTearDown]
        public IEnumerator CloseScene()
        {
            if (!string.IsNullOrEmpty(_original)) BastionTexts.TrySetLanguage(_original);
            var active = SceneManager.GetActiveScene();
            if (active.path == PathToScene)
            {
                var empty = SceneManager.CreateScene("ConvoyCleanup");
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
        public IEnumerator ViewerUsesNoBattleTokensOrResourcesEvenAtArrival()
        {
            var s = _view.Scenario;
            var plan = s.Habitation;
            int kits = s.Crew.RepairKits;
            Assert.That(_view.TrackCount, Is.EqualTo(3));
            Assert.That(s.TryAdvance(1, MarchOrder.Forward), Is.False);
            _view.Issue(MarchOrder.Reverse);
            _view.Step();
            _view.CycleDuration();
            Assert.That(_view.Duration, Is.Zero);
            Assert.That(_view.Assign(false) || _view.Refit() || _view.DamageOrPrioritize(), Is.False);
            Press("cPause");
            float old = _view.Travel;
            _view.AdvancePlayback(10);
            Assert.That(_view.Travel, Is.EqualTo(old));
            Press("cPause");
            _view.AdvancePlayback(12);
            Assert.That(_view.Travel, Is.GreaterThan(old));
            old = _view.Travel;
            Press("cScree");
            Assert.That(_view.Survey.Route, Is.EqualTo(ConvoyRoute.Quarry));
            Assert.That(_view.Travel, Is.EqualTo(old));
            Press("cRoad");
            Assert.That(_view.Travel, Is.Zero);
            _view.AdvancePlayback(900);
            Assert.That(_view.Playing, Is.False);
            Assert.That(_view.Travel, Is.EqualTo(FirstMarchRoad.End));
            Press("cReplay");
            Assert.That(_view.Playing, Is.True);
            Assert.That(_view.Travel, Is.Zero);
            Assert.That(s.Phase, Is.Zero);
            Assert.That(s.Distance, Is.Zero);
            Assert.That(s.Habitation, Is.SameAs(plan));
            Assert.That(s.Crew.RepairKits, Is.EqualTo(kits));
            Assert.That(s.Battery.FuelUnits, Is.EqualTo(FirstMarchBattery.FuelCapacity));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ChangingShipAndRangePreservesOrdersFaultsAndTravel()
        {
            var v = _view;
            v.AdvancePlayback(8);
            float position = v.Travel;
            var march = v.Scenario;
            Press("cRange");
            var trial = v.Scenario;
            Press("forward");
            v.AdvancePlayback(3.42);
            Press("pause");
            Press("damage");
            Assert.That(trial.Crew.IsFailed(trial.Battery.Helm), Is.True);
            int token = trial.Phase;
            float stopped = v.Travel;
            Press("march");
            Assert.That(v.Travel, Is.EqualTo(position));
            Assert.That(v.Scenario, Is.SameAs(march));
            v.AdvancePlayback(7);
            Press("cWheeled");
            Assert.That(v.AxleCount, Is.EqualTo(13));
            Assert.That(v.TrackCount, Is.Zero);
            Press("cRange");
            Assert.That(v.Scenario.Phase, Is.Zero);
            Press("chassis");
            Assert.That(v.FootCount, Is.EqualTo(16));
            v.Inspect(v.Scenario.Battery.Drives[0].Position);
            Assert.That(v.Refit(), Is.True);
            Assert.That(v.FootCount, Is.LessThan(16));
            Assert.That(v.Status.HasTraction, Is.False);
            Assert.That(v.Refit(), Is.True);
            Assert.That(v.FootCount, Is.EqualTo(16));
            v.SelectChassis(MarchChassis.Tracked);
            Assert.That(v.Scenario, Is.SameAs(trial));
            Assert.That(v.Paused, Is.True);
            Assert.That(v.Travel, Is.EqualTo(stopped));
            Assert.That(v.Order, Is.EqualTo(MarchOrder.Forward));
            Assert.That(trial.Crew.IsFailed(trial.Battery.Helm), Is.True);
            Assert.That(trial.Phase, Is.EqualTo(token));
            Press("pause");
            v.AdvancePlayback(8);
            Assert.That(trial.Crew.IsPatched(trial.Battery.Helm), Is.True);
            yield return null;
        }

        private string[] People(string prefix) => _view.GetComponentsInChildren<SpriteRenderer>()
            .Where(s => s.name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(s => s.name.Substring(prefix.Length)).ToArray();

        [UnityTest]
        public IEnumerator WatchIsStableAcrossViewsAndMustersEveryPersonOnce()
        {
            foreach (MarchChassis chassis in Enum.GetValues(typeof(MarchChassis)))
            {
                _view.SelectChassis(chassis);
                var plan = _view.Scenario.Habitation;
                Press("cPosts");
                var duty = People("Watch ");
                Assert.That(duty.Length, Is.EqualTo(17));
                Press("cLiving");
                var rest = People("Resting ");
                Assert.That(rest.Length, Is.EqualTo(17));
                Assert.That(duty.Union(rest).Count(), Is.EqualTo(34));
                Press("cOuter");
                Press("cLiving");
                CollectionAssert.AreEquivalent(rest, People("Resting "));
                Press("cWatch");
                CollectionAssert.AreEquivalent(duty, People("Resting "));
                Press("cAlarm");
                Assert.That(People("Resting "), Is.Empty);
                int watch = _view.WatchIndex;
                Press("cPosts");
                CollectionAssert.AreEquivalent(rest.Concat(duty), People("Watch "));
                _view.AdvancePlayback(64);
                Assert.That(_view.WatchIndex, Is.EqualTo(watch));
                if (chassis == MarchChassis.Gravity)
                {
                    Assert.That(_view.Overdrive, Is.True);
                    Assert.That(Command("cAlarm").IsInteractable(), Is.False);
                    _view.AdvancePlayback(5);
                    Assert.That(_view.Overdrive, Is.False);
                    Assert.That(_view.Alarm, Is.True, "Manual alarm outlives the automatic one.");
                }
                Press("cAlarm");
                Assert.That(_view.Alarm, Is.False);
                Press("cLiving");
                CollectionAssert.AreEquivalent(duty, People("Resting "));
                _view.AdvancePlayback(60);
                CollectionAssert.AreEquivalent(rest, People("Resting "));
                Assert.That(_view.Scenario.Habitation, Is.SameAs(plan));
                Assert.That(_view.Scenario.Phase, Is.Zero);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator HoverDivertsPowerAndSuspendsWatchOnlyForTheGap()
        {
            Press("cGravity");
            Assert.That(_view.EmitterCount, Is.EqualTo(8));
            var survey = _view.Survey;
            Press("cLiving");
            _view.AdvancePlayback(53);
            Assert.That(_view.Overdrive && _view.Alarm, Is.True);
            Assert.That(People("Resting "), Is.Empty);
            Assert.That(Command("cAlarm").IsInteractable(), Is.False);
            Assert.That(survey.FieldStrength((decimal)_view.Travel), Is.EqualTo(1));
            _view.AdvancePlayback(16);
            Assert.That(_view.Overdrive || _view.Alarm, Is.False);
            Assert.That(_view.WatchIndex, Is.Zero);
            Assert.That(People("Resting ").Length, Is.EqualTo(17));
            _view.AdvancePlayback(16);
            Assert.That(_view.WatchIndex, Is.EqualTo(1));
            var position = _view.Travel;
            Press("cReplay");
            for (int i=0;i<850;i++) _view.AdvancePlayback(.1);
            Assert.That(_view.Travel, Is.EqualTo(position).Within(.0005));
            Assert.That(_view.WatchIndex, Is.Zero, "A replay retains the watch and changes it once more.");
            Assert.That(_view.Scenario.Phase, Is.Zero);
            Assert.That(_view.Scenario.Battery.FuelUnits, Is.EqualTo(18000));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SurfaceStaysOnTheSamePlatesUnderTranslation()
        {
            var camera = _view.ViewCamera;
            _view.TogglePause();
            _view.ToggleHud();
            _view.SetCamera(new Vector2(32,4), 5);
            var body = _view.GetComponentsInChildren<Transform>().Single(x=>x.name=="Battery 24");
            var target = new RenderTexture(640, 360, 24);
            var previous = camera.targetTexture;
            var buffer = new Texture2D(240, 150, TextureFormat.RGB24, false);
            Color32[] Read()
            {
                var old = RenderTexture.active;
                try
                {
                    RenderTexture.active = target;
                    buffer.ReadPixels(new Rect(200, 105, 240, 150),0,0,false);
                    return buffer.GetPixels32();
                }
                finally { RenderTexture.active = old; }
            }
            try
            {
                camera.targetTexture = target;
                yield return null;
                yield return null;
                var a = Read();
                var offset = new Vector3(13.875f,1.375f,0);
                body.position += offset;
                camera.transform.position += offset;
                yield return null;
                yield return null;
                var b = Read();
                Assert.That(a.Select(p=>p.r).Distinct().Count(), Is.GreaterThan(30));
                double error = a.Zip(b, (p,q)=>Math.Abs(p.r-q.r)+Math.Abs(p.g-q.g)+Math.Abs(p.b-q.b)).Average()/3;
                Debug.Log("Convoy plate translation mean absolute channel error = " + error);
                Assert.That(error, Is.LessThan(.4));
            }
            finally
            {
                camera.targetTexture = previous;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(buffer);
            }
        }

        [UnityTest]
        public IEnumerator MovingPartsAreDrivenByTheCurrentChassisAndFreezeOnPause()
        {
            Transform Part(string id) => _view.GetComponentsInChildren<Transform>().Single(x=>x.name==id);
            Press("cWheeled");
            _view.AdvancePlayback(3);
            var tyre = Part("Convoy axle 0");
            var rotation = tyre.localRotation;
            _view.AdvancePlayback(.14);
            Assert.That(Quaternion.Angle(rotation,tyre.localRotation), Is.GreaterThan(10));
            Press("cWalking");
            _view.AdvancePlayback(9);
            var knee = Part("Convoy knee 0");
            var foot = Part("Convoy foot 0");
            var origin = knee.localPosition;
            var start = foot.localPosition;
            _view.AdvancePlayback(.23);
            Assert.That((knee.localPosition-origin).magnitude, Is.GreaterThan(.01f));
            Assert.That((foot.localPosition-start).magnitude, Is.GreaterThan(.01f));
            Press("cPause");
            start = foot.position;
            _view.AdvancePlayback(.5);
            Assert.That(foot.position, Is.EqualTo(start));
            Press("cGravity");
            _view.AdvancePlayback(4);
            var glow = Part("Convoy field 0").GetComponent<SpriteRenderer>();
            Assert.That(glow.enabled, Is.True);
            float light = glow.color.a;
            _view.AdvancePlayback(49);
            Assert.That(glow.color.a, Is.GreaterThan(light));
            Press("cPosts");
            var fan = Part("Machinery Blower");
            var rotor = _view.GetComponentsInChildren<Transform>().First(t=>t.name=="Machinery Armature");
            var drive = rotor.localRotation;
            var parked = fan.localRotation;
            _view.AdvancePlayback(.25);
            Assert.That(fan.localRotation, Is.EqualTo(parked));
            Assert.That(Quaternion.Angle(rotor.localRotation, drive), Is.GreaterThan(.1f));
            _view.AdvancePlayback(15);
            fan = Part("Machinery Blower");
            var restarted = fan.localRotation;
            _view.AdvancePlayback(.25);
            Assert.That(Quaternion.Angle(fan.localRotation, restarted), Is.GreaterThan(.1f));
            Press("cRange");
            Press("forward");
            Press("pause");
            _view.Inspect(_view.Scenario.Battery.Generator.Position);
            Press("damage");
            Assert.That(_view.Status.HasPower, Is.False);
            Assert.That(Part("Convoy field 0").GetComponent<SpriteRenderer>().enabled, Is.False);
            Assert.That(Part("Convoy landing pad 0").gameObject.activeInHierarchy, Is.True);
            Assert.That(Part("Service tags").gameObject.activeInHierarchy, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RenderConvoyEvidenceAndCheckBothLocales()
        {
            var v = _view;
            _output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Library","BastionMarch","Convoy",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)));
            Directory.CreateDirectory(_output);
            Debug.Log("Convoy frames: "+_output);
            IEnumerator Frame(string label, int w=1920, int h=1080) =>
                ShowcaseRecording.Frame(v.ViewCamera, _output, label, w, h);
            foreach (var language in new[] { "en", "ru" })
            {
                BastionTexts.TrySetLanguage(language);
                yield return null;
                foreach (MarchChassis chassis in Enum.GetValues(typeof(MarchChassis)))
                {
                    v.SelectChassis(chassis);
                    Press("cPosts");
                    foreach (var module in v.Scenario.Battery.Hull.Modules)
                    {
                        v.Inspect(module.Position);
                        string name = BastionTexts.ModuleName(module.Definition.NameLocalizationKey);
                        Assert.That(name, Is.Not.Empty.And.Not.Contains("module."));
                        foreach (var t in v.GetComponentsInChildren<Text>())
                            Assert.That(t.text, Is.Not.Empty.And.Not.Contains("convoy.").And.Not.Contains("{"), name);
                    }
                }
            }
            void Move(MarchChassis chassis, double t)
            {
                v.SelectChassis(chassis);
                v.Replay();
                v.Fit();
                v.SetView(MarchView.Exterior);
                v.AdvancePlayback(t);
                v.TogglePause();
            }
            Move(MarchChassis.Tracked, 19);
            yield return Frame("01-quarry",1280,720);
            Press("cRoof");
            yield return Frame("02-turret");
            Press("cPosts");
            v.SetCamera(new Vector2(31.5f,6.83f), 3.95f);
            yield return Frame("03-battery");
            Press("cLiving");
            v.Fit();
            yield return Frame("04-watch");
            Move(MarchChassis.Wheeled, 12);
            yield return Frame("05-highway");
            Press("cGear");
            v.ToggleHud();
            yield return Frame("06-wheels");
            v.ToggleHud();
            Move(MarchChassis.Walking, 10.1);
            yield return Frame("07-scree");
            Press("cGear");
            v.ToggleHud();
            yield return Frame("08-legs");
            v.ToggleHud();
            Press("cPosts");
            v.SetCamera(new Vector2(30,1.3f), 3.45f);
            yield return Frame("09-engines");
            Move(MarchChassis.Gravity, 54.8);
            yield return Frame("10-gap");
            v.ToggleHud();
            v.SetCamera(new Vector2(25,-1.7f),2.02f);
            yield return Frame("11-boost");
            v.ToggleHud();
            Move(MarchChassis.Gravity, 71);
            Press("cPosts");
            yield return Frame("12-all-clear");
            Press("cLanguage");
            Press("cRoof");
            yield return Frame("13-remote-en",1280,720);
            Press("cLanguage");
            Press("cRange");
            Press("posts");
            Press("damage");
            Press("step");
            Assert.That(v.Status.CanMarch, Is.False);
            Press("step");
            Assert.That(v.Scenario.Crew.IsPatched(v.Scenario.Battery.Helm), Is.True);
            Assert.That(v.Status.CanMarch && v.Scenario.Crew.SlowOnly, Is.True);
            Press("forward");
            v.AdvancePlayback(2);
            Assert.That(v.Scenario.Distance, Is.GreaterThan(0));
            yield return Frame("14-emergency");
            if (Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_CONVOY") == "1")
                yield return Film();
        }

        private IEnumerator Film()
        {
            var v = _view;
            void Start(MarchChassis chassis, double t)
            {
                v.SelectChassis(chassis);
                v.SetView(MarchView.Exterior);
                v.Replay();
                v.AdvancePlayback(t);
                v.Fit();
                if (!v.HudVisible) v.ToggleHud();
            }
            return ShowcaseRecording.Record(v.ViewCamera, Path.Combine(_output, "Convoy.mp4"), 64, () =>
            {
                v.ToggleMode();
                Start(MarchChassis.Tracked, 10);
            }, frame =>
            {
                float t = frame/30f;
                void Zoom(float begin, float end, Vector2 target, float zoom)
                {
                    if (t < begin || t > end) return;
                    float a = Mathf.SmoothStep(0,1,Mathf.Min(t-begin,end-t)/1.62f);
                    v.SetCamera(Vector2.Lerp(new Vector2(25.3f,2.26f),target,a),Mathf.Lerp(1,zoom,a));
                }
                if (frame == 3*30) v.ToggleHud();
                Zoom(3,10,new Vector2(28.3f,8.36f),2.5f);
                if (frame == 10*30) Start(MarchChassis.Wheeled,4);
                if (frame == 13*30) v.ToggleHud();
                Zoom(13,20,new Vector2(39,-1.22f),3.7f);
                if (frame == 20*30) Start(MarchChassis.Walking,5);
                if (frame == 23*30) v.ToggleHud();
                Zoom(23,31,new Vector2(39,-1.41f),3.04f);
                if (frame == 31*30) v.SetView(MarchView.Posts);
                Zoom(31,37,new Vector2(30,1.33f),3.35f);
                if (frame == 37*30) Start(MarchChassis.Gravity,46);
                if (frame == 41*30) v.ToggleHud();
                Zoom(41,49,new Vector2(25,-1.74f),2.05f);
                if (frame == 49*30)
                {
                    Start(MarchChassis.Tracked,7);
                    v.SetView(MarchView.Living);
                }
                if (frame == 51*30) v.ToggleHud();
                Zoom(51,57,new Vector2(32,3.8f),3.25f);
                if (frame == 57*30) { v.ToggleHud(); v.ToggleAlarm(); }
                if (frame == 59*30) v.SetView(MarchView.Posts);
                if (frame == 61*30) { v.ToggleAlarm(); v.SetView(MarchView.Exterior); v.ToggleHud(); }
            });
        }
    }
}
#endif
