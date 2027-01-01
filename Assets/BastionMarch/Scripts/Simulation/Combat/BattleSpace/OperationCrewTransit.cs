using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OpTeam
    {
        public int TransitTo { get; internal set; }=-1;
        public int TransitStep { get; internal set; }
        public int TransitLength { get; internal set; }
        public CargoShaftSide? LadderSide { get; internal set; }
        public int QueuePosition { get; internal set; }
        public bool InTransit=>TransitStep>0 && TransitStep<TransitLength;
        internal int QueuedAt=-1, WaitingFor=-1, TransitGoal;
        internal OpDuty TransitDuty;
        // May differ from TransitGoal while fetching a kit at a workshop.
        internal int DetailTarget=-1;

        internal void ClearTransit()
        {
            TransitStep=TransitLength=QueuePosition=0;
            TransitTo=QueuedAt=WaitingFor=-1;
            LadderSide=null;
        }
    }

    public sealed partial class OpLift
    {
        // Freight orders own the car first. Between such jobs the same car
        // shuttles one detail, with its kit or one occupied stretcher.
        public int PriorityTeam { get; private set; }
        public int ShuttleTeam { get; private set; }
        public int ShuttlePatient { get; private set; }=-1;
        public bool Calling { get; private set; }
        private bool _canShuttle;

        internal bool Queued(OpTeam team)=>team.QueuePosition>0 && _hull.Rooms[team.Room].X==X;
        public int QueuedCount=>_hull.Crew.Teams.Count(Queued);
        public int NextPriority=>_hull.Crew.Teams.Where(Queued).Select(t=>t.Number)
            .Where(n=>n>PriorityTeam).DefaultIfEmpty(0).Min();

        internal bool Prioritize(int number)
        {
            if(Stage!=OpLiftStage.Idle || number==PriorityTeam || number!=0 &&
                (!Operable || _hull.Crew.Team(number) is not { } team || !Queued(team))) return false;
            PriorityTeam=number;
            return true;
        }

        private void BeginTransfer()
        {
            _canShuttle=Stage==OpLiftStage.Idle && !_hull.ReservesLift(_stops[0]);
            if(_hull.ReservesLift(_stops[0]) && Deck>0 && Operable) Deck--;
            if(!_canShuttle) ClearTransfer();
        }

        private void ClearTransfer()
        {
            PriorityTeam=ShuttleTeam=0;
            ShuttlePatient=-1;
            Calling=false;
        }

        internal bool Transfer(OpTeam team,int next)
        {
            if(!_canShuttle || !Operable) return false;
            _canShuttle=false;
            int deck=_hull.Rooms[team.Room].Y;
            Calling=Deck!=deck;
            ShuttleTeam=team.Number;
            ShuttlePatient=Calling ? -1 : team.Carrying;
            Deck+=Math.Sign((Calling ? deck : _hull.Rooms[next].Y)-Deck);
            if(PriorityTeam!=team.Number || !Calling &&
                _hull.Rooms[team.Target].Y==Deck) PriorityTeam=0;
            return true;
        }

        internal void Park()
        {
            if(!_canShuttle) return;
            ClearTransfer();
            if(Deck>0 && Operable) Deck--;
        }
    }

    public sealed partial class OperationRun
    {
        public bool PrioritizeLift(int index,int team)
        {
            if(!Player.Tactical || Stage!=OpStage.Battle || Battle.Active || Battle.Settled ||
                index<0 || index>=Player.Lifts.Count || !Player.Lifts[index].Prioritize(team)) return false;
            Record(16,index,team);
            return true;
        }
    }

    public sealed partial class OperationCrew
    {
        private readonly struct Crossing
        {
            internal readonly OpTeam Team;
            internal readonly int Next, Goal;
            internal readonly OpDuty Duty;
            internal readonly OpLift Lift;

            internal Crossing(OpTeam team,int next,int goal,OpDuty duty,OpLift lift)
            {
                Team=team;
                Next=next;
                Goal=goal;
                Duty=duty;
                Lift=lift;
            }

            internal bool Requested=>Lift?.PriorityTeam==Team.Number;
            internal bool Continuing=>Lift?.ShuttleTeam==Team.Number;
            internal int Priority=>Requested ? 0 : Team.Ordered ? 1 :
                Team.Carrying>=0 ? 2 : Duty==OpDuty.Evacuate ? 3 : Team.Responding ? 4 : 5;
        }

        // Two separate ducts on a constructed shaft. Use the same physical
        // section in either direction. A fixed installation with ordinary
        // inter-deck hatches has a single ladder per hatch.
        private readonly HashSet<(int low,int high,CargoShaftSide side)> _lanes=new();
        private readonly List<Crossing> _crossings=new();

        private bool ReserveLane(int from,int to,CargoShaftSide side)=>
            _lanes.Add((Math.Min(from,to),Math.Max(from,to),side));

        private bool RequestCrossing(OpTeam team,int next,int goal,OpDuty duty)
        {
            var a=_hull.Rooms[team.Room];
            var b=_hull.Rooms[next];
            if(a.Y==b.Y)
            {
                // Three metres per cell. A loaded detail walks one cell,
                // others up to one and a half in a watch. A broad workshop
                // can take longer to cross than an ordinary compartment.
                int pace=team.Carrying>=0 || team.HasKit ? 2 : 3;
                int duration=(a.Width+b.Width+pace-1)/pace;
                if(duration<=1 || next==team.Room) return false;
                StartTransit(team,next,goal,duty,duration,null);
            }
            else
            {
                var lift=_hull.Lifts.FirstOrDefault(l=>l.X==a.X);
                if(team.WaitingFor!=next) team.QueuedAt=_hull.Tick;
                team.WaitingFor=next;
                _crossings.Add(new Crossing(team,next,goal,duty,lift));
                Occupy(team,duty,goal);
            }
            return true;
        }

        private void StartTransit(OpTeam team,int next,int goal,OpDuty duty,int phases,CargoShaftSide? side)
        {
            team.ClearTransit();
            team.LadderSide=side;
            team.TransitTo=next;
            team.TransitLength=phases;
            team.TransitStep=1;
            team.TransitDuty=duty;
            team.TransitGoal=goal;
            Occupy(team,duty,goal);
        }

        private void Arrive(OpTeam team,int next,int goal,OpDuty duty)
        {
            Move(team,next,goal,duty,true);
            if(team.Carrying<0) return;
            var patient=Person(team.Carrying);
            patient.Room=team.Room;
            if(team.Room==goal && _hull.Rooms[goal].Role==OpRole.Hospital)
                _hull.Note("crewEvac",goal,patient.Id,team.Number);
        }

        // A detail already on a ladder has to finish this section first.
        // The committed address remains the origin until the last watch.
        private void ResumeTransit()
        {
            _lanes.Clear();
            _crossings.Clear();
            foreach(var team in _teams)
            {
                if(!team.InTransit)
                {
                    team.DetailTarget=-1;
                    if(team.QueuePosition==0) team.ClearTransit();
                    continue;
                }
                int next=team.TransitTo;
                var room=_hull.Rooms[next];
                if(!Free(team) || room.Fire>=4 || room.Smoke>=7 || room.Hp<=0 ||
                    !_hull.Neighbors(team.Room).Any(n=>n.Id==next) ||
                    team.TransitDuty==OpDuty.Carry && team.Carrying<0)
                {
                    if(Free(team)) Occupy(team,OpDuty.Blocked,team.TransitGoal);
                    team.ClearTransit();
                    continue;
                }
                if(team.LadderSide.HasValue) ReserveLane(team.Room,next,team.LadderSide.Value);
                if(team.Carrying>=0) _claimed.Add(team.Carrying);
                // Dispatch will skip this busy team for the entire watch,
                // including arrival. Keep its job off the automatic queue.
                if(team.DetailTarget>=0) _details.Add(team.DetailTarget);
                team.TransitStep++;
                if(team.TransitStep==team.TransitLength) Arrive(team,next,team.TransitGoal,team.TransitDuty);
                else Occupy(team,team.TransitDuty,team.TransitGoal);
            }
        }

        private static int CompareCrossings(Crossing a,Crossing b)
        {
            int result=a.Priority.CompareTo(b.Priority);
            if(result==0) result=b.Continuing.CompareTo(a.Continuing);
            if(result==0) result=a.Team.QueuedAt.CompareTo(b.Team.QueuedAt);
            return result!=0 ? result : a.Team.Number.CompareTo(b.Team.Number);
        }

        private void ResolveTraffic()
        {
            foreach(var team in _teams)
                if(team.QueuePosition>0 && !_crossings.Exists(c=>c.Team==team)) team.ClearTransit();
            _crossings.Sort(CompareCrossings);
            foreach(var crossing in _crossings)
            {
                var team=crossing.Team;
                var lift=crossing.Lift;
                var from=_hull.Rooms[team.Room];
                var to=_hull.Rooms[crossing.Next];
                var preferred=lift==null || from.Y<to.Y ? CargoShaftSide.Left : CargoShaftSide.Right;
                var second=preferred==CargoShaftSide.Left ? CargoShaftSide.Right : CargoShaftSide.Left;
                bool call=lift!=null && (crossing.Requested || crossing.Continuing || team.Ordered ||
                    team.Carrying>=0 || lift.Deck==from.Y || team.QueuePosition>0);
                if(call && lift.Transfer(team,to.Id))
                {
                    if(!lift.Calling)
                    {
                        team.ClearTransit();
                        Arrive(team,to.Id,crossing.Goal,crossing.Duty);
                        continue;
                    }
                }
                else if(ReserveLane(from.Id,to.Id,preferred))
                {
                    StartTransit(team,to.Id,crossing.Goal,crossing.Duty,2,preferred);
                    continue;
                }
                else if(lift!=null && ReserveLane(from.Id,to.Id,second))
                {
                    StartTransit(team,to.Id,crossing.Goal,crossing.Duty,2,second);
                    continue;
                }
                team.QueuePosition=1;
                foreach(var other in _crossings)
                {
                    if(other.Team==team) break;
                    if(other.Lift==lift && other.Team.QueuePosition>0) team.QueuePosition++;
                }
            }
            foreach(var lift in _hull.Lifts) lift.Park();
        }
    }
}
