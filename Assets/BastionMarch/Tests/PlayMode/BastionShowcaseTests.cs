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
    public sealed class BastionShowcaseTests
    {
        private BastionShowcase _view;
        private string _original;
        private string _output;
        private const string PathToScene = "Assets/BastionMarch/Scenes/BastionShowcase.unity";

        [UnitySetUp]
        public IEnumerator OpenScene()
        {
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(PathToScene,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return PresentationTestWait.Operation("Showcase scene",()=> load.isDone,
                ()=>SceneManager.GetActiveScene().path==PathToScene,()=>SceneManager.GetActiveScene().path);
            yield return PresentationTestWait.Localization();
            _original = PresentationTestWait.CaptureLanguage();
            _view = PresentationTestWait.FindUnique<BastionShowcase>();
            Assert.That(_view,Is.Not.Null);
            yield return PresentationTestWait.Operation("Showcase state",()=>_view.Ready,
                ()=>_view.Scenario.Report.CanDeploy,()=>_view.name);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator CloseScene()
        {
            if (!string.IsNullOrEmpty(_original)) BastionTexts.TrySetLanguage(_original);
            var active = SceneManager.GetActiveScene();
            if (active.path == PathToScene)
            {
                var empty = SceneManager.CreateScene("ShowcaseCleanup");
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
        public IEnumerator SceneSwitchesWithTheSameCameraAndNoRegenerationOfTheCrew()
        {
            var s=_view.Scenario;
            var camera=_view.ViewCamera;
            var pos=camera.transform.position;
            int members=s.Hull.CalculateCrewRosterSummary().TotalPersonnel;
            Assert.That(members,Is.EqualTo(18));
            Assert.That(_view.Cutaway,Is.False);
            Assert.That(_view.Contour.SlopedPanelCount,Is.EqualTo(3));
            Press("interior");
            Assert.That(_view.Cutaway,Is.True);
            Assert.That(_view.GetComponentsInChildren<SpriteRenderer>().Length,Is.EqualTo(21));
            Assert.That(_view.GetComponentsInChildren<SpriteRenderer>().All(r=>r.sprite!=null),Is.True);
            _view.Select(new GridPosition(11,0));
            Assert.That(_view.Highlight,Is.EqualTo(ShowcaseRoute.Crew));
            Press("ladder");
            Assert.That(s.HasCrewRoute,Is.False);
            Assert.That(s.FeedAvailable,Is.True);
            Press("door");
            Assert.That(s.HasCrewRoute,Is.True);
            Assert.That(s.CrewRoute,Does.Contain(new GridPosition(10,0)));
            Press("exterior");
            Assert.That(_view.GetComponentsInChildren<SpriteRenderer>(),Is.Empty);
            Press("interior");
            Assert.That(_view.ViewCamera,Is.SameAs(camera));
            Assert.That(camera.transform.position,Is.EqualTo(pos));
            Assert.That(_view.Scenario,Is.SameAs(s));
            Assert.That(s.LadderBlocked && s.StoreDoorOpen,Is.True);
            Assert.That(s.Hull.CalculateCrewRosterSummary().TotalPersonnel,Is.EqualTo(members));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FeedingChangesTheTwoInventorySpritesOnceAndResetRestoresTheExercise()
        {
            var s=_view.Scenario;
            Press("feed");
            Sprite Art(string key) => _view.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.name==key).sprite;
            var gun=Art(s.Gun.Definition.Id);
            var store=Art(s.Store.Definition.Id);
            var generator=Art(s.Generator.Definition.Id);
            Press("charge");
            Assert.That(s.LoadedRounds,Is.EqualTo(8));
            Assert.That(s.StoredPackages,Is.EqualTo(1));
            Assert.That(Art(s.Gun.Definition.Id),Is.Not.SameAs(gun));
            Assert.That(Art(s.Store.Definition.Id),Is.Not.SameAs(store));
            Assert.That(Art(s.Generator.Definition.Id),Is.SameAs(generator));
            Assert.That(Command("charge").IsInteractable(),Is.False);
            Assert.That(_view.DeliverPackage(),Is.False);
            Assert.That(s.StoredPackages,Is.EqualTo(1));
            Press("power");
            Assert.That(s.Report.Propulsion.AvailableHorsePower,Is.Zero);
            Assert.That(Art(s.Generator.Definition.Id),Is.Not.SameAs(generator));
            Press("power");
            Assert.That(s.Report.Propulsion.AvailableHorsePower,Is.EqualTo(2400m));
            Press("reset");
            Assert.That(_view.Scenario,Is.Not.SameAs(s));
            Assert.That(_view.Scenario.StoredPackages,Is.EqualTo(2));
            Assert.That(_view.Scenario.LoadedRounds,Is.Zero);
            Assert.That(_view.Cutaway,Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ProfilesCameraAndBothLanguagesAreReadOnlyForTheExercise()
        {
            var s=_view.Scenario;
            Press("detail");
            Assert.That(_view.Magnification,Is.GreaterThan(2));
            Assert.That(_view.Cutaway,Is.True);
            Press("detail");
            Assert.That(_view.Magnification,Is.EqualTo(1));
            _view.SetProfile(ArmorSlopeProfile.Square);
            Assert.That(_view.Contour.SlopedPanelCount,Is.Zero);
            Press("slope");
            Assert.That(_view.Profile,Is.EqualTo(ArmorSlopeProfile.Compact));
            _view.Select(s.Quarters.Position);
            Press("hide");
            Assert.That(_view.HudVisible,Is.False);
            _view.ToggleControls();
            for(int i=0;i<2;i++)
            {
                string before=BastionTexts.CurrentLanguageCode;
                Press("language");
                yield return null;
                yield return null;
                Assert.That(BastionTexts.CurrentLanguageCode,Is.Not.EqualTo(before));
                foreach(var txt in _view.GetComponentsInChildren<Text>())
                {
                    Assert.That(txt.text,Is.Not.Empty,txt.name);
                    Assert.That(txt.text,Does.Not.Contain("No translation"),txt.name);
                    Assert.That(txt.text,Does.Not.Contain("showcase."),txt.name);
                }
            }
            Assert.That(_view.Scenario,Is.SameAs(s));
            Assert.That(s.HasCrewRoute && s.FeedAvailable && s.Report.CanDeploy,Is.True);
            Assert.That(s.StoreDoorOpen || s.LadderBlocked,Is.False);
            Assert.That(s.StoredPackages,Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator MovingPartsAndExternalLampsFollowTheGeneratorAcrossProfileChanges()
        {
            Press("interior");
            Quaternion AngleOf(string part) => _view.GetComponentsInChildren<SpriteRenderer>()
                .Single(x=>x.name==part).transform.localRotation;
            Color32[] Tints(string label) => _view.GetComponentsInChildren<MeshFilter>(true)
                .Single(x=>x.sharedMesh!=null && x.sharedMesh.name=="Showcase "+label).sharedMesh.colors32;
            var wheel=AngleOf("Generator flywheel");
            var fan=AngleOf("Ventilation fan");
            var guard=AngleOf("Ventilation guard");
            var exterior=Tints("Near armour");
            var fittings=Tints("Fittings");
            yield return null;
            yield return null;
            Assert.That(AngleOf("Generator flywheel").Equals(wheel),Is.False);
            Assert.That(AngleOf("Ventilation fan").Equals(fan),Is.False);
            Assert.That(AngleOf("Ventilation guard"),Is.EqualTo(guard));
            wheel=AngleOf("Generator flywheel");
            fan=AngleOf("Ventilation fan");
            Press("power");
            Assert.That(exterior.SequenceEqual(Tints("Near armour")),Is.False);
            Assert.That(fittings.SequenceEqual(Tints("Fittings")),Is.False);
            _view.SetProfile(ArmorSlopeProfile.Square);
            _view.SetProfile(ArmorSlopeProfile.Balanced);
            yield return null;
            yield return null;
            Assert.That(AngleOf("Generator flywheel"),Is.EqualTo(wheel));
            Assert.That(AngleOf("Ventilation fan"),Is.EqualTo(fan));
            Assert.That(exterior.SequenceEqual(Tints("Near armour")),Is.False);
            Press("power");
            Assert.That(exterior.SequenceEqual(Tints("Near armour")),Is.True);
            Assert.That(fittings.SequenceEqual(Tints("Fittings")),Is.True);
            yield return null;
            Assert.That(AngleOf("Generator flywheel").Equals(wheel),Is.False);
            Assert.That(AngleOf("Ventilation fan").Equals(fan),Is.False);
        }

        [UnityTest]
        public IEnumerator PreviewPlaysPausesAndChangesItsFourthStopWithoutIssuingOrders()
        {
            Vector3 Location() => _view.GetComponentsInChildren<SpriteRenderer>()
                .Single(x=>x.name=="Crew silhouette").transform.position;
            var s=_view.Scenario;
            var crew=s.Quarters.OccupyingBrigadeIds.Single();
            Press("preview");
            Assert.That(_view.PreviewPhase,Is.EqualTo(1));
            Assert.That(_view.PreviewRunning,Is.True);
            var initial=Location();
            var start=_view.GetComponentsInChildren<SpriteRenderer>().First(x=>x.name=="Crew Gunner" &&
                x.transform.position.y<4).transform.position;
            Assert.That(Vector2.Distance(initial,start),Is.LessThan(.001f));
            yield return null;
            yield return null;
            Assert.That(Location().x,Is.GreaterThan(initial.x));
            Press("exterior");
            Assert.That(_view.PreviewRunning,Is.False);
            Press("preview");
            Assert.That(_view.Cutaway && _view.PreviewRunning,Is.True);
            Press("preview");
            var paused=Location();
            yield return null;
            Assert.That(Location(),Is.EqualTo(paused));
            _view.InspectPhase(4);
            Assert.That(Location().x,Is.EqualTo(33.45f).Within(.001f));
            Assert.That(Location().y,Is.EqualTo(2.555f).Within(.001f));
            Press("ladder");
            Assert.That(_view.PreviewPhase,Is.Zero);
            Assert.That(Command("preview").IsInteractable(),Is.False);
            _view.InspectPhase(4);
            Assert.That(_view.PreviewPhase,Is.Zero);
            Press("door");
            _view.InspectPhase(4);
            Assert.That(Location().x,Is.EqualTo(31.5f).Within(.001f));
            Assert.That(Location().y,Is.EqualTo(.555f).Within(.001f));
            Press("exterior");
            Press("interior");
            Assert.That(_view.PreviewPhase,Is.EqualTo(4));
            _view.InspectPhase(5);
            Assert.That(_view.PreviewComplete,Is.True);
            Assert.That(Location().x,Is.EqualTo(34.5f).Within(.001f));
            Press("preview");
            Assert.That(_view.PreviewRunning,Is.True);
            Assert.That(_view.PreviewPhase,Is.EqualTo(1));
            Press("feed");
            Assert.That(_view.PreviewPhase,Is.Zero);
            Assert.That(s.StoredPackages,Is.EqualTo(2));
            Assert.That(s.LoadedRounds,Is.Zero);
            Assert.That(s.Quarters.OccupyingBrigadeIds.Single(),Is.EqualTo(crew));
            Assert.That(s.Gun.OccupyingBrigadeIds,Is.Empty);
        }

        [UnityTest]
        public IEnumerator EveryRoomProvidesLocalizedInformationAndButtonCentersAreReachable()
        {
            var s=_view.Scenario;
            Press("interior");
            foreach(string language in new[] {"ru","en"})
            {
                Assert.That(BastionTexts.TrySetLanguage(language),Is.True);
                yield return null;
                yield return null;
                var all=_view.GetComponentsInChildren<Text>();
                foreach(var cell in s.Hull.HullMask.EnumerateCells())
                {
                    _view.Select(cell);
                    foreach(var label in all)
                    {
                        Assert.That(label.text,Is.Not.Empty,label.name);
                        Assert.That(label.text,Does.Not.Contain("No translation"),label.name);
                        Assert.That(label.text,Does.Not.Contain("{"),label.text);
                    }
                }
                _view.InspectPhase(3);
                Canvas.ForceUpdateCanvases();
                Assert.That(all.Single(t=>t.name=="Guidance").text,Does.Contain("3"));
                var hits=new System.Collections.Generic.List<RaycastResult>();
                foreach(var button in _view.GetComponentsInChildren<Button>())
                {
                    var r=(RectTransform)button.transform;
                    var pt=RectTransformUtility.WorldToScreenPoint(_view.ViewCamera,r.TransformPoint(r.rect.center));
                    var data=new PointerEventData(EventSystem.current){position=pt};
                    EventSystem.current.RaycastAll(data,hits);
                    Assert.That(hits,Is.Not.Empty,button.name);
                    Assert.That(hits[0].gameObject,Is.SameAs(button.gameObject),button.name);
                }
            }
        }

        [UnityTest]
        public IEnumerator ChangingAssembliesAndResetRemoveAllOldSurfacesAndGuides()
        {
            Press("preview");
            var before=_view.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).ToArray();
            Assert.That(before,Is.Not.Empty);
            Press("reset");
            yield return null;
            yield return null;
            var after=_view.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).ToArray();
            foreach(var mesh in before)
                Assert.That(mesh==null || after.Contains(mesh),Is.True,"Leaked temporary mesh");
            Assert.That(after.All(mesh=>mesh!=null),Is.True);
            Assert.That(_view.GetComponentsInChildren<SpriteRenderer>(true)
                .Count(r=>r.name=="Crew silhouette"),Is.Zero);
            Assert.That(_view.PreviewPhase,Is.Zero);
        }

        [UnityTest]
        public IEnumerator DisablingAndUnloadingTheSceneReleasesRuntimePresentationAssets()
        {
            Press("preview");
            var canvas=_view.GetComponentInChildren<Canvas>();
            _view.enabled=false;
            Assert.That(canvas.isActiveAndEnabled,Is.False);
            _view.enabled=true;
            Assert.That(canvas.isActiveAndEnabled,Is.True);
            var renderers=_view.GetComponentsInChildren<Renderer>(true);
            var owned=_view.GetComponentsInChildren<MeshFilter>(true).Select(f=>(Object)f.sharedMesh)
                .Concat(renderers.Select(r=>(Object)r.sharedMaterial))
                .Concat(renderers.OfType<SpriteRenderer>().SelectMany(r=>new Object[] {r.sprite,r.sprite.texture}))
                .Where(o=>o!=null).Distinct().ToArray();
            Assert.That(owned,Is.Not.Empty);
            string[] labels=owned.Select(o=>o.name).ToArray();
            var scene=_view.gameObject.scene;
            var cleanup=SceneManager.CreateScene("ShowcaseOwnershipCheck");
            SceneManager.SetActiveScene(cleanup);
            yield return SceneManager.UnloadSceneAsync(scene);
            yield return null;
            yield return null;
            Assert.That(labels.Where((_,i)=>owned[i]!=null).ToArray(),Is.Empty);
        }

        [UnityTest]
        public IEnumerator ActualCameraCapturesBothViewsAndRouteFailure()
        {
            Assert.That(BastionTexts.TrySetLanguage("ru"),Is.True);
            yield return null;
            _output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Library","BastionMarch","Showcase",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)));
            Directory.CreateDirectory(_output);
            Debug.Log("Showcase frames: "+_output);
            _view.ToggleControls();
            yield return Frame("01-hull");
            _view.SetView(true);
            yield return Frame("02-cutaway");
            _view.InspectGun();
            yield return Frame("03-gun");
            _view.ToggleControls();
            _view.Fit();
            Press("crew");
            yield return Frame("04-route");
            Press("ladder");
            yield return Frame("05-blocked",1280,720);
            Press("door");
            yield return Frame("06-detour");
            Press("detail");
            Press("charge");
            yield return Frame("07-delivered");
            Press("power");
            _view.ShowRoute(ShowcaseRoute.None);
            yield return Frame("08-blackout");
            Press("reset");
            Press("language");
            yield return Frame("09-exterior-en",1280,720);
            Press("language");
            _view.ToggleControls();
            _view.SetProfile(ArmorSlopeProfile.Square);
            yield return Frame("10-straight");
            _view.SetProfile(ArmorSlopeProfile.Balanced);
            _view.SetView(true);
            _view.SetCamera(new Vector2(26.65f,3.04f),3.7f);
            yield return Frame("11-generator");
            _view.ToggleControls();
            _view.InspectGun();
            Press("ladder");
            Press("door");
            _view.InspectPhase(4);
            yield return Frame("12-step4",1280,720);
            _view.Fit();
            _view.Select(_view.Scenario.Quarters.Position);
            yield return Frame("13-quarters",1280,720);
            if(Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_SHOWCASE")=="1")
                yield return ShowcaseRecording.Capture(_view,_output);
        }

        private IEnumerator Frame(string label,int w=1920,int h=1080)
        {
            var camera=_view.ViewCamera;
            var old=camera.targetTexture;
            var target=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);
            var read=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                yield return null;
                Canvas.ForceUpdateCanvases();
                yield return null;
                var prev=RenderTexture.active;
                try
                {
                    RenderTexture.active=target;
                    read.ReadPixels(new Rect(0,0,w,h),0,0,false);
                    read.Apply(false,false);
                }
                finally { RenderTexture.active=prev; }
                File.WriteAllBytes(Path.Combine(_output,label+".png"),read.EncodeToPNG());
                int min=255,max=0,pink=0;
                for(int y=0;y<h;y+=17)
                for(int x=0;x<w;x+=17)
                {
                    Color32 c=read.GetPixel(x,y);
                    if(c.r>230 && c.b>220 && c.g<30) pink++;
                    min=Math.Min(min,(int)c.g);
                    max=Math.Max(max,(int)c.g);
                }
                Assert.That(max-min,Is.GreaterThan(65),label+" is blank");
                Assert.That(pink,Is.LessThan(3),label+" shader fallback");
            }
            finally
            {
                camera.targetTexture=old;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(read);
            }
        }
    }
}
#endif
