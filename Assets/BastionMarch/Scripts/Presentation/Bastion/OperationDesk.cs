using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk : RangeInstruments
    {
        private const int Slate=0x203032,Deep=0x101c1d;
        private readonly BastionOperation _game;
        private OperationRun Run=>_game.Run;
        private readonly Dictionary<string,Text> _fields=new();
        private readonly RectTransform _front;
        private readonly RectTransform _base,_yard,_chart,_drive,_fight,_report,_files;
        private static string T(string key,params object[] args) =>
            BastionTexts.Ui(key.StartsWith("op.",StringComparison.Ordinal) ? key : "op."+key,args);
        private static string Room(OpRoom room)=>OpBlueprint.NewKeys.Contains(room.Key) ?
            BastionTexts.Ui("yard.arm"+room.Key) : T("room"+room.Role);
        private static string Weapon(RangeWeapon w)=>BastionTexts.Ui("arty."+w);
        private static string Event(OperationHull h,OpEvent e)
        {
            string location=e.PreviousRoom.HasValue ? T("room"+e.PreviousRoom.Value) :
                e.RoomId>=0 ? Room(h.Rooms[e.RoomId]) : "";
            object value=e.Value;
            if(e.Code is "crewLight" or "crewSevere" or "crewKilled" or "crewBled" or "crewAid" or "crewEvac" or "crewSaved")
                value=CrewName(h.Crew.Person(e.Value));
            if(e.Code is "hit" or "fired")
            {
                var weapon=(RangeWeapon)e.Value;
                value=!e.Archived && e.Team>0 && e.Team<=h.Posts.Count ?
                    Payload(h.Posts[e.Team-1],weapon) : Weapon(weapon);
            }
            return T(e.Code=="fired" ? "shot" : e.Code,location,value,e.Team);
        }

        private void Field(RectTransform root,string key,float x,float y,float w,float h,int size=20,
            int color=Letter,bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            _fields[key]=Label(root,key,x,y,w,h,size,color,bold,anchor);
        }

        private void Write(string key,string content,int color=-1)
        {
            var field=_fields[key];
            field.text=content;
            if(color>=0) field.color=ShowcaseBatch.Paint(color);
        }

        private static void Show(RectTransform panel,bool active)
        {
            if(panel.gameObject.activeSelf!=active) panel.gameObject.SetActive(active);
        }

        internal OperationDesk(BastionOperation game,Transform root,RenderTexture screen) : base(root,game.ViewCamera)
        {
            _game=game;
            _canvas.GetComponent<CanvasScaler>().screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            _base=Slot(_canvas.transform,"Command deck",0,0,1600,900);
            _base.anchorMin=_base.anchorMax=_base.pivot=new Vector2(.5f,.5f);
            RectTransform Page(string title)=>Slot(_base,title,0,92,1600,808);
            _yard=Page("Yard"); _chart=Page("Chart"); _drive=Page("Travel");
            _fight=Page("Fire control"); _report=Page("Report"); _files=Page("Personnel");
            BuildHangar();
            BuildMap();
            BuildMarch();
            BuildCombat(screen);
            BuildReport();
            BuildPersonnel(_files);
            _front=Page("Front");
            BuildFront(screen);
            var head=Block(_base,"Head",0,0,1600,92,Ink).rectTransform;
            Block(head,"Rule",0,90,1600,2,0x906f44);
            for(int i=0;i<3;i++) Block(head,"Bars",22+i*12,22-i*4,8,46+i*4,Brass);
            Field(head,"section",76,6,323,34,17,Brass,true);
            Add(head,"liftView",404,5,148,34,game.ToggleLiftView);
            Field(head,"title",76,34,488,46,29,Letter,true);
            Field(head,"brief",566,7,490,40,19,Letter,true);
            Field(head,"supply",566,44,490,36,18,Muted);
            Add(head,"files",1062,23,111,45,game.Files);
            Add(head,"save",1180,23,115,45,game.SaveGame);
            Add(head,"settings",1302,23,114,45,game.Settings.Show);
            Add(head,"language",1423,23,57,45,()=>
            {
                if(BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode=="ru" ? "en" : "ru")) game.Refresh();
            });
            Add(head,"menu",1489,23,91,45,Menu);
            Show(_files,false);
            // Do not expose overlapping pages or their buttons while
            // Addressables is still loading the first locale in a player.
            Show(_base,false);
        }

        private bool _menuPending;
        private void Menu()
        {
            if(_game.Trial) { _game.ReturnFromTrial(); return; }
            if(Run==null)
            {
                #if !UNITY_EDITOR
                Application.Quit();
                #endif
                return;
            }
            if(_menuPending) { _menuPending=false; _game.Hangar(_game.Hull.Frame); }
            else { _menuPending=true; _game.Refresh(); }
        }

        internal void Refresh(bool reset,bool pending)
        {
            var h=_game.Hull;
            var stage=Run?.Stage;
            bool files=_game.Personnel;
            bool combat=_game.Combat;
            bool trip=stage==OpStage.March;
            if(_game.Playing || trip || files || stage==null) _menuPending=false;
            if(!combat) { _enlarge=false; _lastContact=null; _lastImpact=null; }
            if(!_game.Inspecting) Show(_outline,false);
            Show(_files,files);
            Show(_yard,stage==null);
            Show(_chart,!files && stage==OpStage.Map);
            Show(_drive,trip);
            Show(_fight,!files && combat && !_game.Front);
            Show(_front,!files && combat && _game.Front);
            Show(_report,!files && !combat && stage is OpStage.Report or OpStage.Victory or OpStage.Defeat);
            Write("section",T("operation")+"    /    "+T(files ? "peopleFile" : combat ? "Battle" : stage?.ToString() ?? "Yard"));
            string name=stage==null || string.IsNullOrEmpty(h.Design?.Marking) ? T("id"+h.Frame) : h.Design.Marking;
            Write("title",h.Design==null || stage==null ? name : T(_game.Trial ? "yardTrialTitle" : "yardModel",name));
            Write("brief",_menuPending ? T("lose") : _game.Notice!=null ? T(_game.Notice) :
                combat ? T("phase",Run.Battle.Turn,Run.Battle.Phase,Run.Battle.Tick)+
                    (h.ShieldCapacity>0 ? "   "+T("fieldPower",h.ShieldCharge,h.ShieldCapacity) : "") :
                T("condition",h.Integrity,h.Protection,h.Openings),_menuPending || _game.Notice!=null ? Brass : Letter);
            if(!pending || stage==null || string.IsNullOrEmpty(_fields["supply"].text))
                Write("supply",T("supply",h.Fuel,h.Shells+h.Posts.Where(p=>p.UsesShells).Sum(p=>p.Loaded),h.Crew.Alive,h.Crew.Wounded));
            bool idle=stage!=null && !_game.Playing && !trip && !files;
            _buttons["files"].button.gameObject.SetActive(!trip && stage!=null);
            _buttons["save"].button.gameObject.SetActive(!trip && stage!=null);
            _buttons["menu"].button.gameObject.SetActive(!trip);
            Key("settings",BastionTexts.Ui("settings.title"));
            _buttons["liftView"].button.gameObject.SetActive(_game.CanInspectLift);
            Key("liftView",T(_game.ShaftCutaway ? "liftDoors" : "liftShaft"),_game.ShaftCutaway ? Mint : Face);
            Key("files",T("staff"),Face,idle);
            Key("save",T("save"),Face,idle && !_game.Trial && Run.ReadyToSave);
            Key("language",BastionTexts.CurrentLanguageCode=="ru" ? "EN" : "RU");
            Key("menu",T(_game.Trial ? "yardBack" : stage==null ? "quit" : _menuPending ? "yes" : "menu"),_menuPending ? Fault : Face,
                idle || stage==null && !Application.isEditor);
            if(files) UpdatePersonnel(reset);
            else if(stage==null) UpdateHangar(h);
            else if(combat && _game.Front) UpdateFront(pending);
            else if(combat) UpdateCombat(pending);
            else if(trip) UpdateMarch();
            else if(stage==OpStage.Map) UpdateMap();
            else UpdateReport(h);
            Show(_base,!_game.Hidden || !_game.Inspecting);
        }

        private void BuildHangar()
        {
            var p=_yard;
            var side=Block(p,"Specification",1084,32,492,557,Ink).rectTransform;
            Block(side,"Accent",0,0,492,5,Brass);
            Field(side,"number",24,20,440,45,27,Brass,true);
            Field(side,"purpose",24,70,440,77,21);
            for(int i=0;i<6;i++)
            {
                int y=154+51*i;
                Block(side,"Rule",24,y,442,1,Face);
                Field(side,"prop"+i,24,y+1,196,48,18,Muted);
                Field(side,"value"+i,215,y+1,251,48,17,Letter,true,TextAnchor.MiddleRight);
            }
            Add(side,"cut",24,482,123,50,_game.Section);
            Add(side,"living",154,482,107,50,()=>_game.SelectLayer(2));
            Field(_yard,"battery",25,492,1030,48,18,Brass,true,TextAnchor.MiddleCenter);
            Field(_yard,"inspect",25,541,1030,58,16,Letter,true,TextAnchor.MiddleCenter);
            Add(side,"zoom",268,482,196,50,_game.Magnify);
            var bar=Block(p,"Hangar",0,620,1600,188,Ink).rectTransform;
            Field(bar,"select",25,9,703,43,20,Muted,true);
            Add(bar,"shipyard",742,8,308,46,_game.OpenWorkshop);
            for(int i=0;i<4;i++)
            {
                int id=i;
                Add(bar,"frame"+i,25+259*i,62,248,81,()=>_game.Hangar((OpFrame)id));
            }
            Add(bar,"commissionStock",1084,22,492,74,()=>_game.Launch(_game.Hull.Design));
            Add(bar,"start",26,151,275,32,_game.StartRun);
            Add(bar,"front",313,151,296,32,_game.StartFront);
            Field(bar,"legacyHint",621,149,430,36,16,Muted);
            Add(bar,"load",1084,107,492,52,_game.LoadGame);
        }

        private void UpdateHangar(OperationHull h)
        {
            Write("select",T("select"));
            Key("shipyard",T("yardTitle"),Mint);
            Write("number",T("frame"+h.Frame));
            Write("purpose",T("about"+h.Frame));
            string[] values={T("size",h.Columns,h.Decks,h.Rooms.Count),T("tonnes",h.MassKg/1000,h.CapacityKg/1000),
                T("steel",h.Panels.Count,h.ArmorKg/1000),T("occupancy",h.Crew.Teams.Count,h.Crew.Alive,h.Beds),
                T("marchRange",h.Cruise,(int)(h.Cruise*h.Fuel/h.FuelRate)),T("route"+ConvoyMobility.Limit(h.Chassis))};
            for(int i=0;i<values.Length;i++)
            {
                Write("prop"+i,T("prop"+i));
                Write("value"+i,values[i]);
            }
            for(int i=0;i<4;i++)
                Key("frame"+i,T("id"+(OpFrame)i),i==(int)h.Frame ? Mint : Face);
            Key("cut",T(_game.Cutaway ? "outside" : "inside"));
            Key("zoom",T(_game.Zoom>1 ? "wide" : "close"));
            Key("front",T("yardClassic"));
            Key("commissionStock",T("frontStart"),Brass);
            Key("start",T("training"));
            Key("living",T("quarters"),_game.Domestic ? Mint : Face);
            Write("legacyHint",T("yardLegacy"));
            var weapons=h.Posts.GroupBy(g=>g.Spec?.Key).Select(group=>
            {
                var post=group.First();
                string title=post.Spec?.Key=='N' ? Weapon(post.Weapon) : PostName(post);
                return group.Count()==1 ? title : group.Count()+" × "+title;
            });
            Write("battery",h.Design?.Modern==true ? string.Join("  •  ",weapons) : T("battery"+h.Frame));
            _fields["inspect"].enabled=GamePreferences.Hints || _game.Inspected>=0;
            Write("inspect",Inspection(h));
            Key("load",T("load"),Face,_game.Saved);
        }

        private void BuildMarch()
        {
            var bar=Block(_drive,"Transit",0,667,1600,141,Ink).rectTransform;
            Field(bar,"route",28,16,685,51,25,Brass,true);
            Field(bar,"moving",28,71,715,51,19);
            BuildViews(_drive,"drive");
            Add(_drive,"hatch",845,13,205,44,()=>_game.ToggleHatch());
            Add(_drive,"watch",1060,13,258,44,_game.Shift);
            Add(_drive,"park",1325,13,251,44,_game.Park);
            Field(_drive,"watchNote",23,601,1547,58,20,Letter,true,TextAnchor.MiddleCenter);
            Add(bar,"travelPause",732,34,230,72,_game.Pause);
            Add(bar,"travelSpeed",972,34,166,72,_game.Faster);
            Add(bar,"arrive",1161,34,417,72,_game.Arrive);
        }

        private void UpdateMarch()
        {
            var r=Run.Route;
            Write("route",T(r.From.ToString())+"    /    "+T(r.To.ToString()));
            Write("moving",T("marchCost",T("route"+r.Terrain),r.Distance,r.Time,r.Cost));
            ViewKeys("drive");
            var view=_game.View;
            _buttons["hatch"].button.gameObject.SetActive(_game.Hull.Lifts.Count>0);
            Key("hatch",T(view.HatchRequested ? "stowRamp" : "extendRamp"),view.HatchRequested ? Mint : Face,
                view.HatchRequested || _game.CanDeploy);
            Key("park",T(view.Parking ? "travel" : "park"),view.Parking ? Brass : Face,!view.HatchLocked);
            Key("watch",view.Watch==0 ? T("boost") : T("shift",view.Watch),Face,view.Watch!=0);
            Write("watchNote",view.HatchLocked ? T(view.HatchRequested ? "rampOut" : "rampReturning") :
                _game.Inspected>=0 ? Inspection(_game.Hull) :
                T(view.Parked ? "parked" : view.Parking ? "parking" : "watching",view.Resting)+(GamePreferences.Hints ? "     /     "+T("mouse") : ""));
            Key("travelPause",T(_game.Paused ? "resume" : "pause"),_game.Paused ? Brass : Face);
            Key("travelSpeed","× "+_game.Speed);
            Key("arrive",T(r.To==OpPlace.Home ? "return" : "enter"),Brass,!view.HatchLocked);
        }

        private void BuildReport()
        {
            var p=Block(_report,"Dispatch",1064,29,512,576,Ink).rectTransform;
            Block(p,"Accent",0,0,512,5,Brass);
            Field(p,"outcome",28,24,459,54,30,Brass,true);
            Field(p,"dispatch",28,90,459,100,21);
            for(int i=0;i<5;i++)
            {
                Block(p,"Line",26,210+54*i,460,1,Face);
                Field(p,"summary"+i,28,210+54*i,459,54,19);
            }
            Add(p,"reportCut",28,498,456,54,_game.Section);
            var bar=Block(_report,"Continue",0,654,1600,154,Ink).rectTransform;
            Field(bar,"result",30,10,960,126,22,Letter,true);
            Add(bar,"continue",1058,30,516,86,()=>
            {
                if(Run.Stage==OpStage.Report) _game.Debrief();
                else _game.Hangar(_game.Hull.Frame);
            });
        }

        private void UpdateReport(OperationHull h)
        {
            bool report=Run.Stage==OpStage.Report;
            string result=report ? Run.Result.ToString() : Run.Stage.ToString();
            Write("outcome",T("end"+result));
            Write("dispatch",T(report && h.Tactical && Run.Battle.Decision!=OpDecision.Fighting ?
                "decision"+Run.Battle.Decision : "info"+result));
            Write("summary0",T("stat",Run.Encounters,h.Tick,Run.Elapsed,Run.ServiceDays));
            Write("summary1",Run.IsFront ? T("allSpent",h.Posts.Sum(p=>p.Fired),h.Scars.Count) : T("spent",h.Roof.Fired,h.Bow.Fired,h.Scars.Count));
            Write("summary2",T("condition",h.Integrity,h.Protection,h.Openings));
            Write("summary3",T("peopleSummary",h.Crew.Alive-h.Crew.Wounded,h.Crew.Wounded,h.Crew.Dead,h.Crew.Sorties));
            Write("summary4",T("afterCosts",h.Kits,h.Seals,h.Rooms.Count(r=>r.Hp<r.MaxHp)));
            Write("result",T(report ? "after" : "review"));
            Key("reportCut",T(_game.Cutaway ? "outside" : "inside"));
            Key("continue",T(report ? "continue" : "menu"),Brass);
        }

        internal void Dispose()
        {
            if(_terrain) UnityEngine.Object.Destroy(_terrain);
        }
    }
}
