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
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ShipyardDeskTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name=>"BastionOperation";
        protected override bool Ready=>View.Ready;
        private ShipyardGrid Grid=>View.GetComponentInChildren<ShipyardGrid>();
        private string Line(string name)=>View.GetComponentsInChildren<Text>()
            .First(x=>x.name==name && x.transform.IsChildOf(Grid.transform.root) && x.canvas.name=="Shipyard").text;

        private IEnumerator Open()
        {
            View.UseTestSlot();
            Press("shipyard");
            // CanvasScaler publishes the world-camera viewport in its first update.
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.IsTrue(View.Drawing.Modern);
            Press("stock"); Press("stock");
            Assert.That(View.Designing && View.Drawing.TacticalReview().Valid,Is.True);
            Assert.That(Grid,Is.Not.Null);
        }

        private void SelectPart(char key)
        {
            if(key=='X') { Press("bench0"); Press("layFrame"); }
            else if(key=='J') { Press("bench3"); Press("emitter1"); }
            else
            {
                Press(OpWeapons.For(key)==null ? "bench1" : "bench2");
                Press("fit"+key);
            }
        }

        private void Drag(int x,int y,int x1=-1,int y1=-1)
        {
            var grid=Grid;
            Canvas.ForceUpdateCanvases();
            var data=new PointerEventData(EventSystem.current)
            { position=grid.CellPosition(x,y),button=PointerEventData.InputButton.Left };
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(data,hits);
            Assert.That(hits,Is.Not.Empty);
            Assert.That(hits[0].gameObject,Is.EqualTo(grid.gameObject));
            ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.pointerDownHandler);
            if(x1>=0)
            {
                data.position=grid.CellPosition(x1,y1);
                ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.dragHandler);
            }
            ExecuteEvents.Execute(grid.gameObject,data,ExecuteEvents.pointerUpHandler);
        }

        private void Readable()
        {
            Canvas.ForceUpdateCanvases();
            foreach(var text in View.GetComponentsInChildren<Text>().Where(x=>x.canvas.name=="Shipyard"))
                Assert.That(text.text,Is.Not.Empty.And.Not.Contains("No translation").And.Not.Contains("yard.")
                    .And.Not.Contains("op.").And.Not.Contains("{"),text.name);
        }

        [UnityTest]
        public IEnumerator MouseToolsBlockADisconnectedDeckAndRestoreItWithoutTouchingTheCampaign()
        {
            yield return Open();
            string path=Evidence("Shipyard");
            Assert.That(BastionTexts.TrySetLanguage("ru"),Is.True);
            yield return null;
            Readable();
            var sample=View.Drawing.Build();
            Assert.That(sample.FeedRoute(sample.Roof).Phases,Is.EqualTo(6));
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"01-yard",1600,900);
            yield return null;
            Press("bench1");
            Press("tool3");
            Drag(15,1);
            Assert.That(View.Drawing.Review().Valid,Is.False);
            Assert.That(Command("commission").interactable || Command("trial").interactable,Is.False);
            Assert.IsTrue(View.Drawing.Rows.Take(5).All(r=>r[15]=='X'));
            Assert.That(View.Drawing.Review().Issues.Any(i=>i.Code=="missing" && i.Key=='S'),Is.True);
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"02-break",1600,900);
            // Let the scaler observe the restored Game view before more
            // pointer events force a layout at its original resolution.
            yield return null;
            Press("undo");
            Assert.That(View.Drawing.Review().Valid,Is.True);
            Press("redo");
            Assert.That(View.Drawing.Review().Valid,Is.False);
            SelectPart('S');
            Drag(15,0,15,4);
            Assert.That(View.Drawing.Review().Valid,Is.True);
            SelectPart('L');
            Drag(14,1);
            Assert.That(View.Drawing.Rows[1][14],Is.EqualTo('L'));
            Press("sheet2");
            var model=View.Drawing.Build();
            Assert.That(model.FeedRoute(model.Roof).Automatic,Is.True);
            Assert.That(model.FeedRoute(model.Roof).Phases,Is.EqualTo(4));
            Readable();
            yield return null;
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"03-feed",1600,900);
            Press("sheet1");
            yield return null;
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"04-access",1600,900);
            Press("sheet3");
            yield return null;
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"05-living",1600,900);
            Press("sheet0");
            Press("inspectHull");
            Press("sample1");
            yield return null;
            yield return ShowcaseRecording.Frame(View.ViewCamera,path,"06-model",1600,900);
            Press("backToPlan");
            Assert.That(View.Run,Is.Null);
            Assert.That(View.Drawing.Rows[1][14],Is.EqualTo('L'));
        }

        [UnityTest]
        public IEnumerator DraftShelvesAndLanguageSwitchKeepCellsAndCampaignSeparate()
        {
            yield return Open();
            string first=OperationDrawing.Write(View.Drawing);
            Press("store");
            Press("shelf");
            Assert.That(Command("recall").interactable,Is.False);
            Press("blank"); Press("blank");
            SelectPart('X');
            Drag(5,0,23,2);
            Assert.That(View.Drawing.Rows.Sum(r=>r.Count(c=>c=='X')),Is.EqualTo(57));
            Assert.That(Command("commission").interactable,Is.False);
            Press("store");
            string second=OperationDrawing.Write(View.Drawing);
            Press("shelf"); Press("shelf"); Press("shelf"); Press("recall");
            Assert.That(OperationDrawing.Write(View.Drawing),Is.EqualTo(first));
            Press("locale");
            yield return null;
            Readable();
            Assert.That(OperationDrawing.Write(View.Drawing),Is.EqualTo(first));
            Press("shelf"); Press("recall");
            Assert.That(OperationDrawing.Write(View.Drawing),Is.EqualTo(second));
            Press("closeYard");
            Assert.That(View.Designing,Is.False);
            Assert.That(Command("load").interactable,Is.False);
        }

        [UnityTest]
        public IEnumerator TrialReturnsToTheDockWithoutReplacingTheRunOrItsSave()
        {
            View.UseTestSlot();
            Press("front");
            Press("save");
            var live=View.Run;
            string initial=live.Save();
            Press("refit");
            yield return null;
            SelectPart('M');
            Drag(14,1);
            var project=View.Drawing;
            Press("trial");
            Assert.That(View.Trial,Is.True);
            Assert.That(Command("save").interactable,Is.False);
            Assert.That(View.Run,Is.Not.SameAs(live));
            Press("depart");
            Press("arrive");
            Assert.That(View.Run.Ai,Is.False);
            Press("menu");
            Assert.That(View.Run,Is.SameAs(live));
            Assert.That(View.Run.Save(),Is.EqualTo(initial));
            Assert.That(View.Drawing,Is.SameAs(project));
            Press("commission"); Press("commission");
            Assert.That(View.Run,Is.SameAs(live));
            Assert.That(View.Hull.Design,Is.SameAs(project));
            Assert.That(View.Run.Save(),Does.StartWith("BM4,"));
            Assert.IsTrue(View.Hull.Tactical);
            Press("menu"); Press("menu"); Press("load");
            Assert.That(View.Run.Save(),Is.EqualTo(initial));
            yield return null;
        }

        [UnityTest]
        public IEnumerator CommissionedBatterySurvivesItsFirstOrderAndReload()
        {
            yield return Open();
            SelectPart('M');
            Drag(14,1);
            Press("bowType");
            Press("steelMinus");
            var blueprint=View.Drawing;
            Assert.That(blueprint.Review().Valid,Is.True);
            Press("commission");
            Assert.That(View.Run.Player.Design,Is.SameAs(blueprint));
            Assert.That(View.Hull.Posts[1].Weapon,Is.EqualTo(RangeWeapon.Plasma));
            Assert.That(View.Hull.Rooms.Count(x=>x.Role==OpRole.Magazine),Is.EqualTo(2));
            Press("ai"); Press("depart");
            Press("drive1");
            View.AdvancePlayback(1.3);
            Press("arrive");
            Assert.That(Command("refit").isActiveAndEnabled,Is.False);
            Press("station0");
            Press("execute");
            for(int i=0;i<32 && View.Playing;i++) View.AdvancePlayback(1);
            Assert.That(View.Planning,Is.True);
            string save=View.Run.Save();
            Press("save"); Press("menu"); Press("menu"); Press("load");
            Assert.That(View.Run.Save(),Is.EqualTo(save));
            Assert.That(OperationDrawing.Same(View.Hull.Design,blueprint),Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllPalettePartsHaveDescriptionsInBothLanguages()
        {
            yield return Open();
            foreach(string locale in new[]{"ru","en"})
            {
                BastionTexts.TrySetLanguage(locale);
                yield return null;
                foreach(char key in OpBlueprint.Keys)
                {
                    SelectPart(key);
                    if(key=='J')
                        Assert.That(Line("fieldTitle"),Is.EqualTo(BastionTexts.Ui("yard.fieldTitle")));
                    else
                    {
                        string info=key=='X' ? "framePaint" : "STYNUQA".Contains(key) ? "modernUse"+key : "use"+key;
                        Assert.That(Line("use"),Is.EqualTo(BastionTexts.Ui("yard."+info)));
                    }
                    Readable();
                }
            }
        }

        [UnityTest]
        public IEnumerator ZoomedMoveAndCopyUseTheSameGridCoordinates()
        {
            yield return Open();
            Press("larger");
            Press("tool2"); Drag(8,0,6,1);
            Assert.That(View.Drawing.Rows[1].Substring(6,2),Is.EqualTo("GG"));
            Press("tool1"); Drag(6,1,9,1);
            Assert.That(View.Drawing.Rows[1].Substring(9,2),Is.EqualTo("GG"));
            Assert.That(View.Drawing.Rows[1].Substring(6,2),Is.EqualTo("XX"));
            Press("undo");
            Assert.That(View.Drawing.Rows[1].Substring(6,2),Is.EqualTo("GG"));
            yield return null;
        }
        // Build a completely different three-deck vehicle by real pointer
        // events. The optional encoder sees exactly the same orders.
        [UnityTest]
        public IEnumerator BuildFromTheKeelAndFightInTheSameVehicle()
        {
            string path=Evidence("ShipyardTour");
            yield return Open();
            float speed=Time.timeScale;
            const int seconds=40;
            try
            {
                Time.timeScale=0;
                Assert.That(BastionTexts.TrySetLanguage("ru"),Is.True);
                yield return null;
                string[] bays={"KFFDXGGSXDMMXDXN",".BOOHRVSCWPPQXX.","....UAXSTTXU...."};
                var jobs=new List<(int x,int y,int end,char k)>();
                for(int y=0;y<3;y++)
                    for(int x=0;x<bays[y].Length;)
                    {
                        char k=bays[y][x];
                        int end=x;
                        while(end<15 && bays[y][end+1]==k) end++;
                        if(k!='.' && k!='S' && k!='X') jobs.Add((x+8,y,end+8,k));
                        x=end+1;
                    }
                OpBlueprint design=null;
                void Tick(int frame)
                {
                    int n=(frame-120)/12;
                    if(frame>=120 && n<jobs.Count && frame%12==0)
                    {
                        var job=jobs[n];
                        SelectPart(job.k);
                        Drag(job.x,job.y,job.end,job.y);
                    }
                    switch(frame)
                    {
                        case 33: Press("blank"); Press("blank"); break;
                        case 48: SelectPart('X'); Drag(8,0,23,0); break;
                        case 65: Drag(9,1,22,1); break;
                        case 82: Drag(12,2,19,2); Press("fitGrid"); break;
                        case 104: SelectPart('S'); Drag(15,0,15,2); break;
                        case 420:
                            Press("bowType"); Press("steelMinus"); Press("steelMinus"); Press("steelMinus");
                            design=View.Drawing;
                            Assert.That(design.Review().Valid,Is.True);
                            for(int i=0;i<3;i++) Assert.That(design.Rows[i].Substring(8,16),Is.EqualTo(bays[i]));
                            Assert.That(design.Review().Crew,Is.EqualTo(61));
                            break;
                        case 457: Press("sheet2"); break;
                        case 507: Press("sheet1"); break;
                        case 549: Press("inspectHull"); break;
                        case 604: Press("sample1"); break;
                        case 671: Press("commission"); Assert.That(View.Hull.Design,Is.SameAs(design)); break;
                        case 711: Press("ai"); Press("depart"); break;
                        case 779: Press("drive1"); break;
                        case 828:
                            Press("arrive"); Press("weapons"); Press("v1"); Press("station0");
                            Press("elevation"); Press("elevation");
                            Canvas.ForceUpdateCanvases();
                            var strip=View.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Fire line");
                            View.PointAt(RectTransformUtility.WorldToScreenPoint(View.ViewCamera,
                                strip.TransformPoint(Rect.NormalizedToPoint(strip.rect,new Vector2(.37f,.8f)))));
                            break;
                        case 849: Press("execute"); break;
                    }
                    View.AdvancePlayback(1d/30);
                }

                if(System.Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_YARD")=="1")
                    yield return ShowcaseRecording.Record(View.ViewCamera,System.IO.Path.Combine(path,"Shipyard.mp4"),
                        seconds,()=>{},Tick);
                else for(int f=0;f<seconds*30;f++)
                {
                    Tick(f);
                    if(f%75==0) yield return null;
                    if(f==449 || f==570 || f==755 || f==924)
                        yield return ShowcaseRecording.Frame(View.ViewCamera,path,"workshop-"+f,1600,900);
                }
                Assert.That(View.Run.Battle.Own,Is.SameAs(View.Hull));
                Assert.That(View.Hull.Design,Is.SameAs(design));
                Assert.That(View.Hull.Columns,Is.EqualTo(16));
                Assert.That(View.Hull.Decks,Is.EqualTo(3));
                Assert.That(View.Hull.Bow.Weapon,Is.EqualTo(RangeWeapon.Plasma));
                Assert.That(View.Hull.Roof.Fired,Is.Positive);
            }
            finally { Time.timeScale=speed; }
        }

    }
}
#endif
