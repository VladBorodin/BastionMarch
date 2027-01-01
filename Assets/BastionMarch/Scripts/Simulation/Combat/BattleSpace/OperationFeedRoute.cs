using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    // Path is ordered magazine -> breech. A preview owns no mutable domain
    // state, and repeated readiness queries cannot start or advance a trip.
    public readonly struct OpFeedRoute
    {
        private readonly IReadOnlyList<int> _path;
        public IReadOnlyList<int> Path => _path ?? Array.Empty<int>();
        public bool Available => _path!=null;
        public int Depot => Available ? _path[0] : -1;
        public bool Automatic { get; }
        public int Phases { get; }
        public int Progress { get; }

        internal OpFeedRoute(IReadOnlyList<int> path,bool automatic,int phases,int progress=0)
        {
            _path=path;
            Automatic=automatic;
            Phases=phases;
            Progress=progress;
        }

        internal bool SameTrip(OpFeedRoute other)
        {
            if(!Available || Automatic!=other.Automatic || Path.Count!=other.Path.Count) return false;
            for(int i=0;i<Path.Count;i++) if(Path[i]!=other.Path[i]) return false;
            return true;
        }
    }

    public sealed partial class OpMount
    {
        public OpFeedRoute Delivery { get; internal set; }
        internal int DeliveryTick=-1;
    }

    public sealed partial class OperationHull
    {
        private static bool SafePassage(OpRoom room) => room.Hp>0 && room.Fire<4 && room.Smoke<7;

        // Distances in half cells allow wide rooms to cost more than narrow
        // ones. Heavy packages change decks in a staffed freight shaft only.
        // Machine gun belts can also be taken through a pedestrian hatch.
        private void MeasurePassages(int destination,bool heavy,int[] distance,int[] next)
        {
            var settled=new bool[Rooms.Count];
            Array.Fill(distance,int.MaxValue);
            distance[destination]=0;
            while(true)
            {
                int id=-1;
                for(int i=0;i<distance.Length;i++)
                    if(!settled[i] && distance[i]!=int.MaxValue && (id<0 || distance[i]<distance[id])) id=i;
                if(id<0) return;
                settled[id]=true;
                var at=Rooms[id];
                foreach(var room in Neighbors(id))
                {
                    if(settled[room.Id] || !SafePassage(room)) continue;
                    bool vertical=at.Y!=room.Y;
                    if(vertical && heavy && (at.Role!=OpRole.Shaft || room.Role!=OpRole.Shaft ||
                        !at.Active || !room.Active || !Crew.CanWork(ShaftBase(at)))) continue;
                    int width=Math.Abs(2*at.X+at.Width-2*room.X-room.Width);
                    int candidate=distance[id]+width+(vertical ? 2 : 0);
                    if(candidate>=distance[room.Id]) continue;
                    distance[room.Id]=candidate;
                    next[room.Id]=id;
                }
            }
        }

        private int ShaftBase(OpRoom segment)
        {
            foreach(var room in Rooms)
                if(room.Role==OpRole.Shaft && room.Y==0 && segment.X>=room.X && segment.X<room.X+room.Width)
                    return room.Id;
            return -1;
        }

        private bool Assisted(int id)
        {
            if(Rooms[id].Role==OpRole.Feed && Crew.CanWork(id)) return true;
            foreach(var adjacent in Neighbors(id))
                if(adjacent.Role==OpRole.Feed && SafePassage(adjacent) && Crew.CanWork(adjacent.Id)) return true;
            return false;
        }

        public OpFeedRoute FeedRoute(OpMount post) => FindFeedRoute(post,true);

        // The large hoist must still be operational for a ready round.
        // Its last round remains usable after the depot is exhausted.
        internal bool HasAutomaticRoute(OpMount post) => FindFeedRoute(post,false).Automatic;

        private OpFeedRoute FindFeedRoute(OpMount post,bool checkStock)
        {
            if(Design==null || post==null || !post.UsesShells && !post.Light ||
                post.Id<0 || post.Id>=Posts.Count || Posts[post.Id]!=post ||
                post.Spec!=null && !InstallationReady(post.RoomId) ||
                !AllCircuits || post.Hp<=0 || !Crew.CanWork(post.RoomId) || !SafePassage(Rooms[post.RoomId]))
                return default;
            var distance=new int[Rooms.Count];
            var next=new int[Rooms.Count];
            MeasurePassages(post.RoomId,post.UsesShells,distance,next);
            OpFeedRoute best=default;
            int bestDistance=int.MaxValue;
            foreach(var room in Rooms)
            {
                int source=room.Id;
                if(room.Role!=OpRole.Magazine || distance[source]==int.MaxValue ||
                    checkStock && (post.UsesShells ? ShellsAt(source) : BeltsAt(source)) <
                        (post.Spec==null ? post.RoundsPerShot : Math.Max(1,post.RoundsPerShot-post.Loaded)) ||
                    FuseAt(source)>0 || room.Fire>0 || !Crew.CanWork(source)) continue;
                var path=new List<int>();
                bool assisted=false;
                for(int i=source;;i=next[i])
                {
                    path.Add(i);
                    assisted|=Assisted(i);
                    if(i==post.RoomId) break;
                }
                if(post.Spec?.RequiresAutoFeed==true && !assisted) continue;
                int pace=assisted ? 12 : 6;
                int phases=1+(distance[source]+pace-1)/pace;
                if(best.Available && (phases>best.Phases ||
                    phases==best.Phases && distance[source]>=bestDistance)) continue;
                bestDistance=distance[source];
                var route=new OpFeedRoute(path.AsReadOnly(),assisted,phases);
                best=route.SameTrip(post.Delivery)
                    ? new OpFeedRoute(route.Path,assisted,phases,post.Delivery.Progress)
                    : route;
            }
            return best;
        }

        // Stock is withdrawn only when the batch reaches the weapon. Each
        // post reads the live remainder, so two simultaneous loads cannot
        // duplicate a final short batch. A changed route restarts the trip.
        internal void Deliver(OpMount post,OpFeedRoute route)
        {
            if(!route.Available || post.DeliveryTick==Tick) return;
            post.DeliveryTick=Tick;
            if(route.Progress+1<route.Phases)
            {
                post.Delivery=new OpFeedRoute(route.Path,route.Automatic,route.Phases,route.Progress+1);
                return;
            }
            var stock=_stock[route.Depot];
            if(post.Spec!=null)
            {
                if(stock.ShipmentTick!=Tick)
                {
                    stock.ShipmentTick=Tick;
                    stock.Shipments=0;
                }
                // A manual crew can hand off one load in the current phase.
                // Automation provides a second hand-off. Other ready batches
                // retain their progress until stock and handling are available.
                if(stock.Shipments>=(route.Automatic ? 2 : 1)) return;
                stock.Shipments++;
            }
            post.Delivery=default;
            int amount=Math.Min(post.Capacity-post.Loaded,post.UsesShells ? stock.Shells : stock.Belts);
            if(post.UsesShells)
            {
                stock.Shells-=amount;
                Shells-=amount;
            }
            else
            {
                stock.Belts-=amount;
                Belts-=amount;
            }
            post.Loaded+=amount;
            Note(post.UsesShells ? "op.resupply" : "op.resupplyBelt",post.RoomId,amount,post.Id+1);
        }
    }
}
