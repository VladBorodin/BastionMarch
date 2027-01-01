#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationReconPanelTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;

        private int Vehicles()
        {
            var inside=View.GetComponentsInChildren<Transform>().Single(x=>x.name=="Operation cutaway");
            return inside.GetComponentsInChildren<SpriteRenderer>().Count(r=>r.enabled && r.sprite &&
                r.sprite.name=="Cutaway • yard.motor");
        }

        private void Readable()
        {
            Canvas.ForceUpdateCanvases();
            foreach(var text in View.GetComponentsInChildren<Text>().Where(x=>x.enabled))
                Assert.That(text.text,Does.Not.Contain("No translation").And.Not.Contains("op.")
                    .And.Not.Contains("{").And.Not.Contains("[key:"),text.name);
        }

        private void Execute()
        {
            int phases=View.Order.Phases;
            Press("execute");
            View.AdvancePlayback((phases+.05)*View.PhaseDuration/View.Speed);
            Assert.IsTrue(View.Planning);
        }

        private void ClickStrip(string name,float x=.5f,float y=.5f)
        {
            Canvas.ForceUpdateCanvases();
            var strip=View.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Fire line");
            var item=name==strip.name ? strip : (RectTransform)strip.Find(name);
            Assert.IsTrue(item.GetComponent<Image>().isActiveAndEnabled,name);
            var position=item.TransformPoint(Rect.NormalizedToPoint(item.rect,new Vector2(x,y)));
            View.PointAt(RectTransformUtility.WorldToScreenPoint(View.ViewCamera,position));
        }

        [UnityTest]
        public IEnumerator CarrierAndBastionMarkersSelectDifferentRowsWithoutReissuingOrders()
        {
            Press("commissionStock");
            Press("ai");
            Press("depart");
            Press("arrive");
            Press("clock");
            while(View.Order.Phases>1) Press("shorter");
            Press("recce");
            for(int i=0;i<4 && View.Order.Kit!=EngineerMission.Carrier;i++) Press("unit");
            Assert.AreEqual(EngineerMission.Carrier,View.Order.Kit);
            ClickStrip("Fire line",.42f,.8f);
            Assert.AreEqual(2100,View.Order.ScoutX);
            Assert.AreEqual(ScoutOrder.Send,View.Order.Scout);
            Execute();
            Assert.IsTrue(View.OnPatrol);
            var battle=View.Run.Battle;
            Assert.AreEqual(EngineerMission.Carrier,battle.Intel.Mission);
            Assert.AreEqual(1,battle.Tick);
            string save=View.Run.Save();
            // The first step is still under the ship's map footprint.
            ClickStrip("Own vehicle");
            Assert.IsFalse(View.FollowingScout);
            Assert.IsTrue(Command("v1").isActiveAndEnabled);
            ClickStrip("Recon");
            Assert.IsTrue(View.OnPatrol);
            Assert.AreEqual(ScoutOrder.Keep,View.Order.Scout);
            Assert.AreEqual(2100,battle.LastOrder.ScoutX);
            Assert.AreEqual(save,View.Run.Save());
            Press("clock");
            while(View.Order.Phases<8) Press("longer");
            Press("recce");
            Press("execute");
            ClickStrip("Own vehicle");
            Assert.IsTrue(View.Playing && !View.OnPatrol);
            Press("recce");
            Press("execute");
            Assert.IsTrue(View.Paused && View.OnPatrol);
            int tick=battle.Tick;
            ClickStrip("Own vehicle");
            Assert.IsTrue(View.Paused && !View.OnPatrol);
            Assert.AreEqual(tick,battle.Tick);
            Press("execute");
            View.AdvancePlayback(8.1*View.PhaseDuration/View.Speed);
            Assert.IsTrue(View.Planning);
            ClickStrip("Recon");
            Assert.IsTrue(View.OnPatrol);
            ClickStrip("Fire line",.61f,.8f);
            Assert.AreEqual(3050,View.Order.ScoutX);
            save=View.Run.Save();
            Readable();
            var path=Evidence("CarrierReturn");
            yield return null;
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-carrier",1600,900);
            ClickStrip("Own vehicle",.92f);
            Assert.IsFalse(View.OnPatrol);
            Assert.AreEqual(ScoutOrder.Send,View.Order.Scout);
            Assert.AreEqual(3050,View.Order.ScoutX);
            Assert.AreEqual(EngineerMission.Carrier,View.Order.Kit);
            Assert.IsTrue(Command("v1").IsInteractable());
            yield return null;
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-bastion",1600,900);
            Press("station0");
            var post=View.Order.GetPost(0);
            ClickStrip("Own vehicle");
            Assert.AreEqual(post,View.Order.GetPost(0));
            Assert.IsTrue(Command("v1").isActiveAndEnabled);
            Assert.AreEqual(save,View.Run.Save());
        }

        [UnityTest]
        public IEnumerator GarageEmptiesAndTheSameTeamReturnsAfterRecall()
        {
            Press("commissionStock");
            Assert.AreEqual(2,View.Hull.PatrolReady);
            Assert.IsFalse(Command("motorOrder").IsInteractable());
            Press("motorSelected");
            Readable();
            Press("ai");
            Press("depart");
            Press("drive1");
            Assert.AreEqual(2,Vehicles());
            var path=Evidence("TacticalRecon");
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-parked",1600,900);
            Press("arrive");
            Press("frontView1");
            Press("clock");
            while(View.Order.Phases>1) Press("shorter");
            Press("recce");
            string save=View.Run.Save();
            Press("searchArea");
            Press("pulse");
            Assert.IsTrue(View.Order.Scan);
            Assert.AreEqual(save,View.Run.Save());
            Execute();
            Assert.IsFalse(View.Order.Scan);
            Assert.AreEqual(3,View.Hull.ScanLeft);
            var team=View.Hull.Crew.Team(View.Hull.PatrolTeam);
            Assert.IsTrue(team.People.All(p=>p.Outside));
            Press("vehicle");
            Assert.AreEqual(1,Vehicles());
            Press("frontView2");
            Press("frontView1");
            Assert.AreEqual(1,Vehicles());
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-sortie",1600,900);
            Press("recce");
            Press("bringBack");
            Execute();
            Press("vehicle");
            Assert.AreEqual(2,Vehicles());
            Assert.IsTrue(team.People.All(p=>!p.Outside));
            Readable();
            yield return null;
        }

        [UnityTest]
        public IEnumerator ATransmittedPlanIsNotALiveOpticalModelInEitherLanguage()
        {
            Press("commissionStock");
            Press("ai");
            Press("depart");
            Press("arrive");
            const BindingFlags internalState=BindingFlags.Instance|BindingFlags.NonPublic;
            var battle=View.Run.Battle;
            typeof(OperationEngagement).GetField("_west",internalState).SetValue(battle,2100d);
            typeof(OperationEngagement).GetField("_east",internalState).SetValue(battle,2990d);
            Press("v1");
            Press("recce");
            Press("noTask");
            Press("pulse");
            Execute();
            Assert.AreEqual(1,battle.Intel.Survey.Grade);
            Assert.IsFalse(View.Contact);
            Assert.IsTrue(Command("echoPlan").IsInteractable());
            Assert.IsFalse(Command("expand").IsInteractable());
            Assert.IsFalse(Command("pulse").IsInteractable());
            var plan=View.GetComponentsInChildren<Transform>().Single(x=>x.name=="Last transmitted scan");
            Assert.IsTrue(plan.GetComponentsInChildren<Image>().Length>4);
            var before=View.Run.Save();
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,Evidence("TacticalRecon"),"03-scan",1600,900);
            Press("echoPlan");
            Assert.IsFalse(plan.gameObject.activeInHierarchy);
            Press("language");
            yield return null;
            Press("echoPlan");
            Assert.IsTrue(plan.gameObject.activeInHierarchy);
            Readable();
            Assert.IsFalse(View.GetComponentsInChildren<Transform>().Any(x=>x.name=="Operation silhouette"));
            Assert.AreEqual(before,View.Run.Save());
        }
    }
}
#endif
