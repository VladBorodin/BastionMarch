#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationShieldArtTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Body => View.GetComponentsInChildren<Transform>().Single(x=>x.name=="Operation hull");
        private Transform[] Pulses => Body.GetComponentsInChildren<Transform>()
            .Where(x=>x.name.StartsWith("Shield discharge ")).ToArray();

        private void Step(double phases) => View.AdvancePlayback(phases*View.PhaseDuration/View.Speed);

        private IEnumerator Photograph(string path,string name,OpPoint anchor,float radius)
        {
            var camera=View.ViewCamera;
            var saved=camera.transform.position;
            float size=camera.orthographicSize;
            var panels=View.GetComponentsInChildren<Canvas>().Where(v=>v.enabled).ToArray();
            try
            {
                foreach(var panel in panels) panel.enabled=false;
                var pivot=Body.TransformPoint((float)anchor.X,(float)anchor.Y,0);
                camera.transform.position=new Vector3(pivot.x,pivot.y,saved.z);
                camera.orthographicSize=radius;
                yield return ShowcaseRecording.Frame(camera,path,name,1600,900);
                Assert.That(camera.orthographicSize,Is.EqualTo(radius).Within(.001f));
            }
            finally
            {
                camera.transform.position=saved;
                camera.orthographicSize=size;
                foreach(var panel in panels) if(panel) panel.enabled=true;
            }
        }

        // All frames come from the normal scene with its real AI, reveal
        // clock and controls. No fake damage, generator states or emitters.
        [UnityTest]
        public IEnumerator LiveProjectionInterceptionAndResumption()
        {
            string path=Evidence("OperationShield");
            float scale=Time.timeScale;
            try
            {
                Time.timeScale=0;
                var plan=OpBlueprint.Template(OpFrame.Tracked);
                var rows=plan.Rows.ToArray();
                rows[1]=rows[1].Remove(5,5).Insert(5,"JJGJJ");
                // The exact barrel graze and subsequent double overload
                // belong to the BM3 sequence. Exercise it through import.
                var log=OperationRun.Front(new OpBlueprint(plan.Frame,rows,plan.Armor,plan.BowWeapon)).Save();
                Assert.That(View.RestoreOperation(log),Is.True);
                Assert.That(View.Hull.Tactical,Is.False);
                Press("depart");
                Press("arrive");
                Press("clock");
                Press("automaticPause");
                Press("recce");
                Press("noTask");
                Press("vehicle");
                Press("v2");
                Assert.That(View.Order.Course,Is.EqualTo(1));
                var h=View.Hull;
                Assert.That(h.Shields.Count,Is.EqualTo(2));
                var b=View.Run.Battle;
                Assert.That(View.Run.Ai,Is.True);
                Press("execute");
                Step(2.4);
                Assert.That(h.Shields.All(s=>s.Active),Is.True);
                Press("frontView1");
                var racks=Body.Find("Operation cutaway").GetComponentsInChildren<SpriteRenderer>()
                    .Where(s=>s.sprite && s.sprite.name.EndsWith("yard.shield")).ToArray();
                Assert.That(racks.Length,Is.EqualTo(4));
                var room=h.Rooms[h.Shields[0].RoomId];
                yield return Photograph(path,"01-coils",room.Center+new OpPoint(4.5,0),4.95f);
                Press("frontView0");
                Step(5.6);
                Assert.That(View.Planning,Is.True);

                for(int phase=0;phase<80;phase++)
                {
                    if(View.Planning) Press("execute");
                    Assert.That(View.Playing && !View.Paused,Is.True);
                    if(h.ShieldHits.Count==0)
                    {
                        Step(1);
                        continue;
                    }
                    int count=h.ShieldHits.Count;
                    var first=h.ShieldHits[0];
                    Assert.That(b.Intel.Visual || !View.Contact,Is.True);
                    Assert.That(h.Scars.Single().Surface,Is.EqualTo(OpSurface.Barrel));
                    Assert.That(Pulses,Is.Empty,"No discharge before the observer's reveal time.");
                    double reveal=.15+.85*b.Reveal;
                    if(reveal>.06)
                    {
                        Step(reveal-.05);
                        Assert.That(Pulses,Is.Empty);
                        Step(.05);
                    }
                    else Step(reveal);
                    Assert.That(Pulses.Length,Is.EqualTo(count));
                    var pulse=Pulses.First();
                    var anchor=Body.InverseTransformPoint(pulse.position);
                    Assert.That(anchor.x,Is.EqualTo(first.Local.X).Within(.002));
                    Assert.That(anchor.y,Is.EqualTo(first.Local.Y).Within(.002));
                    Step(.13);
                    yield return Photograph(path,"02-interception",first.Local+new OpPoint(0,-1.7),6.4f);
                    Assert.That(pulse.gameObject.activeInHierarchy,Is.True);
                    Step(.33);
                    yield return Photograph(path,"03-wave",first.Local+new OpPoint(0,-2.7),8.3f);
                    int charge=h.ShieldCharge;
                    Press("frontViewfx");
                    Assert.That(Pulses,Is.Empty);
                    Press("frontViewfx");
                    Assert.That(Pulses,Is.Empty,"Restoring the view must not repeat a discharge.");
                    Assert.That(h.ShieldCharge,Is.EqualTo(charge));
                    // The next salvo exhausts both fields. Advance through its
                    // reveal before inspecting the collapse and re-ignition.
                    for(int i=0;i<8 && h.Shields.All(s=>s.Active);i++)
                    {
                        if(View.Planning) Press("execute");
                        Step(1);
                    }
                    Assert.That(h.Shields.All(s=>!s.Active),Is.True);
                    if(View.Playing && View.Progress<.15+.85*b.Reveal)
                        Step(.15+.85*b.Reveal-View.Progress+.01);
                    Step(.13);
                    yield return Photograph(path,"04-overload",first.Local+new OpPoint(0,-2.5),9.2f);
                    for(int i=0;i<5 && !h.Shields.All(s=>s.Active);i++)
                    {
                        if(View.Planning) Press("execute");
                        Step(1);
                    }
                    if(View.Playing && View.Progress<.15+.85*b.Reveal)
                        Step(.15+.85*b.Reveal-View.Progress+.01);
                    Step(.11);
                    Assert.That(h.Shields.All(s=>s.Active),Is.True);
                    yield return Photograph(path,"05-recovery",new OpPoint(h.Width*.5,h.Height*.5+1),23.65f);
                    yield break;
                }
                Assert.Fail("No real interception in the patrol encounter.");
            }
            finally {Time.timeScale=scale;}
        }
    }
}
#endif
