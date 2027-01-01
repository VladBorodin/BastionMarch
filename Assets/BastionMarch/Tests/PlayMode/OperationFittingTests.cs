#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationFittingTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;
        private Transform Part(string name)=>View.GetComponentsInChildren<Transform>().Single(x=>x.name==name);

        private void Focus(float x,float y,float size,float blend=1)
        {
            var c=View.ViewCamera;
            var target=Part("Operation hull").TransformPoint(x,y,0);
            target.z=c.transform.position.z;
            c.transform.position=Vector3.Lerp(c.transform.position,target,blend);
            c.orthographicSize=Mathf.Lerp(c.orthographicSize,size,blend);
        }

        [UnityTest]
        public IEnumerator PaintNameAndExerciseBothHatchesWithoutAdvancingTheSimulation()
        {
            View.UseTestSlot();
            var path=Evidence("OperationFitting");
            Assert.That(BastionTexts.TrySetLanguage("ru"),Is.True);
            yield return null;
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-hangar",1600,900);
            Press("shipyard");
            yield return null;
            Press("paint");
            Press("coat4");
            yield return null;
            var previous=Keyboard.current;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                keyboard.MakeCurrent();
                Press("nameplate");
                foreach(char ch in "заря-17!") InputSystem.QueueTextEvent(keyboard,ch);
                yield return null;
                yield return null;
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-stencil",1600,900);
                Press("acceptName");
                Assert.That(View.Drawing.Marking,Is.EqualTo("ЗАРЯ-17"));
                Press("nameplate"); Press("clearName"); Press("discardName");
                Assert.That(View.Drawing.Marking,Is.EqualTo("ЗАРЯ-17"));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                previous?.MakeCurrent();
            }
            yield return null;
            Assert.That(View.Drawing.Paint,Is.EqualTo(4));
            var speed=Time.timeScale;
            const int seconds=24;
            try
            {
                Time.timeScale=0;
                void Tick(int f)
                {
                    switch(f)
                    {
                        case 72: Press("coat5"); break;
                        case 128: Press("coat3"); break;
                        case 178: Press("coat4"); break;
                        case 221: Press("sample2"); break;
                        case 383: Press("liftTest"); break;
                        case 691: Press("liftTest"); break;
                    }
                    View.AdvancePlayback(1d/30);
                    var h=View.Hull;
                    var shaft=h.Lifts.Single();
                    float x=shaft.X*3+1.5f;
                    if(f>=221 && f<383)
                        Focus(x+6,5,6.8f,Mathf.SmoothStep(0,1,(f-221)/43f));
                    if(f>=383 && f<691)
                    {
                        Focus(x,4.7f,7.85f);
                        var car=Part("Freight car");
                        if(f==467) Assert.That(car.localPosition.y,Is.InRange(2f,7f));
                        if(f==532)
                        {
                            Assert.That(car.localPosition.y,Is.EqualTo((float)h.Height-2).Within(.02f));
                            Assert.That(View.GetComponentsInChildren<Transform>().Count(tr=>
                                tr.name=="Roof hatch" && Mathf.Abs(tr.localPosition.x)>1),Is.EqualTo(2));
                        }
                    }
                    Assert.That(h.Tick,Is.Zero);
                    Assert.That(shaft.Stage,Is.EqualTo(OpLiftStage.Idle));
                    Assert.That(shaft.Deck,Is.Zero);
                    Assert.That(h.Tripod,Is.Null);
                }
                if(System.Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_FITTING")=="1")
                    yield return ShowcaseRecording.Record(View.ViewCamera,System.IO.Path.Combine(path,"Fitting.mp4"),
                        seconds,()=>{},Tick);
                else for(int f=0;f<seconds*30;f++)
                {
                    Tick(f);
                    if(f%60==0) yield return null;
                    if(f==26 || f==317 || f==467 || f==532 || f==680)
                        yield return ShowcaseRecording.Frame(View.ViewCamera,path,"view-"+f,1600,900);
                }
                Assert.That(Part("Freight car").localPosition.y,Is.Zero);
            }
            finally { Time.timeScale=speed; }
            Press("backToPlan"); Press("store");
            Press("undo"); Press("recall"); Press("recall");
            Assert.That(View.Drawing.Paint,Is.EqualTo(4));
            Press("commission"); Press("save");
            Press("menu"); Press("menu"); Press("load");
            Assert.That(View.Hull.Design.Marking,Is.EqualTo("ЗАРЯ-17"));
            Assert.That(View.Hull.Design.Paint,Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator LandingFromAnAssaultBayWithoutAGarage()
        {
            var d=new OperationDraft(OpBlueprint.Template(OpFrame.Tracked));
            d.Commit(d.Stroke(20,0,21,0,'X'));
            Assert.That(View.Launch(d.Paint(14,1,'I')),Is.True);
            yield return Freight(true);
        }

        [UnityTest]
        public IEnumerator HangarLaunchesTheInspectedHullWithAWorkingRoofLift()
        {
            var design=View.Hull.Design;
            Press("commissionStock");
            Assert.That(View.Hull.Design,Is.SameAs(design));
            yield return Freight(false);
        }

        private IEnumerator Freight(bool infantry)
        {
            var path=Evidence(infantry ? "OperationLanding" : "OperationTripod");
            Assert.That(BastionTexts.TrySetLanguage("ru"),Is.True);
            yield return null;
            Press("ai"); Press("depart"); Press("arrive");
            var h=View.Hull;
            var shaft=h.Lifts.Single();
            if(infantry)
            {
                Press("recce");
                foreach(string key in new[]{"unit","searchArea","bringBack","noTask"})
                    Assert.That(Command(key).interactable,Is.False,key);
                Assert.That(View.Order.Scout,Is.EqualTo(ScoutOrder.Keep));
            }
            Press("safety"); Press("openLift");
            Assert.That(Command("toKeel").interactable,Is.EqualTo(infantry));
            Press(infantry ? "toKeel" : "toRoof");
            Assert.That(shaft.Stage,Is.EqualTo(OpLiftStage.Collect));
            Assert.That(h.Tick,Is.Zero);
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-command",1600,900);
            for(int i=0;i<3 && !(infantry ? shaft.OnGround : h.Tripod!=null);i++)
            {
                Press("execute");
                for(int f=0;f<40 && View.Playing;f++) View.AdvancePlayback(View.PhaseDuration/View.Speed);
                Assert.That(View.Planning,Is.True);
            }
            View.AdvancePlayback(.1);
            yield return null;
            var speed=Time.timeScale;
            try
            {
                Time.timeScale=0;
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-action",1600,900);
                if(infantry)
                {
                    int count=h.Crew.People.Count(p=>p.Outside);
                    Assert.That(count,Is.GreaterThanOrEqualTo(2));
                    Assert.That(View.GetComponentsInChildren<SpriteRenderer>().Count(r=>r.enabled &&
                        r.name=="Landing party"),Is.EqualTo(count));
                    Focus(shaft.X*3+3,-1.7f,4.65f);
                }
                else
                {
                    Assert.That(h.Tripod,Is.Not.Null);
                    var socket=Part("Operation hull").InverseTransformPoint(Part("Roof tripod").position);
                    Assert.That(socket.x,Is.EqualTo((float)h.Tripod.Pivot.X).Within(.001f));
                    Focus(socket.x+1,socket.y-1,4.2f);
                }
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"03-detail",1600,900);
                if(infantry)
                {
                    Press("stow"); Press("execute");
                    View.AdvancePlayback(View.PhaseDuration/View.Speed);
                    Assert.That(h.Crew.People.Any(p=>p.Outside),Is.False);
                }
            }
            finally { Time.timeScale=speed; }
        }
    }
}
#endif
