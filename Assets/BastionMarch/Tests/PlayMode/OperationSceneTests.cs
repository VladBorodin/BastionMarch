#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationSceneTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;
        private void Step(double n)=>View.AdvancePlayback(n*BastionOperation.PhaseSeconds);
        private void Readable()
        {
            foreach(var t in View.GetComponentsInChildren<Text>().Where(t=>t.enabled))
            {
                Assert.That(t.text,Is.Not.Empty.And.Not.Contains("No translation").And.Not.Contains("op.")
                    .And.Not.Contains("arty.").And.Not.Contains("{"),t.name);
            }
        }

        private void Engage(bool allowAi=true)
        {
            Press("start");
            if(!allowAi) Press("ai");
            Press("depart");
            Assert.That(View.Run.Stage,Is.EqualTo(OpStage.March));
            int fuel=View.Hull.Fuel;
            View.AdvancePlayback(7);
            Assert.That(View.Hull.Fuel,Is.EqualTo(fuel));
            Assert.That(View.Hull.Tick,Is.Zero);
            Press("arrive");
            Assert.That(View.Planning,Is.True);
        }

        [UnityTest]
        public IEnumerator InputOnlyChangesTheOrderUntilConfirmation()
        {
            Engage(false);
            string save=View.Run.Save();
            foreach(string k in new[]{"course2","angle","more","raise","shell","direct","track","lead","right",
                "section","lens","effects","fast","serial","order","language"}) Press(k);
            Assert.That(View.Run.Save(),Is.EqualTo(save));
            Assert.That(View.Order.Course,Is.EqualTo(1));
            Assert.That(View.Order.Angle,Is.EqualTo(38));
            Assert.That(View.Order.Height,Is.EqualTo(7));
            Assert.That(View.Order.Shell,Is.EqualTo(RangeWeapon.HighExplosive));
            Assert.That(View.Order.Direct,Is.EqualTo(RangeWeapon.Plasma));
            Press("go");
            Press("pause");
            int tick=View.Hull.Tick;
            Step(42);
            Assert.That(View.Hull.Tick,Is.EqualTo(tick));
            Assert.That(Command("save").interactable,Is.False);
            Press("stop");
            Step(3);
            Assert.That(View.Planning && !View.Loop,Is.True);
            Assert.That(View.Hull.Tick,Is.EqualTo(tick+1));
            Assert.That(View.Run.Battle.X,Is.GreaterThan(1390));
            Assert.That(View.Contact,Is.False);
            Readable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator RetreatReturnsThroughTheReportAndRefillsAtHome()
        {
            Engage();
            Press("retreat");
            Step(10);
            Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Report));
            Assert.That(View.Run.Result,Is.EqualTo(OpOutcome.Retreat));
            Press("continue");
            Assert.That(View.Run.Place,Is.EqualTo(OpPlace.Home));
            Assert.That(View.Run.ServiceDays,Is.Positive);
            Assert.That(View.Hull.Fuel,Is.EqualTo(View.Hull.FuelLimit));
            Assert.That(View.Run.PatrolGone,Is.False);
            Press("menu");
            Press("menu");
            Assert.That(View.Run,Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NoEnemyModelOrViewBeforeConfirmedFix()
        {
            Engage(false);
            var optical=View.GetComponentsInChildren<RawImage>().Single(t=>t.name=="Video");
            Assert.That(optical.enabled,Is.False);
            Press("go");
            Step(8);
            Assert.That(View.Contact,Is.False);
            string save=View.Run.Save();
            Press("language");
            Press("effects");
            Press("section");
            Assert.That(View.Run.Save(),Is.EqualTo(save));
            Assert.That(View.GetComponentsInChildren<Transform>().Any(t=>t.name=="Operation silhouette"),Is.False);
            Press("go");
            Step(8);
            Assert.That(View.Contact && optical.enabled,Is.True);
            Assert.That(View.GetComponentsInChildren<Transform>().Count(t=>t.name=="Operation silhouette"),Is.EqualTo(1));
            Assert.That(View.Hull.Bow.Fired,Is.Positive);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ResumeAtPlanningBoundaryWithoutReplayingTheLastShot()
        {
            View.UseTestSlot();
            Assert.That(Command("load").IsInteractable(),Is.False);
            Engage();
            Press("raise");
            Press("more");
            Press("go");
            Step(9);
            Press("save");
            Press("go");
            Step(9);
            string expected=View.Run.Save();
            Press("save");
            Press("menu");
            Press("menu");
            Press("load");
            Assert.That(View.Planning,Is.True);
            Assert.That(View.Run.Save(),Is.EqualTo(expected));
            Assert.That(View.Order.Height,Is.EqualTo(7));
            Assert.That(View.Order.Phases,Is.EqualTo(9));
            Assert.That(View.Order.Scout,Is.EqualTo(ScoutOrder.Keep));
            Press("go");
            Step(9);
            Assert.That(View.Hull.Tick,Is.EqualTo(27));
            yield return null;
        }

        [UnityTest]
        public IEnumerator VisibleHeatCoolsOnlyOnSimulatedTime()
        {
            Engage(false);
            Press("roof");
            Press("go");
            Step(8);
            Press("go");
            Step(8);
            Assert.That(View.Contact,Is.True);
            Press("optics");
            var target=View.Run.Battle.Observed;
            var mark=target.Scars.Where(x=>x.External).OrderByDescending(x=>x.Heat).First();
            double heat=mark.Heat;
            Assert.That(heat,Is.Positive);
            string save=View.Run.Save();
            Press("effects");
            Press("language");
            Step(20);
            Assert.That(mark.Heat,Is.EqualTo(heat));
            Assert.That(View.Run.Save(),Is.EqualTo(save));
            Press("effects");
            Press("bow");
            Press("go");
            Step(8);
            Assert.That(mark.Heat,Is.LessThan(heat));
            Assert.That(View.GetComponentsInChildren<RawImage>().Single(t=>t.name=="Magnified relay").enabled,Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MouseRaycastsFromHangarThroughMapAndOptics()
        {
            Vector2 Point(RectTransform rt,float u=.5f,float v=.5f)
            {
                Canvas.ForceUpdateCanvases();
                var area=rt.rect;
                return RectTransformUtility.WorldToScreenPoint(View.ViewCamera,
                    rt.TransformPoint(area.xMin+u*area.width,area.yMin+v*area.height,0));
            }
            void Click(string key)
            {
                var button=Command(key);
                var system=EventSystem.current;
                var e=new PointerEventData(system){ position=Point((RectTransform)button.transform),
                    button=PointerEventData.InputButton.Left };
                var hits=new List<RaycastResult>();
                system.RaycastAll(e,hits);
                Assert.That(hits.Count,Is.Positive,key);
                Assert.That(hits[0].gameObject,Is.SameAs(button.gameObject),key);
                Assert.That(ExecuteEvents.Execute(hits[0].gameObject,e,ExecuteEvents.pointerClickHandler),Is.True);
            }

            // A real pointer cannot click two different pages in one
            // frame. Let the camera-space canvas adopt the new projection.
            Click("frame2");
            yield return null;
            Assert.That(View.Hull.Frame,Is.EqualTo(OpFrame.Wheeled));
            Click("start");
            yield return null;
            Click("point2");
            yield return null;
            Click("point1");
            yield return null;
            Click("ai");
            yield return null;
            Click("depart");
            yield return null;
            Assert.That(View.Run.Route.To,Is.EqualTo(OpPlace.Patrol));
            Click("arrive");
            yield return null;
            Click("go"); Step(8);
            yield return null;
            Click("go"); Step(8);
            yield return null;
            Assert.That(View.Contact,Is.True);
            var lens=View.GetComponentsInChildren<RawImage>().Single(t=>t.name=="Video").rectTransform;
            View.PointAt(Point(lens,.45f,.5f));
            Assert.That(View.Order.Track && View.Order.Offset<0,Is.True);
            Assert.That(View.Order.Height,Is.EqualTo(8));
            var strip=View.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Range");
            View.PointAt(Point(strip,.75f,.5f));
            Assert.That(View.Order.Track,Is.False);
            Assert.That(View.Order.X,Is.EqualTo(2700));
            Assert.That(View.Hull.Tick,Is.EqualTo(16));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PortToRedoubtAndHomeWithEvidence()
        {
            string path=Evidence("Operation");
            IEnumerator Frame(string label,int w=1920,int h=1080)=>
                ShowcaseRecording.Frame(View.ViewCamera,path,label,w,h);
            var scale=Time.timeScale;
            try
            {
                Time.timeScale=0;
                BastionTexts.TrySetLanguage("en");
                yield return null;
                Readable();
                yield return Frame("01-hangar-en",1366,768);
                BastionTexts.TrySetLanguage("ru");
                yield return null;
                Press("frame1");
                yield return Frame("02-walker");
                Press("frame2");
                yield return Frame("03-wheels");
                Press("frame3");
                yield return Frame("04-hover");
                Press("frame0");
                Press("cut");
                yield return Frame("05-compartments");
                Press("start");
                Press("point2");
                Readable();
                yield return Frame("06-map");
                Press("depart");
                Step(5);
                yield return Frame("07-march");
                Press("arrive");
                Readable();
                yield return Frame("08-planning");
                Press("serial");
                Press("go");
                Step(10.27);
                yield return Frame("09-range");
                Step(20.3);
                Assert.That(View.Contact,Is.True);
                Readable();
                yield return Frame("10-redoubt");
                Step(12.1);
                Press("section");
                yield return Frame("11-interior");
                Step(17.3);
                Press("lens");
                yield return Frame("12-action");
                Press("lens");
                Press("section");
                Step(64);
                Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Report));
                Assert.That(View.Run.BaseGone && !View.Run.PatrolGone,Is.True);
                Assert.That(View.Run.Result,Is.EqualTo(OpOutcome.Suppressed));
                Readable();
                yield return Frame("13-report");
                Press("files");
                yield return Frame("14-personnel");
                Press("opPersonnelLog");
                yield return Frame("15-log");
                Press("opPersonnelClose");
                Press("continue");
                Press("depart");
                Press("arrive");
                Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Victory));
                Readable();
                yield return Frame("16-victory");
                Press("continue");
                Engage(false);
                Press("roof");
                Press("go"); Step(8);
                Press("go"); Step(5.03);
                Assert.That(View.Contact,Is.True);
                Press("optics");
                Step(.18);
                yield return Frame("17-contact");
                Step(2.79);
                yield return Frame("18-heat");
                Press("bow");
                Press("go"); Step(8);
                Press("go"); Step(8);
                yield return Frame("19-cold");
                Press("menu"); Press("menu");
                Press("start"); Press("ai"); Press("menu"); Press("menu");
            }
            finally {Time.timeScale=scale;}
            if(Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_OPERATION")!="1") yield break;
            yield return ShowcaseRecording.Record(View.ViewCamera,Path.Combine(path,"Operation.mp4"),75,
                ()=>Press("frame0"),frame=>
                {
                    switch(frame)
                    {
                        case 62: Press("frame1"); break;
                        case 125: Press("frame2"); break;
                        case 188: Press("frame3"); break;
                        case 246: Press("frame0"); Press("cut"); break;
                        case 332: Press("start"); break;
                        case 386: Press("point2"); break;
                        case 467: Press("depart"); break;
                        case 626: Press("arrive"); break;
                        case 731: Press("fast"); Press("serial"); Press("go"); break;
                        case 1050: Press("optics"); break;
                        case 1172: Press("optics"); Press("section"); break;
                        case 1280: Press("lens"); break;
                        case 1460: Press("lens"); break;
                        case 1605: Press("section"); break;
                        case 1950: Press("files"); Press("opPersonnelLog"); break;
                        case 2043: Press("opPersonnelClose"); Press("continue"); break;
                        case 2090: Press("depart"); break;
                        case 2158: Press("arrive"); break;
                    }
                });
        }
    }
}
#endif
