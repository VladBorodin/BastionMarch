#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ShipyardModernTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;
        private ShipyardGrid Grid=>View.GetComponentInChildren<ShipyardGrid>();
        private string Line(string name)=>View.GetComponentsInChildren<Text>()
            .First(x=>x.name==name && x.canvas.name=="Shipyard").text;

        private IEnumerator Open()
        {
            View.UseTestSlot();
            Press("shipyard");
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.IsFalse(View.Drawing.Modern);
            Press("upgradeYard");
            Assert.IsTrue(View.Drawing.Modern && View.Drawing.Review().Valid);
            Assert.IsTrue(Command("layFrame").isActiveAndEnabled);
        }

        private void Drag(int x,int y,int endX=-1,int endY=-1)
        {
            Canvas.ForceUpdateCanvases();
            var grid=Grid;
            var data=new PointerEventData(EventSystem.current)
            { position=grid.CellPosition(x,y),button=PointerEventData.InputButton.Left };
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(data,hits);
            Assert.AreSame(grid.gameObject,hits[0].gameObject);
            ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.pointerDownHandler);
            if(endX>=0)
            {
                data.position=grid.CellPosition(endX,endY);
                ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.dragHandler);
            }
            ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.pointerUpHandler);
        }

        private void Readable()
        {
            Canvas.ForceUpdateCanvases();
            foreach(var text in View.GetComponentsInChildren<Text>().Where(x=>x.canvas.name=="Shipyard"))
                Assert.That(text.text,Is.Not.Empty.And.Not.Contains("No translation").And.Not.Contains("yard.")
                    .And.Not.Contains("op.").And.Not.Contains("[key:").And.Not.Contains("{"),text.name);
        }

        [UnityTest]
        public IEnumerator RectangleIsReversibleAndCuttingTheFramePreservesEquipment()
        {
            yield return Open();
            Press("undo");
            Assert.IsFalse(View.Drawing.Modern);
            int posts=View.Drawing.Build().Posts.Count;
            Assert.AreEqual(5,posts);
            Assert.AreEqual(posts.ToString(),Line("amount9"));
            Assert.IsTrue(Command("partX").isActiveAndEnabled);
            Press("redo");
            Assert.AreEqual(posts.ToString(),Line("amount9"));
            Press("blank"); Press("blank");
            Drag(20,2,5,0);
            Assert.AreEqual(48,View.Drawing.Rows.Sum(r=>r.Count(c=>c=='X')));
            Press("fitSystems");
            Press("fitG");
            Drag(8,0);
            var withGenerator=View.Drawing;
            Drag(4,0);
            Assert.AreSame(withGenerator,View.Drawing);
            Press("bench0");
            Press("trimFrame");
            Drag(7,0,9,0);
            Assert.AreEqual(".G.",View.Drawing.Rows[0].Substring(7,3));
            Press("undo");
            Press("bench1");
            Drag(9,0);
            Assert.AreEqual((9,0,1,3),View.Drawing.Footprint(9,2));
            Press("tool1");
            Drag(9,1,10,1);
            Assert.That(View.Drawing.Rows.Take(3).All(row=>row[9]=='X' && row[10]=='S'),Is.True);
            Press("bench2");
            Press("fitw");
            Drag(13,0);
            Assert.AreEqual((13,0,2,3),View.Drawing.Footprint(14,2));
            Press("tool2");
            Drag(13,0,16,0);
            Assert.That(View.Drawing.Rows.Take(3).All(row=>row.Substring(13,5)=="wwXww"),Is.True);
            Press("tool3");
            Drag(17,1);
            Assert.That(View.Drawing.Rows.Take(3).All(row=>row.Substring(13,5)=="wwXXX"),Is.True);
            Assert.IsFalse(Command("commission").interactable);
            Press("store");
            var snapshot=OperationDrawing.Write(View.Drawing);
            Press("undo");
            Press("recall"); Press("recall");
            Assert.AreEqual(snapshot,OperationDrawing.Write(View.Drawing));
            Assert.IsTrue(View.Drawing.Modern);
            Readable();
        }

        [UnityTest]
        public IEnumerator CtrlClickRemovesOneWholeMountButCtrlDragDoesNotDeleteAnything()
        {
            using var isolation=new SceneInputProfile();
            var old=Keyboard.current;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                keyboard.MakeCurrent();
                yield return Open();
                Press("bench2");
                var start=View.Drawing;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.LeftCtrl));
                yield return null;
                Assert.IsTrue(Keyboard.current.ctrlKey.isPressed);
                Drag(16,4,17,4);
                Assert.AreSame(start,View.Drawing);
                Drag(17,4);
                Assert.AreEqual("XXYY",View.Drawing.Rows[4].Substring(16,4));
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
                Press("undo");
                Assert.AreEqual(start.Rows,View.Drawing.Rows);
                Press("tool3");
                foreach(var x in new[]{11,16,18,20}) Drag(x,4);
                Drag(26,0);
                Assert.IsTrue(View.Drawing.Review().Valid);
                Assert.IsFalse(View.Drawing.Mandatory('M'));
                Assert.IsEmpty(View.Drawing.Build().Posts);
                Press("sheet2");
                Assert.AreEqual(BastionTexts.Ui("yard.noSupply"),Line("use"));
                Readable();
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                old?.MakeCurrent();
            }
        }

        [UnityTest]
        public IEnumerator FittingOutUsesTheRealCatalogueShieldEstimateAndTrialBlueprint()
        {
            yield return Open();
            var path=Evidence("ShipyardModern");
            Assert.IsTrue(BastionTexts.TrySetLanguage("ru"));
            yield return null;
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-frame",1600,900);
            yield return null;
            Press("fitSystems");
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-systems",1600,900);
            yield return null;
            Press("bench3");
            Press("emitter2");
            Drag(5,1);
            var fitted=View.Drawing.Build();
            Assert.AreEqual(1,fitted.Shields.Count);
            var warm=fitted.PredictShieldLaunch();
            Assert.Greater(warm.All,0);
            Assert.AreEqual(BastionTexts.Ui("yard.fieldLaunch",warm.First,warm.All),Line("fieldWarm"));
            Assert.AreEqual(fitted.Shields[0].Capacity,fitted.ShieldCapacity);
            Readable();
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-shields",1600,900);
            yield return null;
            Press("exhibition"); Press("exhibition");
            var demo=View.Drawing;
            Assert.IsTrue(demo.Review().Valid);
            var budget=demo.Review();
            Assert.AreEqual(demo.Build().Posts.Count.ToString(),Line("amount9"));
            Assert.AreEqual(budget.PatrolCost+" / "+budget.ReturnCost,Line("amount10"));
            Assert.AreEqual(budget.ManeuverCost.ToString(),Line("amount11"));
            for(int locale=0;locale<2;locale++)
            {
                if(locale==1) { Press("locale"); yield return null; }
                Press("bench1");
                Press("fita");
                Readable();
                Press("bench2");
                foreach(char key in "TYNU"+OpBlueprint.NewKeys.Substring(1))
                {
                    Press("fit"+key);
                    Assert.IsTrue(Command("fit"+key).isActiveAndEnabled);
                    Assert.AreEqual(BastionTexts.Ui("yard."+(OpBlueprint.NewKeys.Contains(key) ?
                        "armInfo" : "modernUse")+key),Line("use"));
                }
                Press("fitt");
                Assert.That(Line("hint"),Does.Contain(OpWeapons.For('t').ReachFor(RangeWeapon.Standard).ToString()));
                Readable();
                Assert.AreSame(demo,View.Drawing);
                yield return ShowcaseRecording.Frame(View.ViewCamera,path,"03-catalogue-"+locale,1600,900);
                yield return null;
            }
            Press("trial");
            Assert.IsTrue(View.Trial);
            Assert.AreEqual(OperationDrawing.Write(demo),OperationDrawing.Write(View.Run.Player.Design));
            Press("menu");
            Assert.IsFalse(View.Trial);
            Assert.AreSame(demo,View.Drawing);
            Readable();
        }
    }
}
#endif
