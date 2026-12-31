#if UNITY_EDITOR
using System;
using System.Collections;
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
    public sealed class OperationFrontTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;
        private void Step(double n)=>View.AdvancePlayback(n*BastionOperation.PhaseSeconds/View.Speed);
        private void Battle(bool ai=false,bool redoubt=false)
        {
            Press("front");
            if(redoubt) Press("point2");
            if(!ai) Press("ai");
            Press("depart");
            Press("arrive");
            Assert.That(View.Run.IsFront && View.Planning,Is.True);
            Assert.That(View.Run.Battle.Length,Is.EqualTo(5000));
            Assert.That(View.Run.Battle.X,Is.LessThan(300));
            Assert.That(View.Contact,Is.False);
        }

        private Vector2 Point(string objectName,float u=.5f,float v=.5f)
        {
            Canvas.ForceUpdateCanvases();
            var t=View.GetComponentsInChildren<RectTransform>().Single(x=>x.name==objectName);
            return RectTransformUtility.WorldToScreenPoint(View.ViewCamera,
                t.TransformPoint(Rect.NormalizedToPoint(t.rect,new Vector2(u,v))));
        }

        private void Mouse(string key)
        {
            var b=Command(key);
            var e=new PointerEventData(EventSystem.current){ position=Point(b.name),button=PointerEventData.InputButton.Left };
            var hits=new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(e,hits);
            Assert.That(hits.Count,Is.Positive,key);
            Assert.That(hits[0].gameObject,Is.SameAs(b.gameObject),key);
            View.PointAt(e.position);
            Assert.That(b.isActiveAndEnabled && b.interactable,Is.True,key);
            Assert.That(ExecuteEvents.Execute(b.gameObject,e,ExecuteEvents.pointerClickHandler),Is.True);
        }

        private void Readable()
        {
            foreach(var text in View.GetComponentsInChildren<Text>().Where(x=>x.enabled))
                Assert.That(text.text,Is.Not.Empty.And.Not.Contains("No translation").And.Not.Contains("op.")
                    .And.Not.Contains("arty.").And.Not.Contains("{"),text.name);
        }

        private void DisableAutoPause()
        {
            Press("clock");
            Press("automaticPause");
            Press("vehicle");
        }

        [UnityTest]
        public IEnumerator MouseRouteAndIndependentOrdersSurviveReplay()
        {
            View.UseTestSlot();
            foreach(var key in new[]{"front","depart","drive1","drive2","drive0","arrive","station0","payload","elevation"})
            {
                yield return null;
                Mouse(key);
            }
            Assert.That(View.Order.Fire,Is.EqualTo(OpFire.Hold));
            string before=View.Run.Save();
            yield return null;
            View.PointAt(Point("Fire line",.8f));
            var first=View.Order.GetPost(0);
            Assert.That(first.Mode,Is.EqualTo(OpMode.Player));
            Assert.That(first.Track,Is.False);
            Assert.That(first.X,Is.EqualTo(4000));
            Assert.That(first.Angle,Is.EqualTo(38));
            Assert.That(first.Weapon,Is.EqualTo(RangeWeapon.HighExplosive));
            Mouse("station1");
            Mouse("control");
            Mouse("up");
            Assert.That(View.Order.GetPost(1).Mode,Is.EqualTo(OpMode.Player));
            Assert.That(View.Order.GetPost(0),Is.EqualTo(first));
            Mouse("station2");
            Mouse("control");
            Mouse("control");
            Assert.That(View.Order.GetPost(2).Mode,Is.EqualTo(OpMode.Hold));
            Mouse("cease");
            Assert.That(View.Order.Fire,Is.EqualTo(OpFire.Stop));
            Assert.That(View.Run.Save(),Is.EqualTo(before));
            yield return null;
            Mouse("execute");
            Step(8);
            Assert.That(View.Hull.Posts.Sum(x=>x.Fired),Is.Zero);
            Press("save");
            string expected=View.Run.Save();
            Press("menu");Press("menu");Press("load");
            Assert.That(View.Run.Save(),Is.EqualTo(expected));
            Assert.That(View.Order.GetPost(0),Is.EqualTo(first));
            Assert.That(View.Order.Fire,Is.EqualTo(OpFire.Stop));
            Assert.That(View.Run.Battle.Tick,Is.EqualTo(8));
            Readable();
        }

        [UnityTest]
        public IEnumerator ReconSelectionAndSmokeAreSingleUseCommands()
        {
            Battle();
            Press("recce");
            yield return null;
            View.PointAt(Point("Fire line",.35f));
            Assert.That(View.Order.ScoutX,Is.EqualTo(1750));
            Press("intercept");
            Assert.That(View.Hull.Posts.Where(p=>p.Light).All(p=>View.Order.GetPost(p.Id).Mode==OpMode.Patrol),Is.True);
            Press("vehicle");Press("deploy");
            Press("clock");Press("shorter");
            Press("execute");
            Assert.That(View.Hull.SmokeCharges,Is.EqualTo(1));
            Assert.That(View.Order.Smoke,Is.False);
            Press("recce");
            Assert.That(View.OnPatrol,Is.True);
            Step(7);
            Assert.That(View.Run.Battle.Intel.SmokeLeft,Is.Positive);
            Press("vehicle");
            Assert.That(Command("deploy").interactable,Is.False);
            Press("execute");
            Step(7);
            Assert.That(View.Hull.SmokeCharges,Is.EqualTo(1));
            Assert.That(View.Hull.Posts.Sum(p=>p.Fired),Is.Zero);
            Assert.That(View.Run.Battle.Tick,Is.EqualTo(14));
            Assert.That(View.Run.Battle.Intel.SmokeLeft,Is.Zero);
            Readable();
        }

        [UnityTest]
        public IEnumerator PlaybackRateAndInterruptionRespectSingleClock()
        {
            Battle();
            foreach(float expected in new[]{2f,4f,.25f,.5f,1f})
            {
                Press("pace");
                Assert.That(View.Speed,Is.EqualTo(expected));
            }
            Press("execute");
            Step(1.35);
            Press("execute");
            int tick=View.Hull.Tick;
            Assert.That(View.Paused,Is.True);
            Step(50);
            Press("station0");
            Assert.That(Command("control").IsInteractable(),Is.False);
            Assert.That(View.Hull.Tick,Is.EqualTo(tick));
            Press("break");
            Step(3);
            Assert.That(View.Planning,Is.True);
            Assert.That(View.Hull.Tick,Is.EqualTo(tick+1));
            Press("clock");Press("withdraw");
            Step(8);
            Assert.That(View.Run.Result,Is.EqualTo(OpOutcome.Retreat));
            Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Report));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ContactPausesBeforeHeavyFireAndSightAllowsLocalTargeting()
        {
            Battle();
            Press("repeatFront");Press("execute");
            for(int n=0;n<130 && !View.Run.Battle.Intel.Visual;n++) Step(1);
            Assert.That(View.Run.Battle.Intel.Visual,Is.True);
            Assert.That(View.Contact,Is.False,"The sighting is still being played back");
            Assert.That(Command("channel").interactable,Is.False);
            Step(130);
            Assert.That(Command("channel").interactable,Is.True);
            Assert.That(View.Contact,Is.True);
            Assert.That(View.Paused || View.Planning,Is.True);
            Assert.That(View.Hull.Posts.Sum(p=>p.Fired),Is.Zero);
            if(View.Paused) {Press("break");Step(3);}
            Assert.That(View.Planning,Is.True);
            Press("station0");Press("expand");
            yield return null;
            string save=View.Run.Save();
            var pt=Point("Wide view",.4f);
            View.Navigate(pt,1,Vector2.zero);
            View.PointAt(pt);
            var first=View.Order.GetPost(0);
            Assert.That(first.Track && first.Mode==OpMode.Player,Is.True);
            Assert.That(first.Offset,Is.Negative);
            View.Navigate(pt,0,new Vector2(-60,10));
            yield return null;
            Mouse("restoreView");
            Assert.That(View.Order.GetPost(0),Is.EqualTo(first),"Closing the scope must never designate a target");
            Press("frontView2");Press("channel");
            Assert.That(View.Order.GetPost(0),Is.EqualTo(first));
            Assert.That(View.Order.GetPost(1).Mode,Is.EqualTo(OpMode.Crew));
            Assert.That(View.Run.Save(),Is.EqualTo(save));
            yield return null;
        }

        [UnityTest]
        public IEnumerator MovingPatrolDrawsFireFromIndependentStations()
        {
            string path=Evidence("Forward");
            var scale=Time.timeScale;
            try
            {
                Time.timeScale=0;
                BastionTexts.TrySetLanguage("ru");
                yield return null;
                Battle(true);
                DisableAutoPause();
                Press("weapons");
                Press("v2");
                Press("repeatFront");
                Press("execute");
                Step(15);
                Press("recce");
                Assert.That(View.OnPatrol,Is.True);
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-patrol");
                Press("vehicle");
                Step(36);
                Press("station1");
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-bow");
                Readable();
                Step(170);
                var posts=View.Hull.Posts;
                Assert.That(posts[1].Fired,Is.Positive,"Bow laser");
                Assert.That(posts.Where(p=>p.Light).Sum(p=>p.Fired),Is.Positive,"Defensive bursts");
                Assert.That(posts[0].Fired,Is.Positive);
                Assert.That(posts[4].Fired,Is.Positive);
                Assert.That(View.Run.PatrolGone,Is.True);

                if(Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_FRONT")!="1") yield break;
                Press("menu");Press("menu");
                yield return ShowcaseRecording.Record(View.ViewCamera,System.IO.Path.Combine(path,"Front.mp4"),55,
                    ()=>Press("frame0"),f=>
                    {
                        switch(f)
                        {
                            case 35: Press("frame1"); break;
                            case 64: Press("frame2"); break;
                            case 96: Press("frame3"); break;
                            case 128: Press("frame0"); Press("front"); break;
                            case 190: Press("depart"); break;
                            case 372: Press("drivehome"); break;
                            case 400: Press("drive1"); break;
                            case 495: Press("drive2"); break;
                            case 600: Press("drive0"); Press("park"); break;
                            case 710: Press("arrive"); break;
                            case 760: Press("weapons");Press("v2");break;
                            case 790: Press("pace");Press("pace");Press("repeatFront");Press("execute");break;
                            case 848: Press("recce");break;
                            case 1000: Press("vehicle");break;
                            case 1064: Press("station0");break;
                            case 1105: if(View.Contact) Press("expand");break;
                            case 1192: if(Command("restoreView").isActiveAndEnabled) Press("restoreView"); break;
                            case 1215: Press("station1");break;
                            case 1255: Press("frontView1"); break;
                        }
                        if(f>=262 && f<312)
                            View.Navigate(new Vector2(View.ViewCamera.pixelWidth*.52f,View.ViewCamera.pixelHeight*.41f),.155f,Vector2.zero);
                        View.AdvancePlayback(1.0/30);
                    });
            }
            finally {Time.timeScale=scale;}
        }

        [UnityTest]
        public IEnumerator LiveFrontTour()
        {
            string path=Evidence("Front");
            IEnumerator Frame(string caption,int w=1920,int h=1080)
            {
                yield return null;
                Readable();
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,caption,w,h);
            }
            var speed=Time.timeScale;
            try
            {
                Time.timeScale=0;
                BastionTexts.TrySetLanguage("ru");
                yield return Frame("01-garrison");
                Press("front");Press("point2");
                Press("depart");
                Step(9);
                yield return Frame("02-march");
                Press("drive1");
                yield return Frame("03-posts");
                Press("drive2");
                yield return Frame("04-watch");
                Press("arrive");
                DisableAutoPause();
                yield return Frame("05-deploy",1366,768);
                Press("weapons");
                Press("execute");Step(8);
                Press("recce");
                yield return Frame("06-scout");
                Press("vehicle");
                int turns=1;
                while(turns<18 && !View.Contact && View.Planning)
                {
                    Press("execute");
                    Step(8);
                    turns++;
                }
                Assert.That(View.Contact,Is.True,"Recon must find the defended redoubt");
                Press("station0");
                yield return Frame("07-battery");
                Press("expand");
                yield return Frame("08-optics");
                Press("restoreView");
                Press("channel");Press("channel");Press("channel");
                Press("frontView1");
                for(int j=0;j<12 && View.Planning && View.Hull.Roof.Report==null;j++)
                {
                    Press("execute");Step(8);
                }
                Assert.That(View.Hull.Roof.Fired,Is.Positive);
                yield return Frame("09-contact");
                if(View.Planning)
                {
                    Press("safety");Press("language");
                    yield return Frame("10-service",1280,800);
                    Press("language");Press("clock");
                    yield return Frame("11-tempo");
                }
                while(turns++<60 && View.Planning) {Press("execute"); Step(8);}
                // A suppression can end the current order before its last
                // phase. Wait for in-flight shells and the rescue parties.
                if(View.Playing && View.Run.Battle.Stopped) Step(48);
                Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Report));
                Assert.That(View.Run.Result,Is.EqualTo(OpOutcome.Suppressed));
                yield return Frame("12-outcome");
                Press("continue");Press("depart");Press("arrive");
                Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Victory));
                yield return Frame("13-home");
            }
            finally { Time.timeScale=speed; }
        }
    }
}
#endif
