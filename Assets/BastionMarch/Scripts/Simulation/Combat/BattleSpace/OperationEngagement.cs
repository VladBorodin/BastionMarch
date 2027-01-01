using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    // The original two sight channels survive in BM1. Newer encounters
    // supply explicit orders for every installed firing station.
    public partial struct OpCommand
    {
        public int X, Offset, Height, Angle, Course, Phases;
        public bool Roof, Bow, Track, Lead, Withdraw;
        public ScoutOrder Scout;
        public EngineerMission Kit;
        public RangeWeapon Shell, Direct;
        public OpOrder Emergency;
        public int Priority;
        public OpFire Fire;
        public bool Smoke, ChargeShieldsFirst, Scan;
        public int ScoutX;
        private OpPostOrder[] _posts;
        public static OpCommand Initial => new()
        {
            X=2280,Height=6,Phases=8,Roof=true,Bow=true,Track=true,Lead=true,
            Priority=-1,Shell=RangeWeapon.Piercing,Direct=RangeWeapon.ContinuousLaser,
            Scout=ScoutOrder.Send,Kit=EngineerMission.BridgeLayer
        };

        internal bool Valid(OperationHull h) => X>=0 && X<=(h.IsFront ? OpField.Length : GunneryRange.MobileLength) &&
            Height>=0 && Height<=22 && Offset>=-42 && Offset<=42 && Course>=-1 && Course<=(h.IsFront ? 2 : 1) &&
            Phases>=1 && Phases<=12 && Angle is 0 or 38 or 50 or 65 &&
            Scout>=ScoutOrder.Keep && Scout<=ScoutOrder.Recall &&
            Kit>=EngineerMission.Scout && Kit<=EngineerMission.Carrier &&
            Shell>=RangeWeapon.Standard && Shell<=RangeWeapon.Incendiary &&
            Direct>=RangeWeapon.Laser && Direct<=RangeWeapon.MachineGun &&
            Emergency>=OpOrder.Auto && Emergency<=OpOrder.Repair &&
            Priority>=-1 && Priority<h.Rooms.Count && StationsValid(h);
    }

    public enum OpOutcome { Fighting, Suppressed, Retreat, Overrun }

    public readonly struct OpFlight
    {
        public readonly OpTrajectory Path;
        public readonly int Age;
        public readonly double Until;
        public readonly bool Friendly,Hit,ShieldHit;
        public readonly OpPoint End,Reflection,ShieldNormal;
        internal OpFlight(OpTrajectory path,bool friendly)
        {
            Path=path; Friendly=friendly; Age=0; Until=path.AimTime;
            End=path.Target; Hit=false; Reflection=default;
            ShieldHit=false; ShieldNormal=default;
        }
        internal OpFlight(OpTrajectory path,int age,OpContact contact,bool friendly,
            bool visible,OpPoint reflection)
        {
            Path=path; Age=age; Friendly=friendly; Hit=visible && contact.Hit;
            ShieldHit=Hit && contact.Part==OpRole.Shield;
            ShieldNormal=ShieldHit ? contact.Normal : default;
            Until=visible ? contact.PathTime : Math.Min(age+1,path.Duration);
            End=path.At(Until);
            Reflection=visible ? reflection : default;
        }
    }

    public sealed partial class OperationEngagement
    {
        private readonly RangeIntel _intel;
        private readonly BattleRandomSource _random;
        private readonly OperationHull _enemy;
        private readonly List<Round> _rounds=new();
        private readonly List<OpFlight> _visible=new();
        // Keep the nominal end of unobserved flights. Their disappearance must
        // not disclose a hit outside the observers' radius.
        private readonly List<Round> _predictions=new();
        private readonly List<decimal> _blasts=new();
        private readonly Guid _lane=new("474b52c1-5d28-474f-94d1-d419f3045083");
        private TurnCycle _clock;
        private OpCommand _orders;
        private int _suppression,_withdrawal;
        private double _west,_east,_westMarker,_eastMarker,_observedSpeed,_enemyObservation;
        private bool _search,_returning;
        private readonly List<Round> _reports=new();
        private sealed class Round
        {
            public bool West,Seen,Small,Spent;
            public OpTrajectory Path;
            public int Started;
            public OpContact Contact;
            public OpMount Post;
            public int Absorbed;
            public bool Bounce;
        }

        public OperationHull Own { get; }
        public OperationHull Observed => Intel.Visual ? _enemy : null;
        public RangeIntelView Intel => _intel.West;
        public RangeWeather Weather { get; }
        public bool Ai { get; }
        public bool Searching=>Own.IsFront && _search && !Stopped;
        public int Length=>Own.IsFront ? OpField.Length : (int)GunneryRange.MobileLength;
        public OpCommand InitialOrder=>OpCommand.Deploy(Own);
        public int Tick => Intel.Tick;
        public bool Active => Time?.Stage==TurnStage.ActionResolution;
        public BattleTimeSnapshot Time { get; private set; }
        public OpOutcome Outcome { get; private set; }
        public bool Stopped => Outcome!=OpOutcome.Fighting;
        public bool Settled => Stopped && _rounds.Count==0 && (Outcome==OpOutcome.Overrun ||
            Own.Safe && (_enemy.Safe || _scuttled) && !_returning && !EvacuationPending);
        public bool Interrupting { get; private set; }
        public bool CanInterrupt => Active && !Interrupting && !Stopped && Time.CurrentActionPhase<Time.ActionPhaseCount;
        public int Withdrawal => _withdrawal;
        public double X => _west;
        public double? SeenX => Intel.Visual ? _east : null;
        public double Marker => _westMarker;
        public OpCommand LastOrder => _orders;
        public OpPose WestPose { get; private set; }
        private OpPose _eastPose;
        public OpPose? VisiblePose => Intel.Visual ? _eastPose : null;
        public IReadOnlyList<OpFlight> Flights { get; }
        public int ShotsInFlight => _rounds.Count(r=>r.West)+_predictions.Count;
        public double Reveal { get; private set; }
        public double EnemyReveal { get; private set; }
        public int Turn { get; private set; }
        public int Phase { get; private set; }

        internal OperationEngagement(OperationHull player,OperationHull foe,bool ai,RangeWeather weather,ulong seed,
            OpGarrison garrison=OpGarrison.Redoubt)
        {
            Own=player; _enemy=foe; Ai=ai; Weather=weather;
            _random=new BattleRandomSource(seed);
            _west=foe.Stationary ? 1090 : 1390;
            _east=foe.Stationary ? 2490 : 2190;
            _westMarker=2280;
            _eastMarker=1200;
            if(player.IsFront)
            {
                _west=180;
                _east=Length-180;
                _westMarker=_eastMarker=Length/2;
                _orders=InitialOrder;
            }
            _intel=new RangeIntel(0,Length,(decimal)_west,(decimal)_east,crossing:true);
            if(player.FieldOps)
            {
                player.Landing=new OpLanding();
                foe.Landing=new OpLanding();
            }
            WestPose=Pose(player,_west,false,0);
            _eastPose=Pose(foe,_east,true,0);
            Flights=_visible.AsReadOnly();
            if(player.FieldOps && foe.Stationary) foe.MusterPosts(garrison,_east);
            Own.Crew.Deploy(); foe.Crew.Deploy();
            if(player.Tactical) Muster(garrison,seed);
        }

        public static OpPose Pose(OperationHull hull,double center,bool east,double velocity)
        {
            double pitch=hull.Stationary || hull.IsFront ? 0 : (east ? -1 : 1)*(.85*Math.Sin(center/40)+.45*Math.Cos(center/17));
            double y=hull.FieldOps ? hull.Landing.Height : hull.Stationary ? 2 : 1.75+Math.Min(.25,Math.Abs(velocity)*.12);
            return new OpPose(hull,center,east,y,pitch,velocity);
        }

        private static double Travel(OperationHull h,double x,bool east,int course)
        {
            double velocity=(east ? -1 : 1)*course*h.SpeedLimit;
            if(velocity==0 || h.Fuel<h.MobilityCost(velocity)) return 0;
            // Each envelope includes overhang, maximum pitch and clearance.
            // Both linear sweeps stay disjoint even if their ends coincide in time.
            double margin=h.Width*.5+14;
            double lo=east ? (double)RangeIntel.GapEast+margin : margin;
            double hi=east ? GunneryRange.MobileLength-margin : (double)RangeIntel.GapWest-margin;
            return Math.Clamp(x+velocity,lo,hi)-x;
        }

        internal bool Issue(BattleTimeSnapshot token,OpCommand cmd)
        {
            if(!ReferenceEquals(Time,token) || Active || Settled || !cmd.Valid(Own)) return false;
            if(Own.IsFront && !Stopped && cmd.Smoke && (Own.SmokeCharges<=0 || Intel.SmokeLeft>0)) return false;
            if(cmd.Scan && (Stopped || cmd.Withdraw || !Own.CanScan)) return false;
            if(!Stopped && cmd.Withdraw && !Own.CanLeave) return false;
            if(!Stopped && cmd.Scout!=ScoutOrder.Keep && !((Searching || Own.Landing.Pending) && cmd.Scout==ScoutOrder.Recall) && (!Own.RadioOnline ||
                cmd.Scout==ScoutOrder.Recall && !Intel.CanRecall ||
                cmd.Scout==ScoutOrder.Send && !CanDispatch(cmd.Kit))) return false;
            if(_clock==null) _clock=new TurnCycle(1,cmd.Phases);
            else if(!_clock.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>(),null,cmd.Phases).IsSuccess)
                throw new InvalidOperationException("Operation clock refused turn");
            if(!_clock.TryConfirmPlanning().IsSuccess) throw new InvalidOperationException("Planning not confirmed");
            _orders=cmd;
            Own.Emergency=cmd.Emergency;
            Own.Priority=cmd.Priority;
            if(Own.IsFront) _westMarker=cmd.PostCount==0 ? cmd.X : AimPoint(cmd,0)?.X ?? cmd.GetPost(0).X;
            else if(!cmd.Track || !Intel.Visual || Turn==0) _westMarker=cmd.X;
            Time=new BattleTimeSnapshot(_clock);
            return true;
        }

        internal bool Interrupt(BattleTimeSnapshot token)
        {
            if(!CanInterrupt || !ReferenceEquals(Time,token)) return false;
            Interrupting=true;
            return true;
        }

        public OpTrajectory Preview(OpCommand cmd,bool direct)
        {
            if(Own.IsFront) return Preview(cmd,direct ? Own.Bow.Id : Own.Roof.Id);
            if(!cmd.Valid(Own) || direct && !Intel.Visual) return default;
            var pose=Pose(Own,_west,false,Travel(Own,_west,false,cmd.Course));
            double aim=cmd.Track && Intel.Visual ? _east+cmd.Offset : cmd.X;
            return OperationBallistics.Aim(pose,new OpPoint(aim,cmd.Height),direct ? cmd.Direct : cmd.Shell,
                direct ? 0 : cmd.Angle,Weather,cmd.Lead && cmd.Track && Intel.Visual ? _observedSpeed : 0);
        }

        private void Fire(OpPose source,OpMount mount,OpCommand order,double marker,bool visual,double lead)
        {
            var h=source.Hull;
            bool roof=mount.Artillery;
            bool enabled=roof ? order.Roof : order.Bow;
            var type=roof ? order.Shell : order.Direct;
            var post=roof ? OpRole.Turret : OpRole.Gun;
            var room=h.Find(post);
            void Wait(string code)
            {
                if(mount.Status!=code && code!="hold" && code!="reload" && code!="aim")
                    h.Note(code,room.Id);
                mount.Status=code;
            }
            if(!enabled || Stopped || order.Withdraw) {Wait("hold"); return;}
            if((roof ? h.TurretHp : h.GunHp)==0 || room.Hp==0) {Wait("op.mount");return;}
            if(!h.Powered || !h.Working(OpRole.Generator)) {Wait("power");return;}
            if(!h.Working(post)) {Wait("unmanned"); return;}
            if(!roof && !visual) {Wait("blind");return;}
            bool energy=RangeArmament.Cost(type)>0;
            if(energy && (!h.Working(OpRole.Battery) || h.Charge<RangeArmament.Cost(type))) {Wait("charge");return;}
            if(!energy && mount.Loaded<(roof ? 1 : RangeArmament.Burst))
            {
                int count=roof ? Math.Min(8,h.Shells) : Math.Min(RangeArmament.Belt,h.Belts);
                if(count==0) {Wait("empty");return;}
                if(!h.Working(OpRole.Magazine) || roof && !h.Working(OpRole.Shaft)) {Wait("feed");return;}
                if(++mount.Feeding>=2)
                {
                    mount.Feeding=0;
                    if(roof) h.Shells-=count; else h.Belts-=count;
                    mount.Loaded=count;
                }
                Wait("loading");return;
            }

            var target=new OpPoint(marker,order.Height);
            var shot=OperationBallistics.Aim(source,target,type,roof ? order.Angle : 0,Weather,lead);
            if(!shot.Valid) {Wait(shot.Error);return;}
            bool changed=mount.Weapon!=type;
            mount.Weapon=type;
            double speed=roof ? h.Frame==OpFrame.Tracked ? 7 : 10 : 14;
            double delta=shot.LocalAngle-mount.Angle;
            mount.Traverse=Math.Clamp(delta,-speed,speed);
            mount.Angle+=mount.Traverse;
            if(Math.Abs(delta)>speed || changed || mount.Status=="hold") {Wait("aim");return;}
            if(mount.Delay>0) {Wait("reload");return;}
            if(mount.Heat+RangeArmament.Heat(type)>100) {Wait("hot");return;}

            // Sample only after all gates have admitted a launch. Adjust the world point
            // before solving the flight so dispersion never creates a detached muzzle.
            if(roof)
            {
                uint key=source.East ? 719u : 711u;
                double deviation=(_random.SampleUnit(Turn,Phase,_lane,key)+_random.SampleUnit(Turn,Phase,_lane,key+1)-1);
                double spread=(1.1+Math.Abs(source.Velocity)*.5+Math.Abs(source.X-marker)/420)*
                    (double)GunneryWeather.Dispersion(Weather);
                spread*=visual ? 1 : 8;
                if(!h.Working(OpRole.Command)) spread*=2;
                var actual=OperationBallistics.Aim(source,target+new OpPoint(deviation*spread,0),
                    type,order.Angle,Weather,lead);
                if(!actual.Valid) {Wait(actual.Error);return;}
                shot=actual;
            }
            mount.Angle=shot.LocalAngle;
            if(!energy) mount.Loaded-=roof ? 1 : RangeArmament.Burst;
            h.Charge-=RangeArmament.Cost(type);
            mount.Heat+=RangeArmament.Heat(type);
            mount.Delay=roof ? 4 : type switch {RangeWeapon.Plasma=>4,RangeWeapon.Laser=>3,_=>1};
            mount.Fired++;
            mount.Status="fired";
            _rounds.Add(new Round{Path=shot,Started=Tick+1,West=!source.East,Seen=!source.East || Intel.Visual});
            h.Note("fired",room.Id,(int)type);
        }

        private static RangeIntelInput Sense(OperationHull h,OpPose pose,ScoutOrder order,
            EngineerMission kit,decimal goal,RangeWeather weather)
        {
            bool fired=h.Roof.Status=="fired" || h.Bow.Status=="fired" && h.Bow.Weapon==RangeWeapon.MachineGun;
            return new RangeIntelInput((decimal)(pose.X+pose.Velocity),fired,order,Math.Clamp(goal,0,3600),
                !h.RadioOnline,launchX:(decimal)pose.X,
                sight:GunneryWeather.Sight(weather)*(h.Working(OpRole.Radar) ? 1 : .65m),mission:kit);
        }

        private void LegacyCombat(RangeIntelView old,RangeIntelView foe,bool detected,bool enemyFix,
            out RangeIntelInput westInput,out RangeIntelInput eastInput)
        {
            var ai=OpCommand.Initial;
            ai.Height=Tick%14<7 ? 4 : 7;
            ai.Roof=Ai && (enemyFix || foe.MinX.HasValue);
            ai.Bow=Ai && enemyFix;
            ai.Shell=(RangeWeapon)((Tick/11)%4);
            ai.Direct=RangeWeapon.Plasma;
            ai.Course=Ai && Tick%23<6 ? 1 : 0;
            _enemy.Emergency=Ai ? _enemy.Fuse>0 ? OpOrder.Cool : OpOrder.Seal : OpOrder.Auto;
            if(enemyFix) _eastMarker=_west;
            else if(foe.MinX.HasValue) _eastMarker=(double)((foe.MinX.Value+foe.MaxX.Value)/2);
            if(_orders.Track && detected) _westMarker=_east+_orders.Offset;
            else if(!_orders.Track) _westMarker=_orders.X;
            else if(Turn==1 && !detected && !old.MinX.HasValue) _westMarker=_orders.X;
            int course=Stopped ? 0 : _orders.Withdraw ? -1 : _orders.Course;
            WestPose=Pose(Own,_west,false,Travel(Own,_west,false,course));
            _eastPose=Pose(_enemy,_east,true,Travel(_enemy,_east,true,Stopped ? 0 : ai.Course));
            Fire(WestPose,Own.Roof,_orders,_westMarker,detected,_orders.Track && _orders.Lead && detected ? _observedSpeed : 0);
            Fire(WestPose,Own.Bow,_orders,_westMarker,detected,_orders.Track && _orders.Lead && detected ? _observedSpeed : 0);
            Fire(_eastPose,_enemy.Roof,ai,_eastMarker,enemyFix,enemyFix ? _enemyObservation : 0);
            Fire(_eastPose,_enemy.Bow,ai,_eastMarker,enemyFix,enemyFix ? _enemyObservation : 0);
            if(!Stopped)
            {
                if(WestPose.Velocity!=0) Own.Fuel-=Own.MobilityCost(WestPose.Velocity);
                if(_eastPose.Velocity!=0) _enemy.Fuel-=_enemy.MobilityCost(_eastPose.Velocity);
            }
            ResolveFlights();
            Own.EndStep(); _enemy.EndStep();
            var order=Phase==1 && !Stopped ? _orders.Scout : ScoutOrder.Keep;
            if(order!=ScoutOrder.Keep) _search=order==ScoutOrder.Send;
            decimal goal=_orders.X;
            if(_search && _orders.Track && old.Patrol==ScoutStatus.Watching &&
                Own.RadioOnline && Own.Working(OpRole.Hangar))
            {
                goal=detected ? (decimal)_east-55 : Math.Min(3500,old.PatrolX.GetValueOrDefault()+100);
                if(!detected && old.PatrolX>=3400) goal=1940;
                order=ScoutOrder.Send;
            }
            var eastOrder=Ai && !Stopped && _enemy.RadioOnline && _enemy.Working(OpRole.Hangar) &&
                foe.CanSend && (foe.Patrol==ScoutStatus.Ready || foe.Patrol==ScoutStatus.Watching) ?
                ScoutOrder.Send : ScoutOrder.Keep;
            decimal enemyGoal=enemyFix ? (decimal)_west+60 :
                foe.PatrolX.HasValue && foe.PatrolX<1500 ? Math.Max(200,foe.PatrolX.Value-125) : 1360;
            westInput=Sense(Own,WestPose,order,_orders.Kit,goal,Weather);
            eastInput=Sense(_enemy,_eastPose,eastOrder,EngineerMission.BridgeLayer,enemyGoal,Weather);
        }

        internal bool Step(BattleTimeSnapshot token)
        {
            if(!Active || !ReferenceEquals(Time,token)) return false;
            Turn=Time.TurnNumber; Phase=Time.CurrentActionPhase.Value;
            bool detected=Intel.Visual, enemyFix=_intel.East.Visual;
            var old=Intel;
            var foe=_intel.East;
            Own.ShieldsFirst=_orders.ChargeShieldsFirst;
            Own.BeginStep(); _enemy.BeginStep();
            ApplyExerciseFire();
            RangeIntelInput westInput,eastInput;
            if(Own.IsFront) FrontCombat(old,foe,out westInput,out eastInput);
            else LegacyCombat(old,foe,detected,enemyFix,out westInput,out eastInput);
            _west+=WestPose.Velocity;
            _east+=_eastPose.Velocity;
            if(!_intel.Advance(Tick+1,westInput,eastInput,_blasts,Turn,Phase,Own.FieldOps ? ResolvePatrolShot : null))
                throw new InvalidOperationException("Observation outside the phase");
            if(Own.Tactical) CompleteRecon();
            if(Own.FieldOps) ObservePosts();
            _observedSpeed=detected && Intel.Visual ? _eastPose.Velocity : 0;
            _enemyObservation=enemyFix && _intel.East.Visual ? WestPose.Velocity : 0;
            if(!detected && Intel.Visual) Own.Note("fix",-1,(int)_east);
            if(detected && !Intel.Visual)
            {
                Own.Note("lost");
                if(Own.Tactical && !Stopped && _orders.Fire==OpFire.Ready && !Own.CanLaunch(EngineerMission.Scout))
                    Own.Note("needSpotter");
            }
            if(!Intel.Visual && (Intel.Heard || Intel.Signal==OpSignal.Motion && Intel.Age==0))
                Own.Note(Intel.Signal switch
                {
                    OpSignal.Motion=>"movementSignal", OpSignal.Light=>"lightSignal",
                    OpSignal.Energy=>"thermalSignal", _=>"heard"
                });
            if(Intel.BridgeKnown && !old.BridgeKnown) Own.Note("bridge");
            if(Intel.Patrol==ScoutStatus.Lost && old.Patrol!=ScoutStatus.Lost) Own.Note("scoutLost");
            if(Own.IsFront) ReportFront(old);
            if(Own.Tactical) AssessBattle(_intel.East);
            // The scout can be lost to this very salvo. Only publish the
            // result if the sighting survived the observation step.
            foreach(var report in _reports)
            {
                if(!Intel.Visual)
                {
                    if(Tick+1-report.Started<report.Path.Duration)
                        _predictions.Add(report);
                    else if(Own.IsFront && !report.Small) ReportImpact(report,"impactUnknown");
                    continue;
                }
                if(Own.IsFront)
                {
                    if(report.Contact.Hit) Own.Crew.Credit(report.Post.RoomId);
                    ReportImpact(report,ImpactResult(report));
                    continue;
                }
                if(!report.Contact.Hit) { Own.Note("miss"); continue; }
                var role=RangeArmament.Direct(report.Path.Weapon) ? OpRole.Gun : OpRole.Turret;
                Own.Crew.Credit(Own.Find(role).Id);
                Own.Note("hit",-1,(int)report.Path.Weapon);
            }
            if(!Intel.Visual)
            {
                EnemyReveal=0;
                _visible.RemoveAll(v=>!v.Friendly);
                for(int i=0;i<_visible.Count;i++)
                {
                    var v=_visible[i];
                    if(v.Hit) _visible[i]=new OpFlight(v.Path,v.Age,default,true,false,default);
                }
            }
            bool already=Stopped;
            CheckResult();
            _returning=Stopped && Outcome!=OpOutcome.Overrun && _rounds.Count==0 &&
                Own.Safe && Own.Crew.RecallWatch();
            if(!_clock.TryAdvanceActionPhase(null,Interrupting || Stopped && (!already || Settled)).IsSuccess)
                throw new InvalidOperationException("Could not commit battle step");
            Interrupting=false;
            Time=new BattleTimeSnapshot(_clock);
            return true;
        }

        private void ResolveFlights()
        {
            _blasts.Clear(); _visible.Clear(); _reports.Clear(); _groundHits.Clear();
            _visible.AddRange(_bursts);
            _bursts.Clear();
            foreach(var r in _predictions)
            {
                _visible.Add(new OpFlight(r.Path,Tick+1-r.Started,default,true,false,default));
                if(Own.IsFront && !r.Small && Tick+2-r.Started>=r.Path.Duration) ReportImpact(r,"impactUnknown");
            }
            _predictions.RemoveAll(r=>Tick+2-r.Started>=r.Path.Duration);
            Reveal=EnemyReveal=0;
            foreach(var r in _rounds)
                r.Contact=OperationBallistics.TracePhysical(r.Path,Tick+1-r.Started,r.West ? _eastPose : WestPose,Own.IsFront);
            if(Own.Shields.Count!=0 || _enemy.Shields.Count!=0) ResolveFieldCrossings();
            foreach(var r in _rounds.OrderBy(r=>r.Contact.Time))
            {
                int age=Tick+1-r.Started;
                var hit=r.Contact;
                OpPoint bounce=default;
                if(hit.Ended)
                {
                    if(!r.Path.Instant && (!Own.FieldOps || r.Post.Artillery))
                        _blasts.Add((decimal)hit.Point.X);
                    if(r.Small && !hit.Hit && !hit.HitCover) _groundHits.Add(r);
                    if(hit.Hit)
                    {
                        var target=r.West ? _enemy : Own;
                        var source=r.West ? Own : _enemy;
                        var strike=OperationBallistics.Apply(target,hit,r.Path.Weapon);
                        var role=RangeArmament.Direct(r.Path.Weapon) ? OpRole.Gun : OpRole.Turret;
                        if(!r.West && _intel.East.Visual) source.Crew.Credit(r.Post?.RoomId ?? source.Find(role).Id);
                        r.Bounce=strike.Mark==OpMark.Ricochet;
                        if(strike.Mark==OpMark.Ricochet)
                            bounce=(r.West ? _eastPose : WestPose).WorldVector(strike.Reflection);
                        if(r.West)
                        {
                            if(Intel.Visual) _reports.Add(r);
                            else if(age+1<r.Path.Duration) _predictions.Add(r);
                            else if(Own.IsFront && !r.Small) ReportImpact(r,"impactUnknown");
                            if(Intel.Visual) EnemyReveal=Math.Max(EnemyReveal,hit.Time);
                        }
                        else Reveal=Math.Max(Reveal,hit.Time);
                    }
                    else if(!r.Small && r.West && Intel.Visual) _reports.Add(r);
                    else if(!r.Small && r.West && Own.IsFront) ReportImpact(r,"impactUnknown");
                }
                if(r.West || r.Seen && Intel.Visual)
                    _visible.Add(new OpFlight(r.Path,age,hit,r.West,Intel.Visual || !r.West,bounce));
            }
            _rounds.RemoveAll(r=>r.Contact.Ended);
        }

        private void CheckResult()
        {
            if(Own.Crew.Alive==0 || Own.Integrity<32 || Own.Destroyed(OpRole.Command) &&
                Own.Destroyed(OpRole.Helm)) Outcome=OpOutcome.Overrun;
            if(Stopped) return;
            if(_orders.Withdraw && Own.CanLeave) _withdrawal++; else _withdrawal=0;
            // A transport built without a battery cannot be disarmed. Losing
            // the last operational offensive mount is distinct from being
            // down to local defensive weapons. Keep legacy replay semantics.
            bool disarmed;
            if(_enemy.Design?.Modern==true)
            {
                bool offensive=_enemy.Posts.Any(p=>!p.Intercepts || p.InBow);
                disarmed=_enemy.Posts.Count!=0 && !_enemy.Posts.Any(p=>(!offensive || !p.Intercepts || p.InBow)
                    && p.Hp>0 && _enemy.InstallationReady(p.RoomId));
            }
            else disarmed=!_enemy.Posts.Any(p=>(p==_enemy.Bow || p.Artillery) &&
                p.Hp>0 && _enemy.Rooms[p.RoomId].Active);
            if(Own.Tactical)
            {
                ResolveTacticalOutcome(disarmed);
                return;
            }
            bool broken=_enemy.Destroyed(OpRole.Command) || _enemy.Destroyed(OpRole.Generator) ||
                disarmed || _enemy.Integrity<=72 || _enemy.Crew.Alive==0;
            _suppression=broken ? _suppression+1 : 0;
            if(_suppression>=3) Outcome=OpOutcome.Suppressed;
            else if(_withdrawal>=WithdrawalPhases) Outcome=OpOutcome.Retreat;
            if(Stopped) Own.Note(Outcome==OpOutcome.Retreat ? "retreat" : "silenced");
        }
    }
}
