using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class OperationDesk
    {
        private RectTransform _helm, _post, _recce, _service, _clockPanel, _frontViews;
        private Image _warning;
        private readonly Text[] _readouts=new Text[OpCommand.MaxPosts];

        private void BuildFront(RenderTexture screen)
        {
            _frontViews=Slot(_front,"Local controls",0,0,840,58);
            BuildViews(_frontViews,"frontView");
            BuildMonitor(screen);
            BuildStrip();
            BuildRadio();
            var deck=Block(_front,"Orders",0,540,1600,268,Ink).rectTransform;
            Block(deck,"Rail",0,0,1600,2,Face);
            Add(deck,"vehicle",22,13,157,62,()=>Choose(Pilot));
            for(int j=0;j<_readouts.Length;j++)
            {
                int id=j;
                string key="station"+j;
                Add(deck,key,186+j*175,13,169,62,()=>Choose(id));
                var item=_buttons[key];
                item.label.rectTransform.sizeDelta=new Vector2(161,28);
                _readouts[j]=Label(item.button.transform,"Readiness",4,30,161,29,15,Mint,false,TextAnchor.MiddleCenter);
            }
            Add(deck,"recce",1062,13,165,62,()=>Choose(Scout));
            Add(deck,"safety",1234,13,173,62,()=>Choose(Safety));
            Add(deck,"clock",1414,13,163,62,()=>Choose(TimePanel));
            RectTransform Group(string name)=>Slot(deck,name,22,88,1073,166);
            _helm=Group("Helm");
            _post=Group("Gunnery");
            _recce=Group("Reconnaissance");
            _service=Group("Service");
            _clockPanel=Group("Execution");
            foreach(var r in new[]{_helm,_post,_recce,_service,_clockPanel})
            {
                Block(r,"Backing",0,0,1073,164,Slate).transform.SetAsFirstSibling();
                Block(r,"Detail",0,0,3,164,Brass);
            }
            void Command(RectTransform root,string key,int x,int y,int width,Action run)=>
                Add(root,key,x,y,width,45,()=>Edit(run));

            Field(_helm,"action",18,5,1036,40,20,Brass,true);
            for(int j=0;j<4;j++)
            {
                int n=j;
                Command(_helm,"v"+n,18+200*j,55,192,()=>_game.Plan.Course=n-1);
            }
            Command(_helm,"deploy",818,55,235,()=>_game.Plan.Smoke=!_game.Plan.Smoke);
            Field(_helm,"intel",18,108,1035,46,18,Letter);

            Field(_post,"gunDetail",18,4,1035,42,18,Letter,true);
            Add(_post,"control",18,52,203,44,SetMode);
            Add(_post,"payload",228,52,222,44,NextRound);
            Add(_post,"elevation",457,52,168,44,()=>
                Assign(q=>{q.Angle=Angles[(Array.IndexOf(Angles,q.Angle)+1)%Angles.Length];return q;}));
            Add(_post,"ahead",632,52,176,44,()=>Assign(q=>{q.Lead=!q.Lead;return q;}));
            Add(_post,"down",815,52,47,44,()=>Assign(q=>{q.Height=Math.Max(0,q.Height-1);return q;}));
            Field(_post,"aimY",866,52,131,44,17,Mint,true,TextAnchor.MiddleCenter);
            Add(_post,"up",1005,52,48,44,()=>Assign(q=>{q.Height=Math.Min(22,q.Height+1);return q;}));
            Field(_post,"correction",18,99,1039,31,16,Brass,true);
            Field(_post,"observation",18,128,1039,32,17,Mint);

            Field(_recce,"scoutLine",18,6,1038,38,19,Letter,true);
            Command(_recce,"unit",18,54,232,()=>_game.Plan.Kit=(EngineerMission)(((int)_game.Plan.Kit+1)%4));
            Command(_recce,"searchArea",258,54,227,()=>{ _game.Plan.Scout=ScoutOrder.Send;_game.Plan.ScoutX=0; });
            Command(_recce,"bringBack",492,54,168,()=>_game.Plan.Scout=ScoutOrder.Recall);
            Command(_recce,"noTask",667,54,163,()=>_game.Plan.Scout=ScoutOrder.Keep);
            Command(_recce,"intercept",837,54,216,()=>SetGuard());
            Field(_recce,"scoutTask",18,102,1037,55,17,Brass);
            Field(_service,"focusRoom",18,4,1037,42,18,Letter,true);
            Command(_service,"defaultTeam",18,53,336,()=>_game.Plan.Emergency=(OpOrder)(((int)_game.Plan.Emergency+1)%5));
            Command(_service,"assignRoom",361,53,224,()=>_game.Plan.Priority=_game.Inspected);
            Command(_service,"clearRoom",592,53,223,()=>_game.Plan.Priority=-1);
            Add(_service,"crew",822,53,231,45,_game.Files);
            Field(_service,"repairs",18,103,811,52,17,Mint);
            BuildLiftControls(deck);

            Field(_clockPanel,"tempo",18,5,1000,40,18,Brass,true);
            Command(_clockPanel,"shorter",18,53,65,()=>_game.Plan.Phases=Math.Max(1,_game.Plan.Phases-1));
            Field(_clockPanel,"lengthOrder",85,53,184,45,18,Letter,true,TextAnchor.MiddleCenter);
            Command(_clockPanel,"longer",273,53,65,()=>_game.Plan.Phases=Math.Min(12,_game.Plan.Phases+1));
            Add(_clockPanel,"automaticPause",347,53,243,45,()=>{ _game.AutoPause=!_game.AutoPause; _game.Refresh(); });
            Add(_clockPanel,"withdraw",598,53,218,45,()=>_game.Execute(true));
            Add(_clockPanel,"surrender",824,53,229,45,_game.Abandon);
            Field(_clockPanel,"tempoHint",18,105,1037,50,17,Muted);

            Command(deck,"weapons",1110,88,297,()=>_game.Plan.Fire=(OpFire)(((int)_game.Plan.Fire+1)%4));
            Command(deck,"cease",1414,88,163,()=>_game.Plan.Fire=_game.Plan.Fire==OpFire.Stop ? OpFire.Hold : OpFire.Stop);
            Add(deck,"repeatFront",1110,140,159,44,_game.Repeat);
            Add(deck,"pace",1276,140,90,44,_game.Faster);
            Add(deck,"break",1373,140,204,44,_game.Interrupt);
            Add(deck,"execute",1110,191,467,63,()=>{ if(_game.Playing) _game.Pause(); else _game.Execute(); });
            _warning=Block(_front,"Alarm",20,399,1000,50,Ink);
            Field(_warning.rectTransform,"alarm",12,0,974,50,18,Fault,true);
            BuildOutline();
        }

        private void SetGuard()
        {
            foreach(var gun in Run.Player.Posts.Where(p=>p.Light))
            {
                var q=_game.Plan.GetPost(gun.Id);
                q.Mode=OpMode.Patrol;
                _game.Plan.SetPost(gun.Id,q);
            }
        }

        private static string Identify(OpMount gun) =>
            T("postNo",gun.Id+1)+"  "+T(gun.Id==0 ? "roof" : gun.Id==1 ? "bow" : gun.Light ? "mg" : "aux");

        private void UpdateFront(bool pending)
        {
            var h=Run.Player;
            var b=Run.Battle;
            var cmd=_game.Plan;
            var i=_game.Bulletin;
            bool plan=_game.Planning;
            Show(_helm,_station==Pilot);
            Show(_post,Gun);
            Show(_recce,_station==Scout);
            if(_station!=Safety || h.Lifts.Count==0) _liftPanel=false;
            Show(_service,_station==Safety && !_liftPanel);
            Show(_freight,_station==Safety && _liftPanel);
            Show(_clockPanel,_station==TimePanel);
            ViewKeys("frontView");
            UpdateScope(pending);
            UpdateStrip();
            if(pending)
            {
                _buttons["channel"].button.interactable=false;
                _buttons["older"].button.interactable=false;
                _buttons["newer"].button.interactable=false;
            }
            else UpdateRadio();
            Key("vehicle",T("vehicle"),_station==Pilot ? Brass : Face);
            for(int j=0;j<_readouts.Length;j++)
            {
                string key="station"+j;
                _buttons[key].button.gameObject.SetActive(j<h.Posts.Count);
                if(j>=h.Posts.Count) continue;
                var gun=h.Posts[j];
                var status=plan ? b.Readiness(cmd,j) : gun.Status;
                bool selected=_station==j;
                Key(key,Identify(gun),selected ? Brass : Face);
                _readouts[j].text=T(status);
                _readouts[j].color=ShowcaseBatch.Paint(selected ? Ink :
                    status is "ready" or "fired" or "cover" or "patrolFire" ? Mint :
                    status is "empty" or "power" or "op.mount" or "unmanned" ? Fault : Letter);
            }
            Key("recce",T("scouts"),_station==Scout ? Brass : Face);
            Key("clock",T("turn",cmd.Phases),_station==TimePanel ? Brass : Face);
            Key("safety",T("damageControl"),_station==Safety ? Brass : h.Fuse>0 || h.Crew.Severe>0 ? Fault : Face);
            if(!pending)
            {
                int fires=h.Rooms.Count(r=>r.Fire>0);
                Show(_warning.rectTransform,h.Fuse>0 || h.Crew.Severe>0 || fires>0 || !_expanded && !_game.OnPatrol && (_game.Domestic || _game.Inspected>=0));
                Write("alarm",h.Fuse>0 ? T("imminent",h.Fuse) : h.Crew.Severe>0 || fires>0 ?
                    T("distress",fires,h.Crew.Severe,h.Openings) : _game.Domestic ? T("alarmStations") :
                    _game.Inspected>=0 ? Inspection(h) : "—",h.Fuse>0 || fires+h.Crew.Severe>0 ? Fault : Letter);
            }
            if(Gun) UpdatePost(pending);
            if(_station==Pilot)
            {
                string overrides=string.Join(", ",h.Posts.Where(p=>cmd.GetPost(p.Id).Mode==OpMode.Player).Select(p=>p.Id+1));
                Write("action",b.Stopped ? T("secure") : cmd.Fire==OpFire.Stop ? T("silence") :
                    cmd.Fire==OpFire.Hold ? overrides.Length>0 ? T("holdOverride",overrides) : T("holdHint") :
                    cmd.Fire==OpFire.Ready ? T("readyHint") : cmd.Fire==OpFire.Area ? T("areaHint") : T("commanding",T("fire"+cmd.Fire)));
                for(int j=0;j<4;j++) Key("v"+j,T("course"+j),cmd.Course==j-1 ? Mint : Face,plan);
                Key("deploy",i.SmokeLeft>0 ? T("curtain",i.SmokeLeft) : T("smokes",h.SmokeCharges),
                    cmd.Smoke ? Brass : Face,plan && h.SmokeCharges>0 && i.SmokeLeft==0);
                Write("intel",T("scoutSummary",h.Find(OpRole.Hangar)==null ? T("noGarageShort") : T("patrol"+i.Patrol),
                    cmd.Scout==ScoutOrder.Send ? T("kit"+cmd.Kit) : i.PatrolX is decimal x ? T("height",x) : "—",
                    T("course"+(cmd.Course+1)),b.X));
            }
            if(_station==Scout) UpdatePatrol();
            if(_station==Safety)
            {
                UpdateLifts(plan && !b.Stopped);
                Write("focusRoom",_game.Inspected<0 ? T("chooseRoom") : Condition(h.Rooms[_game.Inspected]));
                Key("defaultTeam",T("emergency",T(cmd.Emergency==OpOrder.Auto ? "peopleAutomatic" : "people"+cmd.Emergency))+"  ›",Face,plan);
                Key("assignRoom",T("assign"),cmd.Priority>=0 && cmd.Priority==_game.Inspected ? Mint : Face,plan && _game.Inspected>=0);
                Key("clearRoom",T("unpin"),Face,plan && cmd.Priority>=0);
                Key("crew",T("staff"),Face,plan);
                Write("repairs",T("damage",h.Openings,h.Rooms.Count(r=>r.Fire>0),h.Walls.Count(w=>w.MaxHp>0 && w.Hp==0),h.Kits,h.Seals)+
                    (cmd.Priority>=0 ? "   /   "+Room(h.Rooms[cmd.Priority])+" #"+cmd.Priority : ""));
            }
            if(_station==TimePanel)
            {
                Write("tempo",T("tempo"));
                Key("shorter","−",Face,plan && cmd.Phases>1);
                Key("longer","+",Face,plan && cmd.Phases<12);
                Write("lengthOrder",T("phases",cmd.Phases));
                Key("automaticPause",T("autoPause"),_game.AutoPause ? Mint : Face);
                Key("withdraw",T("withdraw"),Face,plan && h.CanLeave);
                Key("surrender",T(_game.Confirm ? "yes" : "surrender"),_game.Confirm ? Fault : Face,plan);
                Write("tempoHint",T("pauseHint"));
            }
            Key("weapons",T("fire"+cmd.Fire)+"   ›",cmd.Fire is OpFire.Hold or OpFire.Stop ? Face : Mint,plan && cmd.Fire!=OpFire.Stop);
            Key("cease",T(cmd.Fire==OpFire.Stop ? "release" : "allStop"),cmd.Fire==OpFire.Stop ? Fault : Face,plan);
            Key("pace","× "+_game.Speed);
            Key("repeatFront",T("repeat"),_game.Loop ? Mint : Face,!b.Stopped);
            Key("break",T("interrupt"),Face,!plan && !b.Stopped && (b.CanInterrupt || _game.Loop));
            Key("execute",T(plan ? "go" : _game.Paused ? "resume" : "pause"),Brass);
        }

        private void UpdatePatrol()
        {
            var cmd=_game.Plan;
            var i=_game.Bulletin;
            bool plan=_game.Planning, can=plan && Run.Player.RadioOnline && Run.Player.Working(OpRole.Hangar) && i.CanSend;
            bool garage=Run.Player.Find(OpRole.Hangar)!=null;
            Key("unit",garage ? T("kit"+(i.Patrol==ScoutStatus.Ready ? cmd.Kit : i.Mission))+"  ›" : T("noGarageShort"),
                Face,plan && garage && i.Patrol==ScoutStatus.Ready);
            Key("searchArea",T("sweep"),cmd.Scout==ScoutOrder.Send ? Mint : Face,can);
            Key("bringBack",T("recall"),cmd.Scout==ScoutOrder.Recall ? Brass : Face,plan && (i.CanRecall && Run.Player.RadioOnline || Run.Battle.Searching));
            Key("noTask",T("keep"),cmd.Scout==ScoutOrder.Keep ? Mint : Face,plan && garage);
            Key("intercept",T("protect"),Run.Player.Posts.Where(p=>p.Light).All(p=>cmd.GetPost(p.Id).Mode==OpMode.Patrol) ? Mint : Face,plan);
            if(!garage)
            {
                Write("scoutLine",T("noGarage"));
                Write("scoutTask",i.EnemyPatrolX is decimal spotted ? T("enemyScout",spotted) : T("noScoutHint"));
                return;
            }
            string place=i.PatrolX is decimal x ? T("height",x) : "—";
            string crossing=i.BridgeKnown ? T("crossed") : i.WaitingAtGap && i.Engineers ?
                T("work",i.BuildWork,i.BuildPhases) : T("gap");
            Write("scoutLine",!i.PatrolLinked ? T("noLink") : i.Patrol==ScoutStatus.Lost ?
                BastionTexts.Ui("arty.Lost",i.ReserveIn) :
                T("scoutCondition",T("patrol"+i.Patrol),place,i.PatrolDamage,crossing));
            Write("scoutTask",(cmd.Scout==ScoutOrder.Send && cmd.ScoutX>0 ?
                T("waypoint",cmd.ScoutX) : Run.Battle.Searching && cmd.Scout==ScoutOrder.Keep ? T("autoSearch") : T("scout"+cmd.Scout))+"    /    "+
                (i.EnemyPatrolX is decimal enemy ? T("enemyScout",enemy) : T("mapHint")));
        }

        private void UpdatePost(bool pending)
        {
            var b=Run.Battle;
            var h=Run.Player;
            var gun=h.Posts[_station];
            var q=_game.Plan.GetPost(_station);
            bool plan=_game.Planning;
            var path=plan ? b.Preview(_game.Plan,_station) : default;
            string supply=gun.Artillery || gun.Light ? T("supplyGun",gun.Loaded,gun.Artillery ? h.Shells : h.Belts) : T("cell",h.Charge);
            if(h.Design!=null && (gun.Artillery || gun.Light))
            {
                var route=h.FeedRoute(gun);
                supply+="   /   "+(route.Available ? T(route.Automatic ? "yardAuto" : "yardManual",
                    route.Depot,route.Progress,route.Phases) : T("yardCut"));
            }
            Write("gunDetail",T("weaponInfo",Identify(gun),gun.Hp,RangeArmament.Reach(q.Weapon),gun.Heat,supply));
            Key("control",T("mode"+q.Mode)+"  ›",q.Mode==OpMode.Player ? Brass : Face,plan);
            Key("payload",Weapon(q.Weapon)+(gun.Options.Count>1 ? "   ›" : ""),Face,plan && gun.Options.Count>1);
            Key("elevation",!gun.Artillery ? T("direct") : q.Angle==0 ? T("angle") : q.Angle+"°",Face,plan && gun.Artillery);
            Key("ahead",T("leadFull"),q.Lead ? Mint : Face,plan);
            Key("down","−",Face,plan && q.Height>0);
            Key("up","+",Face,plan && q.Height<22);
            Write("aimY",T("altitude",q.Height));
            string point=q.Mode==OpMode.Player && !q.Track ? T("position",q.X) : q.Mode==OpMode.Player ? T("follow") : T("targetHint");
            Write("correction",point+"    /    "+(path.Valid ? T("solution",path.Elevation,path.AimTime) :
                T(plan ? b.Readiness(_game.Plan,_station) : gun.Status)));
            Write("observation",pending ? T("running") : gun.Report==null ? T("personalHint") :
                T("observed",gun.ReportTick,T(gun.Report,"",Weapon(gun.ReportWeapon))));
        }
    }
}
