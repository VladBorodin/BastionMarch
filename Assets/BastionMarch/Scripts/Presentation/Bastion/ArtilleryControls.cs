using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ArtilleryControls : RangeInstruments
    {
        internal const int Header=78, Bottom=340;
        internal static int Height(bool mobile) => mobile ? 376 : Bottom;
        private const TextAnchor Center=TextAnchor.MiddleCenter;
        private readonly RectTransform _top, _low, _receiver, _cursor;
        private readonly RawImage _optic;
        private readonly ArtilleryPlot _plot;
        private readonly Text _name, _gun, _clock, _ammo, _reticle, _intel, _detail, _status, _crew;
        private readonly Text _post, _team, _mechanics, _assignment, _solution, _log, _patrol, _help, _drive;
        private readonly GameObject _blind;
        private static string T(string key,params object[] args) => BastionTexts.Ui("arty."+key,args);
        private static string D(string key,params object[] args) => BastionTexts.Ui("duel."+key,args);
        private static string Name(ModuleInstance module) => BastionTexts.ModuleName(module.Definition.NameLocalizationKey);

        internal ArtilleryControls(BastionArtillery v, Transform root) : base(root,v.ViewCamera)
        {
            _top=Band(true,Header);
            _low=Band(false,Height(v.Mobile));
            Block(_top,"Unit",0,0,9,Header,Mint);
            _name=Label(_top,"Exercise",25,7,490,30,22,Brass,true);
            _gun=Label(_top,"Roof battery",25,39,475,29,18,Letter);
            _clock=Label(_top,"Orders",510,5,440,34,23,Mint,true,Center);
            _ammo=Label(_top,"Bay",500,39,460,29,18,Letter,false,Center);
            Add(_top,"aMode",981,16,182,45,()=>v.Restart(!v.Battle.Practice,null,v.Battle.ShortStart));
            Add(_top,"aDefense",1170,16,170,45,()=>v.Defense());
            Add(_top,"aNew",1347,16,147,45,()=>v.Restart(v.Battle.Practice,null,v.Battle.ShortStart));
            Add(_top,"aLang",1501,16,75,45,()=>
                BastionTexts.TrySetLanguage(BastionTexts.CurrentLanguageCode=="ru" ? "en" : "ru"));

            _receiver=Block(_canvas.transform,"Field receiver",1076,88,504,458,Ink).rectTransform;
            _status=Label(_receiver,"Observation",10,0,484,35,18,Mint,true,Center);
            _optic=Slot(_receiver,"Optical picture",10,35,484,222).gameObject.AddComponent<RawImage>();
            _optic.raycastTarget=false;
            _blind=Block(_receiver,"Receiver idle",10,35,484,222,0x0d1b1b).gameObject;
            for (int i=1;i<12;i++)
                Block(_blind.transform,"Column",i*40,0,1,222,0x203332);
            for (int i=1;i<6;i++)
                Block(_blind.transform,"Row",0,i*37,484,1,0x203332);
            for (int i=0;i<30;i++)
                Block(_blind.transform,"Scale",9+i*16,9,2,i%5==0 ? 13 : 5,0x526962);
            _intel=Label(_blind.transform,"Signal",6,65,472,45,26,Brass,true,Center);
            _detail=Label(_blind.transform,"Last sighting",7,114,470,52,18,Letter,false,Center);
            _reticle=Label(_blind.transform,"Patrol report",7,177,470,31,17,Mint,false,Center);
            _cursor=Slot(_receiver,"Crosshair",0,35,40,222);
            Block(_cursor,"Line",19,12,2,198,Brass);
            Block(_cursor,"Left",0,119,15,2,Brass);
            Block(_cursor,"Right",25,119,15,2,Brass);
            _crew=Label(_receiver,"Control",13,262,476,29,18,Brass,true);
            _post=Label(_receiver,"Selected station",13,292,476,27,19,Letter,true);
            _team=Label(_receiver,"Local crew",13,320,476,27,18,Muted);
            _mechanics=Label(_receiver,"Mechanics",13,348,476,26,17,Mint,true);
            _assignment=Label(_receiver,"Site",13,374,476,27,17,Letter);
            Add(_receiver,"aNext",12,408,225,39,v.NextPost);
            Add(_receiver,"aPriority",244,408,248,39,()=>v.Priority());

            _plot=Slot(_low,"Firing coordinates",24,2,1552,133).gameObject.AddComponent<ArtilleryPlot>();
            _plot.Owner=v;
            int divisions=v.Mobile ? 9 : 8;
            for (int i=0;i<=divisions;i++)
                Label(_low,"Datum",Mathf.Clamp(24+i*1552f/divisions-30,10,1534),115,58,18,14,Muted,false,Center)
                    .text=(i*(v.Mobile ? 400 : 200)).ToString();
            _solution=Label(_low,"Solution",24,137,932,33,19,Brass,true);
            _log=Label(_low,"Journal",962,137,614,33,18,Letter,true,TextAnchor.MiddleRight);
            Add(_low,"aMinus",24,176,53,43,()=>v.SetAim(v.Order.X-1));
            Add(_low,"aPlus",82,176,53,43,()=>v.SetAim(v.Order.X+1));
            Add(_low,"aAngle",141,176,137,43,()=>
            {
                if (v.Order.Direct) v.Amend(deck:(v.Order.Deck+1)%4);
                else v.Amend(angle:v.Order.Angle==38 ? 50 : v.Order.Angle==50 ? 65 : 38);
            });
            Add(_low,"aZone",284,176,154,43,()=>
            {
                if (v.Order.Direct) v.Amend(intercept:!v.Order.Intercept);
                else v.Amend(radius:v.Order.Radius switch { 0=>30, 30=>90, 90=>180, _=>0 });
            });
            Add(_low,"aLock",444,176,164,43,()=>v.AimContact());
            Add(_low,"aFire",614,176,149,43,()=>v.Amend(fire:!v.Order.Fire));
            Add(_low,"aLess",789,176,49,43,()=>v.Amend(duration:v.Duration-1));
            Add(_low,"aLength",843,176,110,43,()=>v.Amend(duration:v.Duration==12 ? 1 : 12));
            Add(_low,"aMore",958,176,49,43,()=>v.Amend(duration:v.Duration+1));
            Add(_low,"aLoop",1014,176,149,43,v.ToggleSeries);
            Add(_low,"aPause",1170,176,157,43,v.TogglePause);
            Add(_low,"aIssue",1334,176,242,43,()=>{ if (v.Planning) v.Issue(); else v.Interrupt(); });

            Add(_low,"aSend",24,229,195,43,()=>v.Amend(scout:v.Order.Scout==ScoutOrder.Send && !v.Order.Search ?
                ScoutOrder.Keep : ScoutOrder.Send));
            Add(_low,"aRecall",225,229,154,43,()=>v.Amend(scout:v.Order.Scout==ScoutOrder.Recall ?
                ScoutOrder.Keep : ScoutOrder.Recall));
            Add(_low,"aScout",385,229,170,43,v.TrackScout);
            _patrol=Label(_low,"Scouts",566,230,548,42,18,Letter,true,Center);
            Add(_low,"aLift",1123,229,170,43,v.ToggleShaft);
            Add(_low,"aView",1300,229,167,43,v.ToggleCutaway);
            Add(_low,"aSpeed",1474,229,102,43,v.ChangeSpeed);
            if (v.Mobile)
            {
                Add(_low,"mBack",24,282,123,43,()=>v.Amend(course:MarchOrder.Reverse));
                Add(_low,"mStop",153,282,123,43,()=>v.Amend(course:MarchOrder.Hold));
                Add(_low,"mGo",282,282,128,43,()=>v.Amend(course:MarchOrder.Forward));
                _drive=Label(_low,"Drive",417,282,349,43,18,Mint,true,Center);
                Add(_low,"mWeather",774,282,200,43,()=>v.SetWeather((RangeWeather)(((int)v.Battle.Weather+1)%4)));
                Add(_low,"mKit",980,282,194,43,()=>v.Amend(mission:v.Order.Mission switch
                {
                    EngineerMission.Scout=>EngineerMission.Foot,
                    EngineerMission.Foot=>EngineerMission.Carrier,
                    EngineerMission.Carrier=>EngineerMission.BridgeLayer,
                    _=>EngineerMission.Scout
                }));
                Add(_low,"mLead",1180,282,168,43,()=>v.AimAhead());
                Add(_low,"mTarget",1354,282,222,43,v.ToggleExercise);
            }
            int rule=v.Mobile ? 332 : 284;
            Block(_low,"Rule",24,rule,1552,1,Face);
            _help=Label(_low,"Hints",v.Mobile ? 1138 : 24,rule+3,v.Mobile ? 441 : 1552,39,18,Letter);
            if (v.Mobile) BuildWindows(v);
        }

        internal void Bind(RenderTexture texture) => _optic.texture=texture;
        internal void Animate() => _plot.SetVerticesDirty();
        internal void ReadPlot(Vector2? point, Camera camera) =>
            _plot.ReadSelection(point.HasValue && !WindowContains(point.Value,camera) ? point : null, camera);

        internal void Resize(float aspect)
        {
            float free=1600/Mathf.Max(.1f,aspect)-Header-_low.rect.height-20;
            float scale=Mathf.Clamp(free/458,.42f,1);
            _receiver.localScale=Vector3.one*scale;
            if (_arsenal)
            {
                float k=Mathf.Clamp(free/424,.4f,1);
                _arsenal.localScale=_history.localScale=_board.localScale=Vector3.one*k;
            }
            _receiver.anchoredPosition=new Vector2(1580-504*scale,-88);
        }

        internal bool Contains(Vector2 p, Camera camera) =>
            WindowContains(p,camera) ||
            RectTransformUtility.RectangleContainsScreenPoint(_top,p,camera) ||
            RectTransformUtility.RectangleContainsScreenPoint(_low,p,camera) ||
            RectTransformUtility.RectangleContainsScreenPoint(_receiver,p,camera);

        internal bool ScopePoint(Vector2 p, Camera camera,out float displacement)
        {
            displacement=0;
            if (!_optic.enabled || !RectTransformUtility.RectangleContainsScreenPoint(_optic.rectTransform,p,camera) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(_optic.rectTransform,p,camera,out var local))
                return false;
            displacement=Mathf.Round((local.x/484-.5f)*(26*1000f/460)*10)/10;
            return true;
        }

        internal static string RepairState(DamageControlReport r)
        {
            if (r.State==DamageControlState.Returning) return T("ReturningTeam",r.RemainingSteps);
            if (r.State==DamageControlState.Moving) return T("Moving",r.RemainingSteps);
            if (r.State==DamageControlState.Patched) return T("Patched",r.Restored);
            return T(r.State.ToString(),r.Work,r.RequiredWork);
        }

        internal static string TeamMessage(DamageControlReport r) =>
            T("duelTeam",r.RepairTeamNumber,RepairState(r),r.Kits);

        private void Crew(BastionArtillery v)
        {
            var a=v.Battle.Own;
            var repair=v.VisibleRepair;
            var m=v.Selected;
            var station=v.Station(m);
            _crew.text=v.VisibleFires>0 ? T("fireReport",v.VisibleFires,repair.Kits) : T("crew",repair.Kits);
            _crew.color=ShowcaseBatch.Paint(v.VisibleFires>0 ? Fault : Brass);
            _post.text=T("post",Name(m),station.health,m.Definition.MaxDurability,m.Position.Deck+1);
            _post.color=ShowcaseBatch.Paint(station.health<=m.Definition.CriticalDurabilityThreshold ?
                Fault : station.health<m.Definition.MaxDurability ? Brass : Letter);
            bool fighting=v.FireReport.Sites.Any(f=>f.ModuleId==m.Id && f.TeamNumber==station.team && f.Intensity>0);
            _team.text=station.team==0 ? T("unmanned") :
                T("team",station.team,T(fighting ? "suppress" : station.working ? "working" : "shelter"),station.morale);
            _mechanics.text=T("mechanic",repair.RepairTeamNumber,RepairState(repair));
            var site=a.PriorityId ?? repair.TargetId;
            _assignment.text=site.HasValue && a.Equipment.Hull.TryGetModule(site.Value,out var part)
                ? T("repairAt",Name(part)) : T("auto");
            if (v.Mobile)
            {
                var hazard=v.Hazards.Sites.FirstOrDefault(s=>s.ModuleId==m.Id);
                int holes=v.Hazards.Breaches.Count(b=>b.Open &&
                    a.Equipment.Hull.TryGetModuleAt(b.Face.Cell,out var post) && post==m);
                if (hazard.Smoke>0 || hazard.Fire>0 || holes>0)
                    _assignment.text=T("detailHazard",hazard.Smoke,hazard.Fire,holes);
            }
            Key("aNext",T("next"));
            bool clear=a.PriorityId==m.Id || !a.CanPrioritize(m.Id);
            Key("aPriority",T(clear && a.PriorityId.HasValue ? "auto" : "priority"),a.PriorityId.HasValue ? Brass : Face,
                v.Planning && (!clear || a.PriorityId.HasValue));
        }

        private string Latest(BastionArtillery v)
        {
            var range=v.Battle;
            for (int i=range.Journal.Count-1;i>=0;i--)
            {
                var report=range.Journal[i];
                if (v.Mobile)
                {
                    for (int j=report.Facts.Count-1;j>=0;j--)
                    {
                        var f=report.Facts[j];
                        if (!Disclosed(v,report,f)) continue;
                        if (f.Notice==RangeNotice.Team)
                        {
                            var h=report.Repair.Hits[f.Index];
                            return T("postAlarm",h.TeamNumber,T(h.LostPatch ? "breachAgain" :
                                h.Critical || h.Destroyed ? "casualty" : "damageAlarm"));
                        }
                        return Message(v,report,f);
                    }
                    continue;
                }
                if (report.Events.Count==0) continue;
                var e=report.Events[report.Events.Count-1];
                if (report==range.Last && (v.ShellTime<(float)e.Time ||
                    e.Friendly && e.Strike.Hit && !e.Intercept && !v.Sighting.HasValue)) continue;
                var hit=e.Strike;
                if (e.Intercept) return T("PatrolHit");
                if (!hit.Hit) return T("miss",report.Tick,hit.Point.X.ToString("0"));
                if (e.Friendly) return T("hit",report.Tick);
                if (hit.ModuleId.HasValue && range.Own.Equipment.Hull.TryGetModule(hit.ModuleId.Value,out var post))
                    return T("hitUs",report.Tick,Name(post),hit.Damage);
                return T("hitUs",report.Tick,T("exterior"),hit.PlateDamage);
            }
            return T("noReports");
        }

        private void Maneuver(BastionArtillery v, bool radio)
        {
            var range=v.Battle;
            var order=v.Order;
            var intel=v.Observer;
            bool plan=v.Planning;
            var battery=range.Own;
            var step=plan ? battery.PreviewMove(order.Course) : battery.Motion;
            _drive.text=step.Restriction switch
            {
                MarchRestriction.Terrain => T("bank"),
                MarchRestriction.Boundary => T("limit"),
                MarchRestriction.Fuel => T("dry"),
                MarchRestriction.Stations => T("disabled"),
                _ => T("motion",battery.Speed.ToString("+0.0;-0.0;0"),battery.Fuel)
            };
            Key("mBack",T("reverse"),order.Course==MarchOrder.Reverse ? Mint : Face,plan);
            Key("mStop",T("stop"),order.Course==MarchOrder.Hold ? Mint : Face,plan);
            Key("mGo",T("ahead"),order.Course==MarchOrder.Forward ? Mint : Face,plan);
            Key("mWeather",T(range.Weather.ToString()),range.Weather==RangeWeather.Calm ? Face : Brass,plan);
            bool ready=intel.Patrol==ScoutStatus.Ready;
            var mission=ready ? order.Mission : intel.Mission;
            Key("mKit",T(mission.ToString()),mission!=EngineerMission.Scout ? Mint : Face,plan && ready);
            Key("mLead",T("lead"),Face,plan && !order.Direct && v.Sighting.HasValue);
            if (range.Practice)
                Key("mTarget",T(range.MovingTarget ? "movingTarget" : "fixed"),range.MovingTarget ? Mint : Face,plan);
            else
                Key("mTarget",T(order.Search ? "cancel" : range.Searching ? "sweeping" : "sweep"),
                    order.Search || range.Searching ? Mint : Face,radio && intel.CanSend && !range.Searching);

            if (intel.WaitingAtGap && !intel.Engineers) _patrol.text=T("needKit");
            else if (intel.BuildWork>0 && !intel.BridgeKnown)
                _patrol.text=T("laying",intel.BuildWork,intel.BuildPhases);
            else if (intel.Dismounted) _patrol.text=T("dismount");
            else if (intel.BridgeKnown && !v.OtherPatrol.HasValue) _patrol.text+="    /    "+T("readyBridge");
        }

        internal void Show(BastionArtillery v)
        {
            var range=v.Battle;
            var own=range.Own;
            var intel=v.Observer;
            var order=v.Order;
            bool plan=v.Planning;
            _name.text=T(range.ShortStart && range.Practice ? "restartShort" : v.Mobile ? range.Practice ? "drill" : "field" : range.Practice ? "practice" : "combat");
            _gun.text=order.Direct ? T("postStatus",own.Center.ToString("0.#"),v.Health(own.Equipment.Gun),Cycle(own.Bow)) :
                T("gun",own.Center.ToString("0.#"),v.Health(own.Equipment.TurretPost),Cycle(own.Roof));
            _clock.text=plan ? D("plan",(range.Last?.Turn ?? 0)+1) : D("turn",range.Last.Turn,range.Last.Phase,v.Duration);
            _ammo.text=order.Direct ? T("resources",own.Charge,own.Heat,own.Belt) :
                T("ammo",own.Rounds,range.Practice && !v.Mobile ? T("stock") : v.Magazines.ToString(),own.Shots);
            Key("aMode",T(range.Practice ? "switchCombat" : "switchPractice"),Face,plan);
            Key("aDefense",T(range.Practice ? range.ProofRemaining>0 ? "remaining" : range.Mobile ? "trialBurst" : "returnFire" :
                range.EnemyEnabled ? "enemyOn" : "enemyOff",range.ProofRemaining),
                range.EnemyEnabled ? Fault : Face,plan && (!range.Practice || range.CanDemonstrate(order.Weapon)));
            Key("aNew",T("new"),Face,plan);
            Key("aLang",BastionTexts.CurrentLanguageCode=="ru" ? "EN" : "RU");

            string patrol=!own.Radio ? T("noRadio") : intel.PatrolX is decimal x ?
                T("sight",x.ToString("0"),T(intel.Patrol.ToString())) : T(intel.Patrol.ToString(),intel.ReserveIn);
            if (v.OtherPatrol is float foe) patrol+="    /    "+T("enemyScout",foe.ToString("0"));
            _patrol.text=range.Practice && !v.Mobile ? T("scope") : patrol;
            _status.text=v.Sighting is decimal fix ? T(range.Practice ? "target" : "fix",fix.ToString("0.#")) : T("scope");
            bool visible=v.Sighting.HasValue;
            _blind.SetActive(!visible);
            _optic.enabled=visible;
            _intel.text=T(intel.Heard ? "sound" : intel.MinX.HasValue ? "last" : "silent");
            _detail.text=intel.MinX.HasValue ? T("location",intel.MinX.Value.ToString("0"),intel.MaxX.Value.ToString("0"),intel.Age) : T("unknown");
            _reticle.text=patrol;
            decimal offset=order.X-(v.Sighting ?? 0);
            _cursor.gameObject.SetActive(visible && !order.Direct && Math.Abs(offset)<=26m);
            _cursor.anchoredPosition=new Vector2(232+(float)offset*(484*460f/26000),-35);
            Crew(v);

            string aim=order.X.ToString("0.#");
            string distance=(order.X-own.Center).ToString("0.#");
            if (range.TryForecast(order,out var curve))
            {
                string spread=range.ForecastSpread(order).ToString("0.0");
                string flight=curve.Duration.ToString("0.0");
                string charge=curve.Charge.ToString("0");
                string drift=(curve.Wind*curve.Duration*curve.Duration/2).ToString("+0.0;-0.0;0");
                _solution.text=v.Mobile ? T("solution",aim,distance,spread,drift,charge,flight) :
                    T("plot",aim,distance,spread,charge,flight);
            }
            else if (order.Direct)
            {
                decimal? target=order.Intercept ? (decimal?)v.OtherPatrol : v.Sighting;
                var gate=own.DirectGate(order,target);
                _solution.text=T("gate",T(order.Weapon.ToString()),target.HasValue ?
                    (target.Value-own.Center).ToString("0.#") : "—",RangeArmament.Reach(order.Weapon),
                    gate==GunneryWork.Fire ? T("onTarget") : T(gate.ToString(),own.DirectDelay));
            }
            else _solution.text=T("blocked",aim);
            _log.text=Latest(v);
            Key("aMinus","−1",Face,plan && order.X>0);
            Key("aPlus","+1",Face,plan && order.X<range.Extent);
            Key("aAngle",order.Direct ? T("deckAim",order.Deck+1) : T("elevation",order.Angle),Face,plan && !order.Intercept);
            if (order.Direct)
                Key("aZone",T(order.Intercept ? "antiPatrol" : "silhouette"),order.Intercept ? Brass : Face,
                    plan && order.Weapon==RangeWeapon.MachineGun);
            else Key("aZone",order.Radius==0 ? T("point") : T("zone",order.Radius),order.Radius>0 ? Brass : Face,plan);
            Key("aLock",T("lock"),Face,plan && !order.Direct && (visible || intel.MinX.HasValue));
            Key("aFire",T(order.Fire ? "fire" : "hold"),order.Fire ? Brass : Face,plan);
            Key("aLess","−",Face,plan && v.Duration>1);
            Key("aLength",T("phases",v.Duration),Face,plan);
            Key("aMore","+",Face,plan && v.Duration<12);
            Key("aLoop",T(v.Repeat ? "repeat" : "single"),v.Repeat ? Mint : Face,plan || v.Repeat);
            Key("aPause",D(v.Paused ? "resume" : "pause"),v.Paused ? Mint : Face,v.Playing);
            bool reacting=range.Interrupting || range.Last?.Interrupted==true && v.Playing;
            Key("aIssue",D(plan ? "issue" : reacting ? "pending" : range.CanInterrupt ? "interrupt" : "last"),
                plan ? Brass : Fault,v.CanIssue || v.CanInterrupt);
            bool radio=own.Radio && (!range.Practice || v.Mobile) && plan;
            if (v.Mobile) Maneuver(v,radio);
            Key("aSend",T(order.Scout==ScoutOrder.Send && !order.Search ? "cancel" : "send"),
                order.Scout==ScoutOrder.Send && !order.Search ? Mint : Face,radio && intel.CanSend);
            Key("aRecall",T(order.Scout==ScoutOrder.Recall ? "cancel" : "recall"),
                order.Scout==ScoutOrder.Recall ? Brass : Face,radio && intel.CanRecall);
            Key("aScout",T(v.FollowScout ? "own" : "follow"),v.FollowScout ? Mint : Face,
                v.FollowScout || intel.PatrolX.HasValue);
            Key("aView",T(v.Cutaway ? "exterior" : "cutaway"),v.Cutaway ? Mint : Face);
            Key("aLift",BastionTexts.Ui(v.ShaftCutaway ? "op.liftDoorsMouse" : "op.liftShaftMouse"),
                Face,v.Cutaway && !v.FollowScout);
            Key("aSpeed","× "+(v.Speed * GamePreferences.Speed).ToString("0.##"));
            _help.text=v.Paused ? D("paused") : reacting ? D("reaction") :
                !GamePreferences.Hints && range.ProofRemaining==0 ? "" : !plan ? T("clockInfo") : range.ProofRemaining>0 ? T("pairInfo") :
                v.Cutaway ? T("repairInfo") : v.Mobile ? T(range.Practice ? "verifyAim" :
                    visible ? "leadInfo" : order.Search || range.Searching ? "searchInfo" : "mHint") :
                    T(range.Practice ? "practiceInfo" : "blindInfo");
            if (v.Mobile) Windows(v);
            Animate();
        }
    }
}
