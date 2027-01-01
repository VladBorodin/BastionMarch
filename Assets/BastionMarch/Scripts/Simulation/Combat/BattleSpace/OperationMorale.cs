using System;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // A description of behaviour that can actually be seen. No morale
    // number, roster or private target coordinates cross the radio link.
    public enum OpBearing { Steady, Shaken, Panic, Leaving }
    public enum OpDecision { Fighting, Disabled, Routed, Scuttled }

    public sealed partial class OperationHull
    {
        internal int Resolve=-1;
        internal int MusterStrength;
    }

    public sealed partial class OperationEngagement
    {
        private int _discipline, _pressure, _lastSight=-100, _escape, _westFix, _eastFix, _fallBack;
        private OpBearing? _reported;
        private bool _marchReport;
        private bool _scuttled;
        private OpDecision _decision;

        // Withdrawal stops the exchange of fire. Teams already leaving a
        // fixed post finish evacuating while the last rounds are resolved.
        private bool EvacuationPending=>Outcome==OpOutcome.Retreat && _enemy.Stationary &&
            _escape>0 && !_scuttled && _enemy.Crew.Alive>0;

        public OpDecision Decision=>Outcome==OpOutcome.Retreat && _scuttled ? OpDecision.Scuttled :
            Outcome==OpOutcome.Suppressed ? _decision : OpDecision.Fighting;
        public OpBearing? VisibleBearing=>Own.Tactical && Ai && Intel.Visual ? Bearing : null;
        private OpBearing Bearing=>_escape>0 ? OpBearing.Leaving :
            _enemy.Resolve<23 ? OpBearing.Panic : _enemy.Resolve<51 ? OpBearing.Shaken : OpBearing.Steady;

        // A picket on the approach can classify the column by silhouette
        // before it arrives. Its report grants neither a firing solution nor
        // knowledge of stores, installed weapons, crew or current position.
        private void Muster(OpGarrison formation,ulong seed)
        {
            _discipline=(_enemy.Outpost ? formation==OpGarrison.Guard ? 76 : 49 :
                _enemy.Stationary ? 96 : 84)+(int)(seed%7)-3;
            if(_enemy.Resolve<0)
            {
                _enemy.MusterStrength=_enemy.Crew.Alive;
                _enemy.Resolve=_discipline;
            }
            if(!Ai) return;
            _marchReport=_enemy.Outpost && _enemy.RadioOnline && _enemy.Working(OpRole.Hangar) &&
                _enemy.Working(OpRole.Radar) && _enemy.CanLaunch(EngineerMission.BridgeLayer) &&
                Weather!=RangeWeather.Rain;
            if(_marchReport)
            {
                _pressure=Silhouette(Own.Width);
                _enemy.Resolve=Math.Min(_enemy.Resolve,Math.Max(6,_discipline-_pressure));
                if(_enemy.Resolve<=14 && _pressure>=40) BeginEscape();
            }
        }

        private int Silhouette(double width)
        {
            // Small and medium vehicles do not rout a garrison on sight.
            int size=width>=72 ? 3 : width>=52 ? 2 : 1;
            return _enemy.Outpost ? size switch { 3=>44,2=>22,_=>4 } :
                _enemy.Stationary ? Math.Max(0,size-2)*4 : (size-1)*8;
        }

        // Departure is accounted for by team, on the same watch as
        // other external deployments. Evacuees can no longer man or
        // suffer casualties inside the abandoned post.
        private void EvacuateWatch()
        {
            if(!_enemy.Stationary) return;
            int teams=(_enemy.Crew.Teams.Count*Math.Min(_escape,8)+7)/8;
            foreach(var team in _enemy.Crew.Teams.OrderBy(t=>t.Role is OpRole.Command or OpRole.Magazine)
                .ThenBy(t=>t.Number).Take(teams))
            {
                if(team.Alive==0 || team.Duty==OpDuty.Sortie) continue;
                team.Duty=OpDuty.Sortie;
                foreach(var person in team.People)
                    if(person.Alive) person.Outside=true;
            }
        }

        private void BeginEscape()
        {
            if(_escape>0) return;
            _escape=1;
            _enemy.Note("breakRanks");
        }

        // Called once after both observers have committed the same phase.
        private void AssessBattle(RangeIntelView east)
        {
            _westFix=Intel.Visual ? _westFix+1 : 0;
            _eastFix=east.Visual ? _eastFix+1 : 0;
            if(!Ai || Stopped && !EvacuationPending) return;
            if(_escape==0)
            {
                if(east.IdentifiedX is decimal x)
                {
                    _lastSight=Tick;
                    double separation=Math.Abs(_east-(double)x);
                    int size=Silhouette((double)(east.MaxX.Value-east.MinX.Value));
                    int proximity=(int)Math.Clamp((3650-separation)/95,0,31);
                    _pressure=size+proximity*size/34;
                }
                else if(Tick-_lastSight>OpField.ContactMemory && Tick%8==0)
                    _pressure=Math.Max(_marchReport ? 10 : 0,_pressure-1);

                int casualties=(_enemy.Crew.Dead+_enemy.Crew.Severe)*85/Math.Max(1,_enemy.MusterStrength);
                int shock=(100-_enemy.Integrity)*2+(100-_enemy.Protection)/3+
                    Math.Min(18,_enemy.Rooms.Count(r=>r.Fire>0)*4)+casualties;
                if(!_enemy.Working(OpRole.Command)) shock+=24;
                if(!_enemy.RadioOnline) shock+=9;
                if(_enemy.Fuse>0) shock+=18;
                int target=Math.Clamp(_discipline-_pressure-shock,0,100);
                if(_enemy.Resolve>target) _enemy.Resolve=Math.Max(target,_enemy.Resolve-2);
                else if(Tick%6==0 && _enemy.Resolve<target && _enemy.Working(OpRole.Command)) _enemy.Resolve++;
                // A mobile patrol falling back under sustained panic will
                // break off instead of reversing into the edge indefinitely.
                _fallBack=!_enemy.Stationary && Bearing==OpBearing.Panic ? _fallBack+1 : 0;
                if(_enemy.Resolve<=7 && (_pressure>=30 || shock>=42) || _fallBack>=42)
                    BeginEscape();
            }
            else
            {
                _escape++;
                EvacuateWatch();
                // The rear guard disables the generator and burns the
                // depot on departure. The fires use real room damage.
                if(_enemy.Stationary && !_scuttled && _escape>=9 && _enemy.Crew.Alive>0)
                {
                    _scuttled=true;
                    var plant=_enemy.Find(OpRole.Generator);
                    _enemy.Damage(plant,plant.Hp,5);
                    _enemy.Damage(_enemy.Find(OpRole.Magazine),30,4);
                }
            }

            var observed=VisibleBearing;
            if(observed.HasValue && observed!=_reported && (observed!=OpBearing.Steady || _reported.HasValue))
                Own.Note("bearing"+observed);
            _reported=observed;
        }

        private void ApplyDoctrine(ref OpCommand order,RangeIntelView view)
        {
            if(!Ai || Stopped) return;
            if(_escape>0)
            {
                order.Fire=OpFire.Stop;
                order.Course=_enemy.Stationary ? 0 : -1;
                return;
            }
            // Fire discipline, spacing and the decision to pursue depend
            // only on the latest report delivered to this command post.
            if(!view.Visual)
            {
                if(_enemy.Shells<8 && _enemy.Roof.Loaded<=2) order.Fire=OpFire.Visual;
                return;
            }
            double distance=Math.Abs(_east-(double)view.IdentifiedX.Value);
            if(_enemy.Stationary) order.Course=0;
            else if(Bearing==OpBearing.Panic) order.Course=-1;
            else if(Bearing==OpBearing.Shaken && distance<1400)
            {
                // A shaken gunner seeks stand-off, but never camps just
                // beyond the reach of the last usable battery.
                int reach=_enemy.Posts.Where(p=>!p.Artillery && p.Hp>0 &&
                    _enemy.InstallationReady(p.RoomId) && _enemy.Crew.CanWork(p.RoomId))
                    .Select(p=>p.Reach).DefaultIfEmpty(0).Max();
                bool indirect=_enemy.Roof.Hp>0 && _enemy.Crew.CanWork(_enemy.Roof.RoomId) &&
                    (_enemy.Roof.Loaded>0 || _enemy.Shells>0);
                double hold=indirect ? 920 : Math.Max(175,reach-100);
                order.Course=distance>hold+40 ? 1 : distance<hold-40 ? -1 : 0;
            }
            else if(distance>1800 && distance<3050 && _eastFix<13 && _enemy.Roof.Hp>0)
                order.Course=0;
            else order.Course=distance>610 ? 1 : 0;
        }

        private int TacticalDelay(OpMount post,OpPose pose,int interval)
        {
            if(!pose.Hull.Tactical) return interval;
            int baseDelay=post.Artillery ? interval*3 : post.Light ? interval+2 :
                post.Weapon==RangeWeapon.ContinuousLaser ? interval : interval*2;
            if(!pose.East || !Ai) return baseDelay;
            return Bearing switch
            {
                OpBearing.Panic=>baseDelay*2+3,
                OpBearing.Shaken=>baseDelay+2,
                _=>baseDelay
            };
        }

        private void ResolveTacticalOutcome(bool disarmed)
        {
            bool destroyed=_enemy.Crew.Alive==0 || _enemy.Integrity<=35;
            bool disabled=_enemy.Destroyed(OpRole.Command) && _enemy.Destroyed(OpRole.Generator) ||
                disarmed || _enemy.Integrity<=58;
            _suppression=disabled ? _suppression+1 : 0;
            if(destroyed || _suppression>=12 && _escape==0)
                _decision=OpDecision.Disabled;
            else if(_escape>=(_enemy.Stationary ? 10 : 16))
                _decision=_scuttled ? OpDecision.Scuttled : OpDecision.Routed;
            else if(_withdrawal>=WithdrawalPhases)
            {
                Outcome=OpOutcome.Retreat;
                Own.Note("retreat");
                return;
            }
            else return;
            Outcome=OpOutcome.Suppressed;
            Own.Note("result"+_decision);
        }
    }
}
