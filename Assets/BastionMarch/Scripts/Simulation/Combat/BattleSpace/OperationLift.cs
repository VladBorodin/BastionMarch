using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum OpFreight { Recall, Tripod, Assault }
    public enum OpLiftStage { Idle, Collect, Transit, Opening, Outside, Returning }

    // One vertical module owns one car. The deck rooms remain addresses for
    // side doors, local damage and walking paths, never independent lifts.
    public sealed partial class OpLift
    {
        private readonly OperationHull _hull;
        private readonly int[] _stops;
        private OpTeam _passengers;
        private int _source=-1;
        private int _last=-1;
        public int X { get; }
        public IReadOnlyList<int> Stops { get; }
        public int Deck { get; private set; }
        public int PreviousDeck { get; private set; }
        public int TripodCell { get; }
        public bool Stalled { get; private set; }
        public int Team => _passengers?.Number ?? 0;
        public OpFreight Load { get; private set; }
        public OpLiftStage Stage { get; private set; }
        public bool OnGround => Stage==OpLiftStage.Outside;
        public bool RoofOpen => Stage==OpLiftStage.Opening && Load==OpFreight.Tripod;
        public bool KeelOpen => OnGround || Stage==OpLiftStage.Opening && Load==OpFreight.Assault;
        public bool Operable => _hull.AllCircuits && _hull.Crew.CanWork(_stops[0]) &&
            Array.TrueForAll(_stops,id=>_hull.Rooms[id].Active && _hull.Rooms[id].Smoke<7);

        internal OpLift(OperationHull hull,OpRoom bottom)
        {
            _hull=hull;
            X=bottom.X;
            _stops=hull.Rooms.Where(r=>r.Role==OpRole.Shaft && r.X==X).OrderBy(r=>r.Y).Select(r=>r.Id).ToArray();
            Stops=Array.AsReadOnly(_stops);
            // An unoccupied flat plate alongside the hatch. No turret socket
            // and no permanent post is created by deployment.
            TripodCell=-1;
            foreach(int side in new[]{1,-1})
            {
                int cell=X+side;
                if(hull.Rooms.Any(r=>r.Y==hull.Decks-1 && r.X<=cell && cell<r.X+r.Width && r.Key=='X'))
                { TripodCell=cell; break; }
            }
        }

        internal bool CanSend(OpFreight job,out int source,out OpTeam team)
        {
            team=null;
            source=-1;
            if(job==OpFreight.Recall) return !_recall && Stage!=OpLiftStage.Idle && Stage!=OpLiftStage.Returning;
            if(Stage!=OpLiftStage.Idle || !Operable || _hull.ReservesLift(_stops[0])) return false;
            if(job==OpFreight.Tripod)
            {
                if(TripodCell<0 || _hull.Tripod!=null || _hull.Lifts.Any(l=>l.Load==OpFreight.Tripod)) return false;
                foreach(var room in _hull.Rooms)
                    if(room.Role==OpRole.Magazine && room.Active && _hull.BeltsAt(room.Id)>=RangeArmament.Burst &&
                        _hull.Crew.CanWork(room.Id) && ClearDeck(room.Id,_stops[room.Y]))
                    { source=room.Id; return true; }
            }
            if(job==OpFreight.Assault)
            {
                foreach(var t in _hull.Crew.Teams)
                    if(t.Role==OpRole.Assault && !t.Ordered && t.Carrying<0 && t.Ready>=2 &&
                        (!_hull.Tactical || !_hull.Crew.Away(t) && !t.InTransit) &&
                        !_hull.Lifts.Any(l=>l.Team==t.Number) && ClearDeck(t.Room,_stops[_hull.Rooms[t.Room].Y]))
                    { source=t.Room; team=t; return true; }
            }
            return false;
        }

        private bool ClearDeck(int at,int goal)
        {
            while(at!=goal)
            {
                var r=_hull.Rooms[at];
                int direction=Math.Sign(X-r.X);
                var neighbor=_hull.Neighbors(at).FirstOrDefault(n=>n.Y==r.Y && Math.Sign(n.X-r.X)==direction);
                if(neighbor==null || !neighbor.Active || neighbor.Smoke>=7) return false;
                at=neighbor.Id;
            }
            return true;
        }

        public bool CanSend(OpFreight job)=>CanSend(job,out _,out _);

        internal bool Order(OpFreight job)
        {
            if(!CanSend(job,out int room,out var team)) return false;
            if(job==OpFreight.Recall)
            {
                if(OnGround) _recall=true;
                else Release();
                return true;
            }
            ClearTransfer();
            Stage=OpLiftStage.Collect;
            Load=job;
            _source=room;
            _passengers=team;
            return true;
        }

        private bool _recall;
        private void Release()
        {
            if(_passengers!=null)
                foreach(var person in _passengers.People) person.Outside=false;
            _recall=Stalled=false;
            Load=OpFreight.Recall;
            _passengers=null;
            Stage=Deck==0 ? OpLiftStage.Idle : OpLiftStage.Returning;
        }

        internal void Stow()
        {
            Deck=PreviousDeck=0;
            ClearTransfer();
            Release();
        }

        internal void Step()
        {
            if(_last==_hull.Tick) return;
            _last=_hull.Tick;
            PreviousDeck=Deck;
            if(_hull.Tactical) BeginTransfer();
            if(Stage==OpLiftStage.Idle) return;
            var crew=_hull.Crew;
            if(_passengers!=null && (_recall || !crew.AvailableForLift(_passengers) ||
                _hull.BoardBeforeMoving))
            {
                if(OnGround) _hull.Note("op.liftBack",_stops[0]);
                Release();
                return;
            }
            if(OnGround)
            {
                crew.Ride(_passengers,_stops[0]);
                return;
            }
            bool waiting=!Operable;
            if(Stage==OpLiftStage.Collect && Load==OpFreight.Tripod &&
                (!_hull.Rooms[_source].Active || _hull.BeltsAt(_source)<RangeArmament.Burst ||
                 !crew.CanWork(_source) || !ClearDeck(_source,_stops[_hull.Rooms[_source].Y])))
            { _hull.Note("op.liftAbort",_stops[Deck]); Release(); return; }
            if(waiting && !Stalled) _hull.Note("op.liftStopped",_stops[Deck]);
            Stalled=waiting;
            if(Stalled)
            {
                if(_passengers!=null) crew.Ride(_passengers,_passengers.Room);
                return;
            }
            switch(Stage)
            {
                case OpLiftStage.Collect:
                    int level=_hull.Rooms[_source].Y;
                    Deck+=Math.Sign(level-Deck);
                    if(_passengers!=null)
                    {
                        if(!ClearDeck(_passengers.Room,_stops[level]))
                        { _hull.Note("op.liftAbort",_stops[Deck]); Release(); return; }
                        crew.Ride(_passengers,_stops[level]);
                        if(_passengers.Room!=_stops[level]) return;
                    }
                    if(Deck!=level) return;
                    Stage=OpLiftStage.Transit;
                    break;
                case OpLiftStage.Transit:
                    int goal=Load==OpFreight.Tripod ? _stops.Length-1 : 0;
                    Deck+=Math.Sign(goal-Deck);
                    if(_passengers!=null) crew.Ride(_passengers,_stops[Deck]);
                    if(Deck==goal && (Load!=OpFreight.Assault || !_hull.FieldOps || _hull.Landing.Halted))
                        Stage=OpLiftStage.Opening;
                    break;
                case OpLiftStage.Opening:
                    if(_passengers!=null)
                    {
                        crew.Ride(_passengers,_stops[0]);
                        foreach(var p in _passengers.People)
                            if(p.Ready && p.Room==_stops[0]) p.Outside=true;
                        Stage=OpLiftStage.Outside;
                        _hull.Note("op.liftOut",_stops[0],_passengers.Ready,_passengers.Number);
                    }
                    else
                    {
                        _hull.InstallTripod(this,_source);
                        Release();
                    }
                    break;
                case OpLiftStage.Returning:
                    if(--Deck==0) Release();
                    break;
            }
        }
    }

    public sealed partial class OpPerson
    {
        public bool Outside { get; internal set; }
    }

    public sealed partial class OperationCrew
    {
        internal bool AvailableForLift(OpTeam team)=>Free(team) && !team.Ordered && team.Carrying<0 && team.Ready>=2;
        internal void Ride(OpTeam team,int stop)
        {
            if(team.Room==stop) Occupy(team,OpDuty.Watch,stop);
            else Move(team,Route(team.Room,stop),stop,OpDuty.Move,true);
        }
    }

    public sealed partial class OperationHull
    {
        public IReadOnlyList<OpLift> Lifts { get; private set; }=Array.Empty<OpLift>();
        public OpMount Tripod { get; private set; }
        public int TripodTick { get; internal set; }=-1;
        internal bool BoardBeforeMoving;

        private void FitLifts()
        {
            Lifts=Rooms.Where(r=>r.Role==OpRole.Shaft && r.Y==0).Select(r=>new OpLift(this,r)).ToList().AsReadOnly();
        }

        internal void InstallTripod(OpLift lift,int source)
        {
            var store=_stock[source];
            if(Tripod!=null || store.Belts<RangeArmament.Burst || !Rooms[source].Active ||
                !Rooms[lift.Stops[^1]].Active)
            { Note("op.liftAbort",source); return; }
            int amount=Math.Min(store.Belts,RangeArmament.Belt);
            store.Belts-=amount;
            Belts-=amount;
            Tripod=new OpMount(false);
            Tripod.Install(new List<OpMount>(),Rooms[lift.Stops[0]],
                new OpPoint(3*lift.TripodCell+1.5,Height+.94),1.18,amount,RangeWeapon.MachineGun);
            Tripod.Portable(amount,Posts.Count);
            Note("op.liftRoof",lift.Stops[^1],amount);
        }

        internal void PackLifts()
        {
            foreach(var lift in Lifts) lift.Stow();
            BoardBeforeMoving=false;
        }

        internal void RenewLifts()
        {
            PackLifts();
            Tripod=null;
            TripodTick=-1;
        }
    }

    public sealed partial class OperationRun
    {
        // Only accepted operations are appended to BM3. Orders never advance
        // the clock. Execution is owned by the normal crew phase.
        public bool LiftOrder(int index,OpFreight job)
        {
            if(Stage!=OpStage.Battle || Battle.Active || Battle.Stopped ||
                index<0 || index>=Player.Lifts.Count || !Player.Lifts[index].Order(job)) return false;
            Record(11,index,(int)job);
            return true;
        }
    }

    public sealed partial class OpMount
    {
        private bool _portable;
        internal void Portable(int rounds,int installedCount)
        {
            _portable=true;
            Id=installedCount;
            Loaded=rounds;
        }
    }

    public static partial class OperationBallistics
    {
        internal static OpTrajectory CoverFromTripod(OpPose pose,OpPoint target)
        {
            var post=pose.Hull.Tripod;
            var pivot=pose.World(post.Pivot);
            return Direct(pose,pivot,target,RangeWeapon.MachineGun,0,true,post,target.X<pivot.X);
        }
    }

    public sealed partial class OperationEngagement
    {
        // Local point defence only, on an observed patrol and a clear line.
        // Never creates an additional selectable fire-control post or another belt.
        private int CoverPatrol(RangeIntelView view)
        {
            var post=Own.Tripod;
            if(post==null || Stopped || _orders.Fire==OpFire.Stop ||
                _orders.Withdraw || !view.EnemyPatrolX.HasValue || post.Loaded<RangeArmament.Burst ||
                !Own.Crew.CanWork(post.RoomId) || Own.Tick-Own.TripodTick<2) return 0;
            var roof=Own.RoomAt(new OpPoint(post.Pivot.X,Own.Height-.1));
            if(roof==null || !roof.Active) return 0;
            var path=OperationBallistics.CoverFromTripod(WestPose,new OpPoint((double)view.EnemyPatrolX.Value,1.35));
            if(!path.Valid) return 0;
            Own.TripodTick=Own.Tick;
            post.Loaded-=RangeArmament.Burst;
            post.Angle=path.LocalAngle;
            post.Fired++;
            _bursts.Add(new OpFlight(path,true));
            Own.Note("op.liftBurst",post.RoomId,post.Loaded);
            return 25;
        }
    }
}
