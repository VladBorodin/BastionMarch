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
