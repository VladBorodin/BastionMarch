#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationBatteryPageTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;

        private void Readable()
        {
            Canvas.ForceUpdateCanvases();
            foreach(var text in View.GetComponentsInChildren<Text>().Where(x=>x.enabled))
                Assert.That(text.text,Does.Not.Contain("No translation").And.Not.Contains("op.")
                    .And.Not.Contains("yard.").And.Not.Contains("{").And.Not.Contains("[key:"),text.name);
        }

        [UnityTest]
        public IEnumerator EveryPageControlsItsOwnGunsAndOrdersSurviveLanguageChanges()
        {
            View.UseTestSlot();
            Assert.IsTrue(View.Launch(OpBlueprint.Exhibition(OpFrame.Tracked)));
            Press("depart");
            Press("arrive");
            var before=View.Run.Save();
            var h=View.Hull;
            Assert.AreEqual(7,h.Posts.Count);
            var path=Evidence("BatteryPage");
            Assert.IsTrue(BastionTexts.TrySetLanguage("ru"));
            yield return null;
            Assert.IsFalse(Command("previousPosts").IsInteractable());
            Press("nextPosts");
            Assert.IsFalse(Command("nextPosts").IsInteractable());
            Assert.IsFalse(Command("station3").isActiveAndEnabled);
            var first=View.Order.GetPost(2);
            Press("station2");
            Press("control");
            Assert.AreEqual(OpMode.Player,View.Order.GetPost(6).Mode);
            Assert.AreEqual(first,View.Order.GetPost(2));
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-second-page",1600,900);
            yield return null;
            Press("previousPosts");
            Press("groups");
            Press("batteryAll");
            Press("batteryHold");
            Assert.IsTrue(h.Posts.All(p=>View.Order.GetPost(p.Id).Mode==OpMode.Hold));
            Press("batteryCrew");
            Press("batteryDefense");
            Press("batteryPatrol");
            foreach(var gun in h.Posts)
                Assert.AreEqual(gun.Intercepts ? OpMode.Patrol : OpMode.Crew,View.Order.GetPost(gun.Id).Mode);
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-batteries",1600,900);
            yield return null;
            Assert.IsTrue(BastionTexts.TrySetLanguage("en"));
            yield return null;
            Readable();
            Press("batteryDirect");
            Assert.IsTrue(Command("batteryPatrol").IsInteractable());
            Press("batteryPatrol");
            Assert.IsTrue(h.Posts.Any(p=>p.InGroup(OpBatteryGroup.Direct)));
            foreach(var gun in h.Posts.Where(p=>p.InGroup(OpBatteryGroup.Direct)))
                Assert.AreEqual(OpMode.Patrol,View.Order.GetPost(gun.Id).Mode);
            Press("vehicle");
            Assert.IsFalse(View.Order.ChargeShieldsFirst);
            Press("energyPriority");
            Assert.IsTrue(View.Order.ChargeShieldsFirst);
            Readable();
            Assert.AreEqual(before,View.Run.Save());
            Press("clock");
            Readable();
            Press("execute");
            Assert.IsTrue(View.Run.Battle.LastOrder.ChargeShieldsFirst);
        }

        [UnityTest]
        public IEnumerator RecordedBM4DirectGroupRetainsItsOriginalModes()
        {
            var run=OperationRun.Sortie(OpBlueprint.Exhibition(OpFrame.Tracked));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false));
            Assert.IsTrue(run.Arrive());
            Assert.IsTrue(View.RestoreOperation(run.Save()));
            yield return null;
            Press("groups");
            Press("batteryDirect");
            Assert.IsFalse(Command("batteryPatrol").IsInteractable());
        }

        [UnityTest]
        public IEnumerator FireDrillUsesTheSelectedRoomAndReturnsToTheSameDrawing()
        {
            View.UseTestSlot();
            Assert.IsTrue(BastionTexts.TrySetLanguage("ru"));
            Press("shipyard");
            yield return null;
            Assert.IsTrue(View.Drawing.Modern);
            Press("exhibition"); Press("exhibition");
            var draft=View.Drawing;
            Press("trial");
            Press("depart");
            Press("arrive");
            Assert.IsTrue(View.Run.Exercise);
            Assert.IsFalse(View.Run.ReadyToSave);
            Press("clock");
            while(View.Order.Phases>1) Press("shorter");
            Press("safety");
            Assert.IsFalse(Command("testDamage").IsInteractable());
            Press("frontView1");
            yield return null;
            Canvas.ForceUpdateCanvases();
            var room=View.Hull.Find(OpRole.Command);
            var body=View.GetComponentsInChildren<Transform>().Single(x=>x.name=="Operation hull");
            View.PointAt(View.ViewCamera.WorldToScreenPoint(body.TransformPoint((float)room.Center.X,
                (float)room.Center.Y,0)));
            Assert.AreEqual(room.Id,View.Inspected);
            int hp=room.Hp;
            Press("testDamage");
            Assert.AreEqual(room.Id,View.Run.Battle.ExerciseRoom);
            Assert.AreEqual(hp,room.Hp);
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,Evidence("FireExercise"),"01-service",1600,900);
            yield return null;
            Press("testDamage");
            Assert.AreEqual(-1,View.Run.Battle.ExerciseRoom);
            Press("testDamage");
            Press("execute");
            View.AdvancePlayback(1.05*View.PhaseDuration/View.Speed);
            Assert.Less(room.Hp,hp);
            Assert.AreEqual(-1,View.Run.Battle.ExerciseRoom);
            Press("menu");
            if(View.Trial) Press("menu");
            Assert.IsFalse(View.Trial);
            Assert.AreSame(draft,View.Drawing);
            Assert.AreEqual(hp,draft.Build().Find(OpRole.Command).Hp);
        }

        [UnityTest]
        public IEnumerator AnUnarmedTransportCanDriveAndReconnoitreWithoutAGhostPost()
        {
            View.UseTestSlot();
            var p=OpBlueprint.Exhibition(OpFrame.Tracked);
            var rows=p.Rows.Select(row=>new string(row.Select(k=>k=='M' || OpWeapons.For(k)!=null ? 'X' : k).ToArray()));
            Assert.IsTrue(View.Launch(new OpBlueprint(p.Frame,rows,p.Armor,p.BowWeapon,modern:true)));
            Press("depart");
            Press("arrive");
            Assert.IsFalse(Command("station0").isActiveAndEnabled);
            Assert.IsFalse(Command("groups").isActiveAndEnabled);
            Assert.IsFalse(Command("weapons").IsInteractable());
            Assert.IsFalse(Command("cease").IsInteractable());
            Press("recce");
            Assert.IsFalse(Command("intercept").IsInteractable());
            Press("searchArea");
            Press("vehicle");
            Press("v2");
            Readable();
            yield return null;
            Assert.AreEqual(ScoutOrder.Send,View.Order.Scout);
            Assert.AreEqual(0,View.Order.PostCount);
            double from=View.Run.Battle.X;
            Press("execute");
            View.AdvancePlayback(2*View.PhaseDuration/View.Speed);
            Assert.AreEqual(from,View.Run.Battle.X);
            Assert.AreEqual(OpLandingStage.Open,View.Hull.Landing.Stage);
            View.AdvancePlayback(5*View.PhaseDuration/View.Speed);
            Assert.IsNotNull(View.Run.Battle.Intel.PatrolX);
            Assert.Greater(View.Run.Battle.X,from);
        }
    }
}
#endif
