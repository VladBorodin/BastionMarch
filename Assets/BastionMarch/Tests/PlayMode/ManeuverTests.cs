#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ManeuverTests : RangeSceneTest<BastionArtillery>
    {
        protected override string Name => "BastionManeuver";
        protected override bool Ready => View.Ready;
        private const double Phase = BastionArtillery.PhaseSeconds;
        private bool Active(string name) =>
            View.GetComponentsInChildren<Transform>().Any(t=>t.name==name && t.gameObject.activeInHierarchy);
        private Transform Home => View.GetComponentsInChildren<Transform>().Single(t=>t.name=="Home battery");
        private void Step(double n) => View.AdvancePlayback(n*Phase);

        private void Depart()
        {
            Assert.That(View.Plan(new GunneryOrder(3500,scout:ScoutOrder.Send,
                course:MarchOrder.Forward,engineers:true,search:true),12),Is.True);
            View.ToggleSeries();
            Assert.That(View.Issue(),Is.True);
        }

        [UnityTest]
        public IEnumerator MovingBodyAndPlotUseOneAxisAndOnePause()
        {
            Assert.That(View.Mobile && !View.Battle.Practice, Is.True);
            var plot=View.GetComponentsInChildren<Graphic>().Single(t=>t.name=="Firing coordinates");
            var rect=plot.rectTransform;
            var input=new PointerEventData(EventSystem.current)
            {
                position=RectTransformUtility.WorldToScreenPoint(View.ViewCamera,rect.TransformPoint(rect.rect.center)),
                pointerPressRaycast=new RaycastResult { module=plot.canvas.GetComponent<GraphicRaycaster>() }
            };
            ExecuteEvents.Execute(plot.gameObject,input,ExecuteEvents.pointerDownHandler);
            Assert.That(View.Order.X,Is.EqualTo(1800));
            Assert.That(Command("mLead").interactable,Is.False);
            Press("mBack");
            Assert.That(View.Order.Course,Is.EqualTo(MarchOrder.Reverse));
            Press("mStop");
            Assert.That(View.Order.Course,Is.EqualTo(MarchOrder.Hold));
            Press("mGo");
            Press("mWeather");
            Assert.That(View.Battle.Weather,Is.EqualTo(RangeWeather.EastWind));
            Assert.That(Active("Range weather"),Is.True);
            var start=Home.position.x;
            Press("aIssue");
            Step(3.55);
            var x=Home.position.x;
            Assert.That(x,Is.GreaterThan(start).And.LessThan((float)View.Battle.Own.Center-24));
            Assert.That(Command("mWeather").interactable || Command("mGo").interactable,Is.False);
            Press("aPause");
            Step(12);
            Press("aView");
            Press("aLang");
            yield return null;
            Assert.That(Home.position.x,Is.EqualTo(x));
            Assert.That(View.SetWeather(RangeWeather.Rain),Is.False);
            Press("aPause");
            Press("aIssue");
            Step(3);
            Assert.That(View.Battle.Last.Interrupted,Is.True);
            Assert.That(Home.position.x+24,Is.EqualTo((float)View.Battle.Own.Center).Within(.001f));
            Assert.That(Active("Optical relay"),Is.False);
        }

        [UnityTest]
        public IEnumerator BarrelFollowsTheRealMuzzleAndLaunchVelocityAtAllElevations()
        {
            foreach (int angle in new[] {38,50,65})
            {
                Assert.That(View.Restart(true,24),Is.True);
                var survey=Home.parent.Find("Optical relay/Sighted ground");
                float initial=survey.localPosition.x;
                Press("mTarget");
                Assert.That(View.Battle.MovingTarget,Is.True);
                Assert.That(View.SetWeather(RangeWeather.WestWind),Is.True);
                Assert.That(View.Plan(new GunneryOrder(3240,angle:angle,course:MarchOrder.Forward),3),Is.True);
                var barrel=Home.GetComponentsInChildren<Transform>().Single(t=>t.name=="Long gun barrel");
                Assert.That(barrel.eulerAngles.z,Is.EqualTo(angle).Within(.001f));
                Press("aIssue");
                Step(2.07);
                Assert.That(survey.localPosition.x,Is.GreaterThan(initial));
                var flight=View.Battle.Last.Flights.Single(s=>s.Friendly);
                var muzzle=barrel.TransformPoint(Vector3.right*(float)GunneryArc.Barrel);
                var arc=flight.Arc;
                Assert.That(muzzle.x,Is.EqualTo((float)arc.Muzzle.X).Within(.001f));
                Assert.That(muzzle.y,Is.EqualTo((float)arc.Muzzle.Y).Within(.001f));
                var tangent=new Vector2((float)arc.VelocityXAt(0),(float)arc.SpeedY);
                Assert.That(Vector2.Distance(barrel.right,tangent.normalized),Is.LessThan(.0001f));
                Step(1);
                Press("mLead");
                Assert.That(View.Order.X,Is.LessThan(View.Battle.IdentifiedX.Value));
                Assert.That(View.Battle.Own.Shots,Is.EqualTo(1));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator OrdinaryPatrolStopsAtTheBreakAndCanBeRecalledToAMovingBattery()
        {
            View.Restart(false,24);
            Press("aDefense");
            Press("mKit");
            Press("mGo");
            Press("aSend");
            Press("aLoop");
            Press("aIssue");
            Step(18.5);
            Press("aLoop");
            Press("aScout");
            Assert.That(View.Battle.Intel.WaitingAtGap,Is.True);
            Assert.That(View.Patrol,Is.EqualTo((float)RangeIntel.StopWest));
            Assert.That(Active("Bridge truss") || Active("Scout engineering kit"),Is.False);
            Assert.That(Command("mKit").interactable,Is.False);
            Step(6);
            Press("aRecall");
            Press("aIssue");
            Step(12.1);
            if (View.Battle.Intel.Patrol!=ScoutStatus.Ready)
            {
                Press("aIssue");
                Step(12.1);
            }
            Assert.That(View.Battle.Intel.Patrol,Is.EqualTo(ScoutStatus.Ready));
            Assert.That(View.FollowScout,Is.False);
            Press("mKit");
            Assert.That(View.Order.Engineers,Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AutomaticSearchBuildsTheBridgeBeforeFirstOpticalFix()
        {
            View.Restart(false,24);
            Press("mTarget");
            Assert.That(View.Order.Search,Is.True);
            Press("mGo");
            Press("aFire");
            View.SetAim(3500);
            Press("aLoop");
            Press("aIssue");
            Step(17.65);
            Press("aScout");
            Assert.That(Active("Bridge crane") && Active("Scout engineering kit"),Is.True);
            Assert.That(View.Battle.Intel.BridgeWork,Is.EqualTo(1));
            Assert.That(Active("Optical relay"),Is.False);
            Step(2.45);
            Assert.That(Active("Bridge bay 5") && !Active("Bridge crane"),Is.True);
            Assert.That(View.Battle.Intel.BridgeKnown,Is.True);
            Step(11);
            Assert.That(View.Battle.Intel.Heard || View.Battle.Intel.MinX.HasValue,Is.True);
            Assert.That(Active("Optical relay"),Is.False);
            Press("aLoop");
            Step(5);
            Assert.That(Active("Optical relay"),Is.True);
            Assert.That(View.Battle.ObservedTravel,Is.LessThan(0));
            Press("mLead");
            Assert.That(View.Order.X,Is.LessThan(View.Battle.IdentifiedX.Value));
            Press("aNew");
            yield return null;
            Assert.That(Active("Bridge truss") || Active("Optical relay") || Active("Range weather"),Is.False);
        }

        [UnityTest]
        public IEnumerator InspectManeuverInBothLanguages()
        {
            string path=Evidence("Maneuver");
            IEnumerator Frame(string label, int w=1920, int h=1080) =>
                ShowcaseRecording.Frame(View.ViewCamera,path,label,w,h);
            float scale=Time.timeScale;
            try
            {
                Time.timeScale=0;
                Assert.That(View.Restart(false,24),Is.True);
                foreach (string language in new[] { "en", "ru" })
                {
                    BastionTexts.TrySetLanguage(language);
                    yield return null;
                    foreach (var t in View.GetComponentsInChildren<Text>())
                        Assert.That(t.text,Is.Not.Empty.And.Not.Contains("arty.").And.Not.Contains("{"),t.name);
                }
                yield return Frame("01-start");
                Depart();
                Step(2.2);
                yield return Frame("02-salvo");
                Step(4);
                yield return Frame("03-signal");
                Step(8);
                View.TrackScout();
                yield return Frame("04-patrol");
                Step(2.78);
                yield return Frame("05-gap");
                Step(1.56);
                yield return Frame("06-bridge");
                Step(1.63);
                yield return Frame("07-crossing");
                Step(2);
                View.TrackScout();
                View.ToggleCutaway();
                yield return Frame("08-crew");
                View.ToggleCutaway();
                View.ToggleSeries();
                Step(2);
                Assert.That(View.Issue(),Is.True);
                Step(12.1);
                Assert.That(View.SetWeather(RangeWeather.EastWind),Is.True);
                Assert.That(View.AimAhead(),Is.True);
                yield return Frame("09-contact");
                Press("aAngle");
                Press("aLang");
                yield return null;
                yield return Frame("10-wind-en",1366,768);
                Press("aLang");
                yield return null;
                View.Restart(true,24);
                View.SetWeather(RangeWeather.Rain);
                Press("mTarget");
                Press("mGo");
                Press("aAngle");
                Press("aIssue");
                Step(2.17);
                yield return Frame("11-rain");
                Step(10);
                Press("mLead");
                yield return Frame("12-lead");
            }
            finally { Time.timeScale=scale; }

            if (Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_MANEUVER")!="1") yield break;
            yield return ShowcaseRecording.Record(View.ViewCamera,Path.Combine(path,"Maneuver.mp4"),60,
                ()=>View.Restart(false,24),frame=>
                {
                    switch (frame)
                    {
                        case 45: Depart(); break;
                        case 406: View.TrackScout(); break;
                        case 681: View.TrackScout(); View.ToggleCutaway(); break;
                        case 775: View.ToggleCutaway(); View.ToggleSeries(); break;
                        case 1080: View.SetWeather(RangeWeather.EastWind); View.AimAhead(); break;
                        case 1130: View.Issue(); break;
                        case 1490:
                            View.Restart(true,24);
                            View.SetWeather(RangeWeather.Rain);
                            Press("mGo"); Press("aAngle"); Press("mTarget");
                            break;
                        case 1520: View.Issue(); break;
                    }
                });
        }
    }
}
#endif
