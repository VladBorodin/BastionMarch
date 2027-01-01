using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationRun
    {
        // Changing the standing order neither advances time nor moves people.
        public bool SetAlarm(bool enabled)
        {
            if(!Player.Tactical || Stage!=OpStage.Battle || Battle.Active ||
                Battle.Settled || Player.Alarm==enabled) return false;
            Player.Alarm=enabled;
            Player.Note(enabled ? "crewAlarmOn" : "crewAlarmOff",-1,Player.Crew.AlarmReserve);
            Record(12,enabled ? 1 : 0);
            return true;
        }
    }

    public sealed partial class OperationHull
    {
        public bool Alarm { get; internal set; }
        public const int FoamCapacity=6;
        public int FoamAt(int room)=>At(room)?.Foam ?? 0;
        public bool FoamOnline(int room)=>room>=0 && room<Rooms.Count && Rooms[room].Role==OpRole.Suppression &&
            Rooms[room].Active && AllCircuits;
        public bool Spraying(int room)=>_foamTick!=null && room>=0 && room<_foamTick.Length &&
            Tick>0 && _foamTick[room]==Tick;
        private int[] _foamTick;
        private int[] _burningWatches;

        // Local deluge lines run behind the cladding. Each bank can discharge
        // once per phase, on its own deck, in a radius of two grid cells.
        private void SprayFoam()
        {
            if(_stock==null) return;
            foreach(var bank in Rooms)
            {
                if(bank.Role!=OpRole.Suppression || !FoamOnline(bank.Id) || FoamAt(bank.Id)==0) continue;
                OpRoom target=null;
                foreach(var room in Rooms)
                {
                    if(room.Y!=bank.Y || room.Hp<=0 || room.Fire<=0 || FuseAt(room.Id)>0 ||
                        room.X>bank.X+2 || room.X+room.Width<=bank.X-2) continue;
                    if(target==null || SprayRank(room)>SprayRank(target)) target=room;
                }
                if(target==null) continue;
                target.Fire=Math.Max(0,target.Fire-3);
                target.Heat=Math.Max(0,target.Heat-25);
                _foamTick ??= new int[Rooms.Count];
                _foamTick[target.Id]=Tick;
                _stock[bank.Id].Foam--;
                Note("crewFoam",target.Id,FoamAt(bank.Id));
            }
        }

        private int SprayRank(OpRoom room)=>(room.Id==Priority ? 40 : 0)+
            (room.Role==OpRole.Magazine && ShellsAt(room.Id)>0 ? 20 : room.Role==OpRole.Fuel ? 10 : 0)+room.Fire;

        // Let this watch's actual hose and crew actions determine containment.
        // Newly ignited neighbours cannot start another crossing this watch.
        private void SpreadUncontainedFire()
        {
            _burningWatches ??= new int[Rooms.Count];
            foreach(var source in Rooms)
            {
                if(source.Fire<4 || source.Hp<=0)
                {
                    _burningWatches[source.Id]=0;
                    continue;
                }
                if(++_burningWatches[source.Id]<2) continue;
                _burningWatches[source.Id]=0;
                foreach(var adjacent in Neighbors(source.Id,true))
                {
                    if(adjacent.Hp<=0 || adjacent.Fire>0) continue;
                    adjacent.Fire=3;
                    Note("spread",adjacent.Id,adjacent.Fire);
                    break;
                }
            }
        }
    }

    public sealed partial class OpTeam
    {
        public bool Responding { get; internal set; }
    }

    public sealed partial class OperationCrew
    {
        private readonly HashSet<int> _usedPumps=new();
        private readonly HashSet<int> _hoseRooms=new();
        public int AlarmReserve=>_hull.Tactical ? _teams.Count(CanRelieve) : 0;
        public int AlarmResponding=>_teams.Count(t=>t.Responding);

        // These are service details with no direct combat, fire control,
        // power, drive, sensor, medical, hoist or ammunition watch.
        private bool CanRelieve(OpTeam team)=>
            team.Role is OpRole.Workshop or OpRole.Engineers or OpRole.Fuel or OpRole.Assault &&
            !Away(team) && !team.Ordered && !team.InTransit && team.Ready>=2 && team.Carrying<0 && team.Morale>Panic &&
            !_hull.Lifts.Any(l=>l.Team==team.Number) && _hull.Rooms[team.Room].Fire==0 &&
            _hull.Rooms[team.Room].Smoke<7 && _hull.Rooms[team.Room].Hp>0;

        private void BeginResponse()
        {
            _usedPumps.Clear();
            _hoseRooms.Clear();
            foreach(var team in _teams)
                if(!_hull.Alarm || team.Ordered || team.Ready<2 || !team.InTransit && team.Carrying<0)
                    team.Responding=false;
        }

        private bool OnPumpDuty(OpTeam team)=>team.Role==OpRole.Pump && team.Room==team.Home &&
            Free(team) && !team.Ordered && team.Ready>=2 && team.Carrying<0 && PumpOnline(team);

        private IEnumerable<OpRoom> Fires(int priority)=>_hull.Rooms
            .Where(r=>r.Hp>0 && r.Fire>FireFloor(r))
            .OrderByDescending(r=>r.Id==priority)
            .ThenByDescending(r=>r.Role is OpRole.Magazine or OpRole.Fuel)
            .ThenByDescending(r=>r.Fire).ThenBy(Risk).ThenBy(r=>r.Id);

        private OpRoom HoseDestination(int from,int priority,HashSet<int> assigned)=>
            Fires(priority).FirstOrDefault(r=>!assigned.Contains(r.Id) && Route(from,r.Id,true)>=0);

        private void SupportFire(OpTeam team,int priority)
        {
            if(!PumpOnline(team)) return;
            var target=HoseDestination(team.Room,priority,_hoseRooms);
            if(target==null) return;
            _usedPumps.Add(team.Room);
            _hoseRooms.Add(target.Id);
            Fight(team,target,2);
        }

        // Dry query for the next watch. A running magazine line reserves the
        // pump before a hose. A second pump can protect a different room.
        private bool CoveredByHoses(int room)
        {
            int reserved=_hull.Rooms.Count(r=>r.Role==OpRole.Magazine && r.Hp>0 && _hull.FuseAt(r.Id)>0);
            var assigned=new HashSet<int>();
            foreach(var team in _teams)
            {
                if(team.Role!=OpRole.Pump || team.Room!=team.Home || team.Ready<2 ||
                    team.Carrying>=0 || team.Ordered || !_hull.Powered) continue;
                var pump=_hull.Rooms[team.Room];
                if(!pump.Active || pump.Fire>0) continue;
                if(reserved>0) { reserved--; continue; }
                var destination=HoseDestination(team.Room,_hull.Priority,assigned);
                if(destination==null) continue;
                if(destination.Id==room) return true;
                assigned.Add(destination.Id);
            }
            return false;
        }

        // Stop on the safe side of the final door. Crossing a dangerous
        // room to reach a second incident is never a valid short cut.
        private bool ApproachFire(OpTeam team,OpRoom fire)
        {
            int next=Route(team.Room,fire.Id,true);
            if(next==fire.Id) Fight(team,fire,team.Role==OpRole.Pump ? 2 : 1);
            else Move(team,next,fire.Id,OpDuty.Move);
            return true;
        }

        private OpTeam NearestResponder(int room,bool fire)
        {
            OpTeam best=null;
            int distance=int.MaxValue;
            foreach(var team in _teams)
                if(Free(team) && CanRelieve(team) && FirstStep(team.Room,room,fire,out int steps)>=0 && steps<distance)
                {
                    best=team;
                    distance=steps;
                }
            return best;
        }

        private void DispatchReserve()
        {
            // Reserve the closest available detail for each incident. The
            // actual dispatch still goes through the normal route, claim,
            // kit, medical and progress checks.
            if(_hull.Priority>=0 && _hull.Emergency is OpOrder.Seal or OpOrder.Repair &&
                Suitable(_hull.Rooms[_hull.Priority],_hull.Emergency))
            {
                var priority=NearestResponder(_hull.Priority,true);
                if(priority!=null) priority.Responding=Dispatch(priority,_hull.Emergency,_hull.Priority);
            }
            if(Severe>0)
                foreach(var patient in _people.Where(p=>p.Health==OpHealth.Severe && !p.Outside &&
                    !_claimed.Contains(p.Id)).OrderBy(p=>p.Room==_hull.Priority ? 0 : 1).ThenBy(p=>p.Deadline))
                {
                    var team=NearestResponder(patient.Room,false);
                    if(team==null) continue;
                    // Do not turn away a medic who can reach the casualty first.
                    FirstStep(team.Room,patient.Room,false,out int travel);
                    var medic=_teams.FirstOrDefault(t=>t.Role==OpRole.Hospital && Free(t) &&
                        FirstStep(t.Room,patient.Room,false,out int d)>=0 && d<=travel+1);
                    if(medic!=null && Rescue(medic,patient.Room)) continue;
                    team.Responding=Rescue(team,patient.Room);
                }
            foreach(var fire in Fires(_hull.Priority))
            {
                if(_details.Contains(fire.Id) || fire.Fire<=FireFloor(fire)) continue;
                var team=NearestResponder(fire.Id,true);
                if(team==null) continue;
                ClaimDetail(team,fire.Id);
                team.Responding=ApproachFire(team,fire);
            }
        }

        // Mechanics retain the first claim on their own spare kits.
        private void AssistRepairs()
        {
            foreach(var team in _teams)
            {
                if(!Free(team) || !CanRelieve(team) || team.Role is OpRole.Workshop or OpRole.Engineers) continue;
                if(_hull.Emergency is OpOrder.Seal or OpOrder.Repair or OpOrder.Rescue)
                    Dispatch(team,_hull.Emergency,_hull.Priority);
                if(Free(team) && _hull.Openings>0) Dispatch(team,OpOrder.Seal,-1);
                if(Free(team) && _hull.Kits>0) Dispatch(team,OpOrder.Repair,-1);
                team.Responding=!Free(team);
            }
        }
    }
}
