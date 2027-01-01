using System;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationEngagement
    {
        public bool CanDispatch(EngineerMission mission)
        {
            if(Stopped || !Own.RadioOnline || !Intel.CanSend) return false;
            if(!Own.Tactical) return Own.Working(OpRole.Hangar);
            return Intel.Patrol==ScoutStatus.Ready ? Own.CanLaunch(mission) : Intel.PatrolDamage<(Own.FieldOps ? 25 : 1);
        }

        // The next target is calculated strictly from the observer's last
        // bulletin. A missing fix does not follow a hidden moving target.
        private decimal Standoff(RangeIntelView view,bool east)
        {
            decimal direction=east ? -1 : 1;
            decimal reach=view.PatrolSightRadius;
            if(reach<=0) reach=OpField.PatrolSight;
            // In clear air a loaded bridge layer keeps ~730 m. A scout with
            // dedicated optics can work still farther outside the MG envelope.
            decimal distance=Math.Max(360m,.895m*reach);
            double eye=OpSensors.Eye(view.Mission);
            int last=east ? _eastSeenAt : _westSeenAt;
            if(last>=0 && Tick-last<=OpField.ContactMemory)
            {
                decimal fix=(decimal)(east ? _eastLast : _westLast);
                decimal goal=fix-direction*distance;
                // A higher angle over a parapet can be obtained by backing
                // farther away. Do not stay on the exposed bank for a fix.
                for(decimal d=distance;d<=reach-4;d+=4)
                {
                    decimal candidate=fix-direction*d;
                    if(!OpField.ClearSight(candidate,eye,fix,8)) continue;
                    goal=candidate;
                    break;
                }
                if(!view.Visual && view.PatrolX is decimal at && direction*(goal-at)>=0)
                {
                    // Finish any ongoing retreat through cover. Only probe
                    // forward after the smoke could have dissipated.
                    if(!OpField.ClearSight(at,eye,fix,8))
                        return Math.Clamp(at-direction*view.Mission.Speed(true),0,OpField.Length);
                    if(Tick-last<=OpField.SmokePhases) return at;
                    goal=at+direction*4m;
                }
                return Math.Clamp(goal,0,OpField.Length);
            }
            return east ? 60 : OpField.Length-60;
        }

        private RangeIntelInput TacticalSenses(OpPose pose,RangeIntelView view,ScoutOrder order,
            EngineerMission kit,decimal goal,bool search,bool withdraw,bool smoke,bool scan,int damage)
        {
            var h=pose.Hull;
            bool east=pose.East;
            bool away=view.Squad.X.HasValue;
            var ramp=h.Landing;
            if(away) kit=view.Mission;
            else if(ramp.Pending && order==ScoutOrder.Keep)
            {
                kit=ramp.Kit;
                goal=ramp.Destination;
                order=ScoutOrder.Send;
            }
            if(Stopped || withdraw || !h.RadioOnline)
            {
                if(!east) _search=false;
                order=away ? ScoutOrder.Recall : ScoutOrder.Keep;
            }
            else if(search && view.Patrol!=ScoutStatus.Returning && view.CanSend)
            {
                goal=Standoff(view,east);
                // At close range the carrier's own optics suffice. Don't send
                // the observer through the line or keep relaunching it there.
                bool close=view.IdentifiedX is decimal known &&
                    Math.Abs(known-(decimal)pose.X)<=view.SightRadius*.85m;
                order=close ? away ? ScoutOrder.Recall : ScoutOrder.Keep : ScoutOrder.Send;
                if(!east && close) _search=false;
            }
            if(order==ScoutOrder.Recall && !away) order=ScoutOrder.Keep;
            bool waiting=false;
            if(order==ScoutOrder.Send)
            {
                if(!view.CanSend || view.PatrolDamage>=(h.FieldOps ? 25 : 1)) order=ScoutOrder.Keep;
                else if(h.FieldOps && !away && h.CanLaunch(kit) &&
                    (!ramp.Open || ramp.Room!=h.DoorFor(kit,false)))
                {
                    waiting=true;
                    ramp.Kit=kit;
                    ramp.Destination=goal;
                    order=ScoutOrder.Keep;
                }
                else if(!away && !h.LaunchPatrol(kit))
                {
                    order=ScoutOrder.Keep;
                    if(!east)
                    {
                        _search=false;
                        h.Note("op.patrolStand");
                    }
                }
            }

            var movement=ReportSenses(pose,view,order,kit,goal,smoke,damage);
            // The true range is only used to resolve the requested pulse.
            // Neither the AI order nor the player preview has access to it.
            decimal distance=(decimal)(_eastPose.X+_eastPose.Velocity-WestPose.X-WestPose.Velocity);
            var sensors=h.ResolveScan(scan,Stopped || withdraw,east ? Own : _enemy,distance,view,Turn,Phase,Weather);
            if(!h.FieldOps) return new RangeIntelInput(movement,sensors);
            ramp.Pending=waiting;
            bool defend=(east ? Ai && _escape==0 : _orders.Fire!=OpFire.Stop) && !Stopped && !withdraw;
            int room=away ? h.DoorFor(kit,true) : ramp.Room;
            decimal? gate=room>=0 ? ExitX(h,pose.X+pose.Velocity,east,room) : null;
            return new RangeIntelInput(movement,sensors,true,defend,gate,ramp.Open && room==ramp.Room,
                east && defend ? h.FieldObservers() : null);
        }

        private bool AutoScan(RangeIntelView view)
        {
            if(!Ai || Stopped || _escape>0 || !_enemy.CanScan) return false;
            if(view.Visual) return _enemy.ScannerOnline && (view.Survey?.Grade ?? 0)<3;
            if(view.MaxX is decimal edge && (decimal)_east-edge<=OperationHull.RadarRange && view.Age>3)
                return true;
            return Tick>=100 && Tick%48==4;
        }

        private void CompleteRecon()
        {
            Own.ReceivePatrol(Intel);
            _enemy.ReceivePatrol(_intel.East);
            if(Intel.Patrol is ScoutStatus.Lost or ScoutStatus.Returning ||
                Intel.Patrol==ScoutStatus.Ready && _search && !Own.Landing.Pending) _search=false;
            if(Intel.Signal==OpSignal.Emission && Intel.Age==0) Own.Note("op.pulseIntercept");
        }

        // A settled encounter includes the field recovery interval. Survivors
        // and damage carry across the report. Wrecks never recover for free.
        internal void RecoverPatrols()
        {
            Own.RecoverPatrol();
            _enemy.RecoverPatrol();
            Own.StowRadar();
            _enemy.StowRadar();
        }
    }
}
