using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One roster for one persistent hull. Only the operation may
    /// admit a phase, dispatch a team or credit a committed combat action.</summary>
    public sealed partial class OperationCrew
    {
        private readonly OperationHull _hull;
        private readonly List<OpPerson> _people=new();
        private readonly List<OpPerson> _memorial=new();
        private readonly List<OpTeam> _teams=new();
        private readonly Dictionary<int,OpTeam> _posts=new();
        private readonly HashSet<int> _busy=new();
        private readonly HashSet<int> _claimed=new();
        private int _lastTick;
        private bool _deployed;
        public IReadOnlyList<OpTeam> Teams { get; }
        public IReadOnlyList<OpPerson> People { get; }
        public IReadOnlyList<OpPerson> Memorial { get; }
        public int Alive => _people.Count-_memorial.Count-_reserveCount;
        public int Dead => _memorial.Count;
        public int Vacancies => _teams.Sum(t=>t.Capacity-t.Alive);
        public int Wounded => _people.Count(p=>p.Alive && p.Health!=OpHealth.Fit);
        public int Severe => _people.Count(p=>p.Health==OpHealth.Severe);
        public int Sorties { get; private set; }
        public int Rescued { get; private set; }
        public OpPerson Person(int id) => id>0 && id<=_people.Count ? _people[id-1] : null;
        public OpTeam Team(int number) => _teams.Find(t=>t.Number==number);

        internal OperationCrew(OperationHull hull)
        {
            _hull=hull ?? throw new ArgumentNullException(nameof(hull));
            Teams=_teams.AsReadOnly();
            People=_people.AsReadOnly();
            Memorial=_memorial.AsReadOnly();
            _lastTick=hull.Tick;
            int extra=20;
            foreach (var room in hull.Rooms)
            {
                if (room.Role is OpRole.Hull or OpRole.Quarters or OpRole.Suppression) continue;
                if (hull.Design!=null && room.Role==OpRole.Shaft && room.Y>0) continue;
                int number=room.Role switch
                {
                    OpRole.Turret when hull.Design!=null && room.Key!='T'=>extra++,
                    OpRole.Gun when hull.Design!=null && room.Key!='N'=>extra++,
                    OpRole.Command=>1, OpRole.Helm=>2, OpRole.Generator=>3,
                    OpRole.Engine=>4+_teams.Count(t=>t.Role==OpRole.Engine),
                    OpRole.Radio=>7, OpRole.Magazine=>8, OpRole.Turret=>9,
                    OpRole.Hospital=>10, OpRole.Workshop=>11, OpRole.Gun=>12,
                    OpRole.Pump=>13, OpRole.Battery=>14, OpRole.Vent=>15,
                    OpRole.Radar=>16, OpRole.Hangar=>17, OpRole.Fuel=>18, OpRole.Shaft=>19,
                    _=>extra++
                };
                if (Team(number)!=null || room.Role==OpRole.Engine && number>6) number=extra++;
                var team=new OpTeam(number,room);
                _teams.Add(team);
                _posts.Add(room.Id,team);
            }
            _teams.Sort((a,b)=>a.Number.CompareTo(b.Number));
            foreach (var team in _teams) Replenish(team);
        }

        private void Replenish(OpTeam team)
        {
            while (team.Alive<team.Capacity)
            {
                var reserve=new OpPerson(_people.Count+1,team,_hull.Tick,Sorties,_hull.Frame);
                _people.Add(reserve);
                team.Enlist(reserve);
            }
        }

        internal void Deploy()
        {
            if (_deployed) return;
            _deployed=true;
            Sorties++;
            foreach (var team in _teams)
            {
                if (team.Alive==0) continue;
                team.Sorties++;
                foreach (var person in team.People)
                {
                    if (!person.Alive) continue;
                    person.Sorties++;
                    person.Record(OpService.Departed,Sorties,_hull.Tick);
                }
            }
        }

        // Off-watch rest needs one berth per two people. A march is not a
        // combat phase: no work, ammunition feed or wound clock advances.
        internal void RestOnMarch()
        {
            if (_hull.Design==null) return;
            int watch=(Alive+1)/2;
            if (watch<=_hull.Beds) return;
            int penalty=(20*(watch-_hull.Beds)+watch-1)/watch;
            foreach (var team in _teams)
                if (team.Alive>0 && team.Morale>40) team.Morale=Math.Max(40,team.Morale-penalty);
        }

        internal void Home()
        {
            if (!_deployed) return;
            _deployed=false;
            _pumpTick=_coolTick=-1;
            foreach (var team in _teams)
            {
                foreach (var person in team.People)
                {
                    if (!person.Alive) continue;
                    person.Record(OpService.Returned,Sorties,_hull.Tick);
                    person.Health=OpHealth.Fit;
                    person.Deadline=-1;
                    person.Exposure=0;
                    person.From=person.Room=team.Home;
                }
                Replenish(team);
                team.Room=team.From=team.Home;
                team.Carrying=team.Target=team.Patient=-1;
                team.HasKit=false;
                team.Order=OpOrder.Auto;
                team.Priority=-1;
                team.Progress=0;
                team.LastWork=team.CreditTick=-1;
                team.LastScar=null;
                team.Duty=OpDuty.Watch;
                team.ClearTransit();
                team.Responding=false;
                team.Morale=100;
            }
        }

        // Posting a relief order cannot grant a free watch or an instant move.
        public bool CanWork(int roomId) => _posts.TryGetValue(roomId,out var team) &&
            _hull.Rooms[roomId].Active && team.Room==roomId && team.Ready>=2 &&
            !team.Ordered && team.Morale>Panic && team.Duty==OpDuty.Watch && team.Carrying<0;

        public bool CanAssign(int number,OpOrder order,int roomId=-1)
        {
            var team=Team(number);
            if (team==null || _hull.Tactical && (Away(team) || _hull.Lifts.Any(l=>l.Team==number)) ||
                roomId< -1 || roomId>=_hull.Rooms.Count ||
                order<OpOrder.Auto || order>OpOrder.Repair ||
                team.Order==order && team.Priority==roomId) return false;
            if (order==OpOrder.Auto) return roomId==-1;
            if (team.Ready<2 || team.Carrying>=0) return false;
            return roomId<0 || Suitable(_hull.Rooms[roomId],order);
        }

        internal bool Assign(int number,OpOrder order,int roomId=-1)
        {
            if (!CanAssign(number,order,roomId)) return false;
            var team=Team(number);
            team.Order=order;
            team.Priority=roomId;
            return true;
        }

        internal void Credit(int roomId,int amount=1)
        {
            if (amount<=0 || !_deployed || !CanWork(roomId)) return;
            var team=_posts[roomId];
            if (team.CreditTick==_hull.Tick) return;
            team.CreditTick=_hull.Tick;
            Award(team,OpService.Combat,amount);
        }

        private OpPerson Award(OpTeam team,OpService work,int amount,OpPerson patient=null)
        {
            // Rotate recognition among the actual contributors. A person in
            // another room, on a stretcher or on the memorial cannot earn it.
            var member=team.People.Where(p=>p.Ready && p.Room==team.Room)
                .OrderBy(p=>p.Merits).ThenBy(p=>p.Id).FirstOrDefault();
            if (member==null) return null;
            member.Record(work,Sorties,_hull.Tick,amount,patient?.Id ?? -1);
            if (work==OpService.Rescue) member.Saved++;
            team.Morale=Math.Min(100,team.Morale+3);
            if (!team.Legendary && team.Merits>=12 && team.People.Count(p=>p.Merits>0)>=2 &&
                (team.Sorties>=2 || team.Merits>=24))
            {
                team.Legendary=true;
                _hull.Note("crewLegend",team.Room,team.Merits,team.Number);
            }
            return member;
        }

        // Once the last round has landed and urgent aid is complete,
        // personal combat orders expire. A driver still has to walk back
        // through a usable passage. Destroyed rooms cannot delay the report.
        internal bool RecallWatch()
        {
            bool returning=false;
            foreach(var team in _teams)
            {
                team.Order=OpOrder.Auto;
                team.Priority=-1;
                if(team.Role is not (OpRole.Engine or OpRole.Helm or OpRole.Command or OpRole.Generator)
                    || team.Ready<2 || !_hull.Rooms[team.Home].Active || CanWork(team.Home)) continue;
                if(team.Carrying>=0)
                {
                    var ward=Ward(team.Room);
                    if(!ward.Active || Route(team.Room,ward.Id)<0) continue;
                }
                else if(Route(team.Room,team.Home)<0 && !_hull.Rooms.Any(r=>r.Smoke>=7)) continue;
                returning=true;
            }
            return returning;
        }

        private const int Panic=25;

        internal void Advance()
        {
            if (_hull.Tick<=_lastTick) return;
            _lastTick=_hull.Tick;
            if (!_deployed) Deploy();
            _busy.Clear();
            _claimed.Clear();
            _details.Clear();
            if (_hull.Tactical) BeginResponse();
            foreach (var person in _people)
                if (person.Alive && person.Room>=0) person.From=person.Room;
            foreach (var team in _teams)
            {
                team.From=team.Room;
                team.Target=-1;
                if (_hull.Tactical && Away(team)) Occupy(team,OpDuty.Sortie);
                else team.Duty=OpDuty.Watch;
            }

            Exposure();
            foreach (var team in _teams)
            {
                if (team.Ready>=2 || _hull.Tactical && Away(team)) continue;
                if (team.HasKit && team.Alive==0)
                {
                    team.HasKit=false;
                    _hull.Kits--;
                }
                team.Carrying=team.Patient=-1;
                Occupy(team,team.Alive==0 ? OpDuty.Lost : OpDuty.Blocked);
            }
            if (_hull.Tactical) ResumeTransit();
            // A loaded stretcher always has precedence. An explicit assignment
            // then precedes the ship-wide policy and automatic watches.
            foreach (var team in _teams)
                if (team.Carrying>=0 && Free(team)) Transport(team);
            foreach (var team in _teams)
                if (team.Ordered && Free(team)) Dispatch(team,team.Order,team.Priority);
            foreach(var lift in _hull.Lifts) lift.Step();
            CoolMagazine();
            LeaveMagazine();
            ProtectRooms();
            if (_hull.Alarm) DispatchReserve();
            DispatchServices();
            if (_hull.Alarm) AssistRepairs();
            foreach (var team in _teams)
            {
                if (Free(team)) StandBy(team);
                if (team.Duty is not (OpDuty.Aid or OpDuty.Seal or OpDuty.Repair)) team.Progress=0;
            }
            if (_hull.Tactical) ResolveTraffic();
            // Aid on the last admissible watch still saves the casualty.
            foreach (var person in _people)
                if (person.Room>=0 && person.Health==OpHealth.Severe && person.Deadline<=_hull.Tick) Die(person,true);
        }

        private bool Free(OpTeam team) => team!=null && !_busy.Contains(team.Number);

        private void Occupy(OpTeam team,OpDuty duty,int target=-1)
        {
            team.Duty=duty;
            team.Target=target;
            _busy.Add(team.Number);
        }
    }
}
