using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationRun
    {
        private readonly OpBlueprint _original;
        public static OperationRun Front(OpBlueprint design,int seed=71)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            return new OperationRun(design.Frame,seed,true,true,design);
        }

        public bool CanRefit => Player.DetailedMounts && Place==OpPlace.Home && Stage==OpStage.Map;

        // Only the garrison owns a complete replacement hull. A failed
        // validation must not change the active crew, campaign or replay.
        public bool Refit(OpBlueprint design)=>Refit(design,false);

        // A legacy replay may already contain refits. Only an explicit yard
        // confirmation under the new rules records a change of doctrine.
        public bool RefitTactical(OpBlueprint design)=>Refit(design,!Player.Tactical);

        private bool Refit(OpBlueprint design,bool mobilize)
        {
            if(!CanRefit || design==null || design.Frame!=Player.Frame ||
                !mobilize && OperationDrawing.Same(Player.Design,design)) return false;
            if(!(mobilize || Player.Tactical ? design.TacticalReview() : design.Review()).Valid) return false;
            var next=mobilize || Player.Tactical ? design.BuildTactical() : design.Build();
            next.Tick=Player.Tick;
            next.FieldOps=Player.FieldOps;
            next.Crew.TransferFrom(Player.Crew);
            if(Player.Tactical) next.RefitPatrol(Player);
            next.ArchiveLog(Player);
            Player=next;
            if(mobilize)
            {
                _mobilized=true;
                StartTactics();
            }
            _history.Add((mobilize ? "14," : "10,")+OperationDrawing.Write(design));
            return true;
        }
    }

    public sealed partial class OperationHull
    {
        internal OpRole? RoleAt(int id)=>id>=0 && id<Rooms.Count ? Rooms[id].Role : null;

        internal void ArchiveLog(OperationHull from)
        {
            foreach(var e in from.Events)
                _events.Add(e.Archived ? e : new OpEvent(e.Tick,e.Code,-1,e.Value,e.Team,true,from.RoleAt(e.RoomId)));
            Note("op.yardRebuilt");
        }
    }

    public sealed partial class OpPerson
    {
        // Unassigned sailors remain in the register for later refits. They
        // have neither a room nor a team and cannot fight or take casualties.
        public bool InReserve => Team==0 && Alive;
        internal OpPerson(OpPerson previous,OpTeam team,OperationHull from)
        {
            Id=previous.Id;
            Name=previous.Name;
            NameEn=previous.NameEn;
            Team=previous.Alive ? team?.Number ?? 0 : previous.Team;
            Joined=previous.Joined;
            From=Room=previous.Alive ? team?.Home ?? -1 : -1;
            Health=previous.Health;
            Sorties=previous.Sorties;
            Merits=previous.Merits;
            Wounds=previous.Wounds;
            Saved=previous.Saved;
            DeathTick=previous.DeathTick;
            DeathSortie=previous.DeathSortie;
            foreach(var e in previous.History)
                _history.Add(e.PreviousRoom.HasValue ? e : new OpServiceEntry(e.Service,e.Sortie,e.Tick,
                    -1,e.Merits,e.OtherPerson,from.RoleAt(e.Room)));
            History=_history.AsReadOnly();
        }
    }

    public sealed partial class OpTeam
    {
        internal void ClearIntake() => _people.Clear();
    }

    public sealed partial class OperationCrew
    {
        private int _reserveCount;
        public int InReserve=>_reserveCount;
        internal void TransferFrom(OperationCrew previous)
        {
            _people.Clear();
            _lastTick=_hull.Tick;
            Sorties=previous.Sorties;
            Rescued=previous.Rescued;
            var roles=previous._teams.GroupBy(t=>t.Role).ToDictionary(g=>g.Key,g=>new Queue<OpTeam>(g));
            var postings=new Dictionary<int,OpTeam>();
            var seats=new Dictionary<OpTeam,int>();
            foreach(var team in _teams)
            {
                team.ClearIntake();
                int left=team.Capacity;
                if(roles.TryGetValue(team.Role,out var candidates) && candidates.Count>0)
                {
                    var from=candidates.Dequeue();
                    team.Sorties=from.Sorties;
                    team.Legendary=from.Legendary;
                    foreach(var member in from.People)
                    {
                        if(member.Alive && left==0) continue;
                        postings[member.Id]=team;
                        if(member.Alive) left--;
                    }
                }
                seats[team]=left;
            }

            // Fill other vacancies from demobilised posts before recruiting.
            var free=new Queue<OpPerson>(previous.People.Where(m=>m.Alive && !postings.ContainsKey(m.Id)));
            foreach(var team in _teams)
                for(int i=0;i<seats[team] && free.Count>0;i++) postings.Add(free.Dequeue().Id,team);
            _reserveCount=free.Count;
            foreach(var member in previous.People)
            {
                postings.TryGetValue(member.Id,out var team);
                var clone=new OpPerson(member,team,previous._hull);
                _people.Add(clone);
                team?.Enlist(clone);
            }
            foreach(var fallen in previous.Memorial) _memorial.Add(Person(fallen.Id));
            foreach(var team in _teams) Replenish(team);
        }
    }
}
