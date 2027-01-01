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
    public sealed class OperationTacticsViewTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;
        private void Step(double phases)=>View.AdvancePlayback(phases*View.PhaseDuration/View.Speed);

        private void Readable()
        {
            Canvas.ForceUpdateCanvases();
            foreach(var text in View.GetComponentsInChildren<Text>().Where(t=>t.isActiveAndEnabled))
                Assert.That(text.text,Does.Not.Contain("No translation").And.Not.Contains("op.")
                    .And.Not.Contains("yard.").And.Not.Contains("{").And.Not.Contains("[key:"),text.name);
        }

        [UnityTest]
        public IEnumerator ManualPaceChangeCancelsOnlyTheTemporaryRepeat()
        {
            View.UseTestSlot();
            Press("commissionStock");
            Press("depart");
            Press("arrive");
            int phases=View.Order.Phases;
            Press("clock");
            Press("untilContact");
            Assert.IsTrue(View.UntilContact);
            Press("pace");
            Assert.IsFalse(View.Loop);
            Assert.IsFalse(View.UntilContact);
            Step(2*phases+1);
            Assert.AreEqual(phases,View.Run.Battle.Tick);
            Assert.IsTrue(View.Planning);
            Press("repeatFront");
            Press("pace");
            Assert.IsTrue(View.Loop);
            Assert.IsFalse(View.UntilContact);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FastApproachBreaksOnFirstReportAndRestoresTheChosenSpeed()
        {
            var path=Evidence("TacticalApproach");
            View.UseTestSlot();
            float time=Time.timeScale;
            try
            {
                Time.timeScale=0;
                Assert.IsTrue(BastionTexts.TrySetLanguage("ru"));
                yield return null;
                Assert.IsTrue(View.Hull.Tactical);
                Assert.That(View.Hull.Posts,Has.Count.EqualTo(8));
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-hangar",1600,900);
                Press("commissionStock");
                Press("depart");
                Press("arrive");
                Assert.AreEqual(OpFire.Hold,View.Order.Fire);
                float pace=View.Speed;
                Press("clock");
                Readable();
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-order",1600,900);
                Press("untilContact");
                Assert.IsTrue(View.UntilContact);
                Assert.AreEqual(8,View.Speed);
                Step(245);
                Assert.IsFalse(View.UntilContact);
                Assert.That(View.Speed,Is.EqualTo(pace));
                Assert.IsTrue(View.Paused || View.Planning);
                Assert.That(View.Run.Battle.Tick,Is.InRange(2,240));
                Assert.That(View.Hull.Posts.Where(p=>p.Artillery).All(p=>p.Fired==0),Is.True);
                int tick=View.Hull.Tick;
                Step(30);
                Assert.AreEqual(tick,View.Hull.Tick);
                Press("vehicle");
                Readable();
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"03-contact",1600,900);
            }
            finally { Time.timeScale=time; }
        }

        [UnityTest]
        public IEnumerator WeakOutpostCanBurnWithoutAnOmniscientTargetOrAnOrderToFire()
        {
            var path=Evidence("Garrison");
            View.UseTestSlot();
            Assert.IsTrue(BastionTexts.TrySetLanguage("ru"));
            yield return null;
            Press("commissionStock");
            Press("point2");
            Press("opposition");
            Assert.AreEqual(OpGarrison.Outpost,View.Run.Garrison);
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-outpost",1600,900);
            Press("depart");
            Press("arrive");
            Assert.IsFalse(View.Contact);
            Assert.IsNull(View.Run.Battle.VisibleBearing);
            Press("repeatFront");
            Press("execute");
            Step(64);
            Assert.That(View.Run.Stage,Is.EqualTo(OpStage.Report));
            Assert.AreEqual(OpDecision.Scuttled,View.Run.Battle.Decision);
            Assert.AreEqual(0,View.Hull.Posts.Sum(p=>p.Fired));
            Assert.IsFalse(View.Contact);
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-evacuation",1600,900);
            Assert.IsTrue(BastionTexts.TrySetLanguage("en"));
            yield return null;
            Readable();
            Press("save");
            Press("continue");
            Assert.IsTrue(View.Run.BaseGone);
        }

        [UnityTest]
        public IEnumerator GuardPostKeepsItsOwnHullAndDispositionAcrossReload()
        {
            var run=OperationRun.Sortie(OpBlueprint.Flagship(OpFrame.Tracked));
            Assert.IsTrue(run.SetGarrison(OpGarrison.Guard));
            Assert.IsTrue(run.Depart(OpPlace.Redoubt,ConvoyRoute.Road));
            Assert.IsTrue(run.Arrive());
            var b=run.Battle;
            var cmd=b.InitialOrder;
            cmd.Fire=OpFire.Ready;
            while(b.Tick<320 && !b.Intel.Visual && run.Stage==OpStage.Battle)
            {
                Assert.IsTrue(run.Issue(b.Time,cmd));
                while(b.Active) Assert.IsTrue(run.Step(b.Time));
                cmd.Scout=ScoutOrder.Keep;
            }
            Assert.IsTrue(b.Intel.Visual);
            Assert.AreEqual(2,b.Observed.Decks);
            Assert.That(b.VisibleBearing,Is.Not.Null);
            var stored=run.Save();
            Assert.IsTrue(View.RestoreOperation(stored));
            yield return null;
            Assert.IsTrue(View.Contact);
            Assert.AreEqual(b.VisibleBearing,View.Run.Battle.VisibleBearing);
            Assert.AreEqual(stored,View.Run.Save());
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,Evidence("GuardPost"),"01-sighting",1600,900);
        }
    }
}
#endif
