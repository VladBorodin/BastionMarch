#if UNITY_EDITOR
using System.Collections;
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
    public sealed class ShipyardBlockTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;

        private string Line(string name)=>View.GetComponentsInChildren<Text>()
            .Single(t=>t.name==name && t.canvas.name=="Shipyard").text;

        private void Click(int x,int y)
        {
            Canvas.ForceUpdateCanvases();
            var grid=View.GetComponentInChildren<ShipyardGrid>();
            var data=new PointerEventData(EventSystem.current)
            { position=grid.CellPosition(x,y),button=PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.pointerUpHandler);
        }

        [UnityTest]
        public IEnumerator WidthAndHeightAreExplicitInBothLanguagesShelfAndTrial()
        {
            using var isolation=new SceneInputProfile();
            View.UseTestSlot();
            var path=Evidence("ShipyardBlocks");
            Assert.IsTrue(BastionTexts.TrySetLanguage("ru"));
            Press("shipyard");
            yield return null;
            var basis=View.Drawing;
            Press("fitSystems");
            Assert.IsFalse(Command("size22").interactable);
            Press("tool3");
            Click(4,0);
            Press("fitF");
            Click(3,0);
            Press("size21");
            Assert.AreEqual(BastionTexts.Ui("yard.partSize",2,1,14000,-1,2),Line("partData"));
            Click(4,0);
            Assert.AreEqual((3,0,1,1),View.Drawing.Footprint(3,0));
            Assert.AreEqual((4,0,2,1),View.Drawing.Footprint(5,0));
            Assert.AreEqual(basis.TacticalReview().FuelLimit,View.Drawing.TacticalReview().FuelLimit);
            Assert.That(Line("hint"),Does.Contain("24000"));
            StringAssert.StartsWith("D3:",OperationDrawing.Write(View.Drawing));
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-tank-size",1600,900);
            yield return null;
            Press("fitI");
            Assert.IsFalse(Command("size31").interactable);
            Assert.IsFalse(Command("size41").interactable);
            Press("size22");
            var before=View.Drawing;
            Click(14,0); // Shaft in the second column
            Assert.AreSame(before,View.Drawing);
            Click(13,0);
            var ready=View.Drawing;
            Assert.AreEqual((13,0,2,2),ready.Footprint(14,1));
            StringAssert.StartsWith("D5:",OperationDrawing.Write(ready));
            Assert.IsTrue(Command("trial").interactable);
            Assert.AreEqual(BastionTexts.Ui("yard.partSize",2,2,12000,-2,12),Line("partData"));
            Assert.That(Line("pointer"),Does.Contain("2×2"));
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-armoury-ru",1600,900);
            yield return null;
            Press("locale");
            yield return null;
            Assert.AreEqual("en",BastionTexts.CurrentLanguageCode);
            Assert.AreSame(ready,View.Drawing);
            Assert.AreEqual(BastionTexts.Ui("yard.partSize",2,2,12000,-2,12),Line("partData"));
            Assert.That(Line("hint"),Does.Contain(BastionTexts.Ui("yard.blockLevels")));
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"03-armoury-en");
            yield return null;
            Press("sheet1");
            Assert.AreSame(ready,View.Drawing);
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"03b-access",1600,900);
            yield return null;
            Press("sheet0");
            Press("store");
            Press("undo");
            Assert.AreSame(before,View.Drawing);
            Press("recall"); Press("recall");
            Assert.IsTrue(OperationDrawing.Same(ready,View.Drawing));

            Press("inspectHull");
            Press("sample1");
            yield return null;
            Assert.IsTrue(OperationDrawing.Same(ready,View.Hull.Design));
            yield return Detail(path,"04-fuel-cells",4.5f,1,3.55f);
            var body=View.GetComponentsInChildren<Transform>().Single(x=>x.name=="Operation hull");
            var deck=body.Find("Operation cutaway");
            Sprite Tank(int x,int pixels)
            {
                var h=View.Hull;
                var room=h.Rooms.Single(r=>r.X+h.DesignLeft==x && r.Y==0);
                var art=deck.GetComponentsInChildren<SpriteRenderer>().Single(s=>
                    s.name=="Station" && s.transform.parent.name=="Operation "+room.Role &&
                    Vector2.Distance(deck.InverseTransformPoint(s.transform.position),
                        new Vector2((float)room.Center.X,(float)room.Center.Y))<.001f);
                Assert.AreEqual(Vector3.one,art.transform.localScale);
                Assert.AreEqual(Vector3.one,art.transform.parent.localScale);
                Assert.AreEqual(pixels,art.sprite.rect.width);
                Assert.AreEqual(2,art.sprite.bounds.size.y,.001f);
                Assert.AreEqual((x==3 ? 3 : 6),art.sprite.bounds.size.x,.001f);
                return art.sprite;
            }
            Assert.AreNotSame(Tank(3,504).texture,Tank(4,750).texture);
            yield return Detail(path,"05-armoury",14,2,3.45f);
            Press("backToPlan");
            Press("trial");
            Assert.IsTrue(OperationDrawing.Same(ready,View.Run.Player.Design));
            Assert.AreEqual(2,View.Run.Player.Crew.Teams.Count(t=>t.Role==OpRole.Assault));
        }

        [UnityTest]
        public IEnumerator AltPicksTheWholeBlockAndCtrlRemovesItFromEitherDeck()
        {
            using var isolation=new SceneInputProfile();
            var old=Keyboard.current;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                keyboard.MakeCurrent();
                View.UseTestSlot();
                Press("shipyard");
                yield return null;
                Press("fitSystems");
                Press("fitE");
                Press("size22");
                Click(13,0);
                var first=View.Drawing;
                Press("fitW");
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.LeftAlt));
                yield return null;
                Click(14,1);
                Assert.AreSame(first,View.Drawing);
                Assert.AreEqual(BastionTexts.Ui("yard.partSize",2,2,14000,-2,8),Line("partData"));
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
                Click(24,1);
                Assert.AreEqual((24,1,2,2),View.Drawing.Footprint(25,2));
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.LeftCtrl));
                yield return null;
                Click(25,2);
                Assert.IsTrue(OperationDrawing.Same(first,View.Drawing));
                Click(14,0);
                Assert.IsTrue(View.Drawing.Rows.Take(2).All(r=>r.Substring(13,2)=="XX"));
                Press("undo");
                Assert.IsTrue(OperationDrawing.Same(first,View.Drawing));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                old?.MakeCurrent();
            }
        }

        private IEnumerator Detail(string path,string name,float column,float y,float radius)
        {
            var c=View.ViewCamera;
            var body=View.GetComponentsInChildren<Transform>().Single(x=>x.name=="Operation hull");
            var panels=View.GetComponentsInChildren<Canvas>().Where(v=>v.enabled).ToArray();
            float speed=Time.timeScale,size=c.orthographicSize;
            var position=c.transform.position;
            try
            {
                Time.timeScale=0;
                foreach(var panel in panels) panel.enabled=false;
                var pivot=body.TransformPoint(3*(column-View.Hull.DesignLeft),y,0);
                c.transform.position=new Vector3(pivot.x,pivot.y,position.z);
                c.orthographicSize=radius;
                yield return ShowcaseRecording.Frame(c,path,name);
                Assert.That(c.orthographicSize,Is.EqualTo(radius).Within(.001f));
            }
            finally
            {
                Time.timeScale=speed;
                c.transform.position=position;
                c.orthographicSize=size;
                foreach(var panel in panels) if(panel) panel.enabled=true;
            }
        }
    }
}
#endif
