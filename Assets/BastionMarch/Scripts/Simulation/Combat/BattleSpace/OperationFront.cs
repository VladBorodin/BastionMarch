using System;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationEngagement
    {
        private OpMount _interceptor;
        private EngineerMission _searchKit;
        private int _westSeenAt=-10,_eastSeenAt=-10;
        private double _westLast,_eastLast;

        // Use the last committed velocity for both the sight and the actual
        // order. Projecting another position never advances acceleration.
        private OpPose Maneuver(OperationHull hull,double center,bool east,int course,double? previous=null)
        {
            if(Stopped || hull.Stationary) course=0;
            double radius=hull.Width/2+14;
            double lo=east ? OpField.GapEast+radius : radius;
            double hi=east ? Length-radius : OpField.GapWest-radius;
            double direction=east ? -1 : 1;
            double delta=course==2
                ? Math.Max(0,1550-(east ? Length-center : center))
                : course*Length;
            double speed=hull.SpeedLimit*4;
            if(hull.Tactical)
            {
                double old=previous ?? (east ? _eastPose : WestPose).Velocity;
                double surface=Weather==RangeWeather.Rain && hull.Frame==OpFrame.Wheeled ? .82 : 1;
                speed=hull.SpeedLimit*MetresPerPhase*surface;
                if(course!=0 && old*direction*course>=0)
                    speed=Math.Min(speed,Math.Abs(old)+Math.Max(.45,speed/6));
                else speed=0;
            }
            double next=Math.Clamp(center+direction*Math.Clamp(delta,-speed,speed),lo,hi);
            double distance=next-center;
            if(hull.Fuel<BattleFuel(hull,distance)) distance=0;
            return Pose(hull,center,east,distance);
        }

        private static int BattleFuel(OperationHull hull,double distance)=>
            distance==0 ? 0 : hull.Tactical ? hull.BattleDriveFuel(distance/MetresPerPhase) :
            hull.Design?.Modern==true ? hull.BattleDriveFuel(distance/4) :
                (hull.MobilityCost(distance/4)+1)/2;

        private OpCommand OpposingOrder(RangeIntelView view)
        {
            var order=OpCommand.Deploy(_enemy);
            order.Fire=Ai ? OpFire.Area : OpFire.Stop;
            order.Course=Ai ? 1 : 0;
            if(Ai && view.IdentifiedX is decimal x && _east-(double)x<540) order.Course=0;
            if(_enemy.Tactical) ApplyDoctrine(ref order,view);
            foreach(var post in _enemy.Posts)
            {
                if(!post.Artillery || post.Spec==null && post!=_enemy.Roof) continue;
                var shell=order.GetPost(post.Id);
                shell.Weapon=post.Options[(Tick/15)%post.Options.Count];
                shell.Height=Tick%14<7 ? 4 : 7;
                // Alternate between the centre and sectors of the visible outline.
                // Do not read enemy room coordinates for fire control.
                if(view.Visual && (!_enemy.FieldOps || !view.EnemyPatrolFired))
                {
                    shell.Mode=OpMode.Player;
                    int half=(int)((view.MaxX.Value-view.MinX.Value)/2);
                    int sector=(post.Fired/3)%3;
                    shell.Offset=Math.Min(42,half/2)*(sector==2 ? -1 : sector);
                }
                order.SetPost(post.Id,shell);
            }
            return order;
        }

        private void FrontCombat(RangeIntelView old,RangeIntelView foe,
            out RangeIntelInput westInput,out RangeIntelInput eastInput)
        {
            var ai=OpposingOrder(foe);
            _enemy.Emergency=Ai ? _enemy.Fuse>0 ? OpOrder.Cool : OpOrder.Seal : OpOrder.Auto;
            if(Own.FieldOps)
            {
                int course=Approach(Own,old,WestPose,_west,_orders.Withdraw ? -1 : _orders.Course,
                    Phase==1 ? _orders.Scout : ScoutOrder.Keep,_orders.Withdraw);
                int opposing=Approach(_enemy,foe,_eastPose,_east,ai.Course,ScoutOrder.Keep,_escape>0);
                WestPose=Maneuver(Own,_west,false,course);
                _eastPose=Maneuver(_enemy,_east,true,opposing);
            }
            else
            {
                Own.BoardBeforeMoving=_orders.Withdraw || _orders.Course!=0 || Stopped;
                bool recall=Own.BoardBeforeMoving && System.Linq.Enumerable.Any(Own.Lifts,l=>l.KeelOpen);
                WestPose=Maneuver(Own,_west,false,recall ? 0 : _orders.Withdraw ? -1 : _orders.Course);
                _eastPose=Maneuver(_enemy,_east,true,ai.Course);
            }
            _interceptor=null;
            if(old.IdentifiedX is decimal first) { _westLast=(double)first; _westSeenAt=Tick; }
            if(foe.IdentifiedX is decimal other) { _eastLast=(double)other; _eastSeenAt=Tick; }
            int eastDamage=ExecuteBattery(WestPose,_orders,old,_observedSpeed);
            if(eastDamage<100) eastDamage=Math.Min(100,eastDamage+CoverPatrol(old));
            int westDamage=ExecuteBattery(_eastPose,ai,foe,_enemyObservation);
            if(Own.FieldOps) westDamage=Math.Min(100,westDamage+CoverFromPosts(foe));
            Own.SpendFuel(BattleFuel(Own,WestPose.Velocity));
            _enemy.SpendFuel(BattleFuel(_enemy,_eastPose.Velocity));
            ResolveFlights();
            if(Own.FieldOps) ResolvePostHits();
            Own.EndStep();
            _enemy.EndStep();

            var order=Phase==1 && !Stopped ? _orders.Scout : ScoutOrder.Keep;
            if(order!=ScoutOrder.Keep)
            {
                _search=order==ScoutOrder.Send && _orders.ScoutX==0;
                if(_search) _searchKit=_orders.Kit;
            }
            bool smoke=Phase==1 && _orders.Smoke && !Stopped;
            if(smoke)
            {
                Own.SmokeCharges--;
                Own.Note("screen");
            }
            if(Own.Tactical)
            {
                var mission=foe.BridgeKnown && _enemy.CanLaunch(EngineerMission.Scout) ?
                    EngineerMission.Scout : EngineerMission.BridgeLayer;
                bool scan=AutoScan(foe);
                westInput=TacticalSenses(WestPose,old,order,_search ? _searchKit : _orders.Kit,
                    _orders.ScoutX,_search,_orders.Withdraw,smoke,Phase==1 && _orders.Scan,westDamage);
                eastInput=TacticalSenses(_eastPose,foe,ScoutOrder.Keep,mission,0,Ai,_escape>0,false,scan,eastDamage);
                return;
            }
            // Legacy orders replace an expended patrol after the reserve delay.
            if(order==ScoutOrder.Recall && (!old.CanRecall || !Own.RadioOnline)) order=ScoutOrder.Keep;
            if(!Stopped && !_orders.Withdraw && _search && old.CanSend && old.Patrol!=ScoutStatus.Returning &&
                Own.RadioOnline && Own.Working(OpRole.Hangar)) order=ScoutOrder.Send;
            decimal goal=_search ? ScoutGoal(old,false) : _orders.ScoutX;
            var eastOrder=Ai && !Stopped && _enemy.RadioOnline && _enemy.Working(OpRole.Hangar) &&
                foe.CanSend && foe.Patrol!=ScoutStatus.Returning ? ScoutOrder.Send : ScoutOrder.Keep;
            westInput=ReportSenses(WestPose,old,order,_search ? _searchKit : _orders.Kit,goal,smoke,westDamage);
            eastInput=ReportSenses(_eastPose,foe,eastOrder,EngineerMission.BridgeLayer,ScoutGoal(foe,true),false,eastDamage);
        }

        private static decimal ScoutGoal(RangeIntelView view,bool east)
        {
            if(view.IdentifiedX is decimal x)
            {
                decimal distance=380m*view.SightRadius/260m;
                return Math.Clamp(x+(east ? distance : -distance),0,OpField.Length);
            }
            return east ? 60 : OpField.Length-60;
        }

        private RangeIntelInput ReportSenses(OpPose pose,RangeIntelView view,ScoutOrder order,
            EngineerMission kit,decimal goal,bool screen,int losses)
        {
            var h=pose.Hull;
            var signal=OpSignal.None;
            if(h.TripodTick==h.Tick) signal|=OpSignal.Light;
            if(pose.Velocity!=0 && !(pose.Facing*pose.Velocity<0 && (screen || view.SmokeLeft>0)))
                signal|=OpSignal.Motion;
            foreach(var p in h.Posts)
                if(p.Status=="fired")
                    signal|=p.Signature;
            bool sensors=h.Tactical ? h.RadarOnline : h.Powered && h.Working(OpRole.Radar);
            decimal visibility=h.Tactical || sensors ? 1m : h.Design!=null && h.Working(OpRole.Scouts) ? .8m : .65m;
            return new RangeIntelInput((decimal)(pose.X+pose.Velocity),(signal&OpSignal.Artillery)!=0,
                order,goal,!h.RadioOnline,launchX:(decimal)pose.X,
                sight:GunneryWeather.Sight(Weather)*visibility,mission:kit,signal:signal,
                scanner:sensors,smoke:screen,hullWidth:(decimal)h.Width,patrolDamage:losses,hullHeight:(decimal)h.Height);
        }

        private void ReportFront(RangeIntelView old)
        {
            if(Intel.EnemyPatrolDestroyed)
            {
                if(_interceptor!=null)
                {
                    Own.Crew.Credit(_interceptor.RoomId);
                    ReportImpact(_interceptor,"patrolDown",_interceptor.Weapon);
                }
                else Own.Note("patrolDown");
            }
            else if(old.EnemyPatrolX.HasValue && !Intel.EnemyPatrolX.HasValue)
                Own.Note("patrolFaded");
            if(Intel.EnemyPatrolX.HasValue && !old.EnemyPatrolX.HasValue)
                Own.Note("patrolSeen",-1,(int)Intel.EnemyPatrolX.Value);
        }

        private string ImpactResult(Round r)
        {
            if(r.Contact.Part==OpRole.Shield) return "impactShield";
            if(r.Contact.Hit) return r.Bounce ? "impactBounce" : "hit";
            // A miss classification uses the observed silhouette only.
            if(r.Contact.Point.X<(double)Intel.MinX.Value) return "impactShort";
            if(r.Contact.Point.X>(double)Intel.MaxX.Value) return "impactLong";
            return "miss";
        }

        private void ReportImpact(Round r,string code)=>ReportImpact(r.Post,code,r.Path.Weapon);

        private void ReportImpact(OpMount p,string code,RangeWeapon type)
        {
            p.Report=code;
            p.ReportWeapon=type;
            p.ReportTick=Own.Tick;
            Own.Note(code,p.RoomId,(int)type,p.Id+1);
        }
    }
}
