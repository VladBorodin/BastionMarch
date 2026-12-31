using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationHull
    {
        private void CheckOutfit(OpReview report)
        {
            foreach(var key in OpBlueprint.Required)
                if(!Rooms.Any(r=>r.Key==key)) report.Mark("missing",key:key);

            int main=0,bow=0,aux=0,light=0;
            var stations=new List<(double centre,double radius)>();
            double roofStart=Rooms.First(r=>r.Y==Decks-1).Min.X;
            double roofEnd=Rooms[Rooms.Count-1].Max.X;
            foreach(var room in Rooms)
            {
                bool duplicate=room.Key switch
                {
                    'T'=>++main>1,'N'=>++bow>1,'Y'=>++aux>1,'U'=>++light>2,_=>false
                };
                if(duplicate) report.At("mounts",2,room,DesignLeft);
                switch(room.Key)
                {
                    case 'K':
                        if(room.Y!=0) report.At("garage",2,room,DesignLeft);
                        break;
                    case 'N':
                        if(room.Y!=0 || room.X+room.Width!=Columns) report.At("bow",2,room,DesignLeft);
                        break;
                    case 'A':
                    case 'T':
                    case 'Y':
                    case 'U':
                        if(room.Y!=Decks-1)
                        {
                            report.At("roof",2,room,DesignLeft);
                            break;
                        }
                        double centre=room.Key=='A' ? room.Min.X+1.5 : room.Center.X;
                        // The fixed footprints must fit even when two barrels
                        // can point in opposite directions. Actual shot lines
                        // are tested separately against the current elevation.
                        double radius=room.Key switch
                        {
                            'T'=>Frame==OpFrame.Tracked ? 1.94 : 1.72,
                            'Y'=>1.16,'A'=>.407,_=>.96
                        };
                        if(stations.Any(s=>Math.Abs(s.centre-centre)<radius+s.radius) ||
                            centre-radius<roofStart || centre+radius>roofEnd)
                            report.At("clearance",2,room,DesignLeft);
                        stations.Add((centre,radius));
                        break;
                }
            }
            if(main+aux>Rooms.Count(r=>r.Key=='M')) report.Mark("supply",1,key:'M');
            foreach(var edge in Walls)
            {
                var a=Rooms[edge.A];
                var b=Rooms[edge.B];
                if(a.Key=='M' && b.Key=='F' || a.Key=='F' && b.Key=='M')
                    report.At("danger",1,a.Key=='M' ? a : b,DesignLeft);
            }
        }

        private void CheckAccess(OpReview report)
        {
            // A shaft uses one continuous column. Its address on each deck
            // keeps walking paths explicit without an artificial bulkhead
            // between those addresses. Never chain offset half-shafts.
            var shaft=Find(OpRole.Shaft);
            foreach(var column in Rooms.Where(r=>r.Key=='S').GroupBy(r=>r.X))
            {
                if(column.Count()!=Decks || Decks<2)
                    report.At("shaft",2,column.First(),DesignLeft);
            }

            var reached=ReachableFrom(shaft?.Id ?? 0);
            foreach(var room in Rooms)
                if(!reached.Contains(room.Id)) report.At("access",2,room,DesignLeft);
        }

        private HashSet<int> ReachableFrom(int start)
        {
            var reached=new HashSet<int>();
            var queue=new Queue<int>();
            queue.Enqueue(start);
            while(queue.Count>0)
            {
                var id=queue.Dequeue();
                if(!reached.Add(id)) continue;
                foreach(var room in Neighbors(id)) queue.Enqueue(room.Id);
            }
            return reached;
        }

        private void PlanHabitation(OpReview report)
        {
            // Assign the rear depth once. A dedicated quarters module is
            // always a bunk room. Never silently lose its guaranteed bunks.
            var excluded=new bool[Rooms.Count];
            foreach(var edge in Walls)
            {
                var a=Rooms[edge.A];
                var b=Rooms[edge.B];
                bool hotA=a.Role is OpRole.Fuel or OpRole.Magazine;
                bool hotB=b.Role is OpRole.Fuel or OpRole.Magazine;
                if(hotA || a.Role is OpRole.Engine or OpRole.Generator) excluded[b.Id]=true;
                if(hotB || b.Role is OpRole.Engine or OpRole.Generator) excluded[a.Id]=true;
                if(hotA && b.Key=='Q' || hotB && a.Key=='Q')
                    report.At("housing",2,a.Key=='Q' ? a : b,DesignLeft);
            }
            var shared=new List<OpRoom>();
            foreach(var room in Rooms)
            {
                if(room.Key=='Q')
                {
                    room.Habitat=HabitationKind.Bunks;
                    _designBeds+=32*room.Width;
                }
                else if(!excluded[room.Id] && room.Role is OpRole.Hull or OpRole.Command
                    or OpRole.Helm or OpRole.Radio or OpRole.Hospital or OpRole.Scouts
                    or OpRole.Engineers or OpRole.Assault) shared.Add(room);
            }

            var services=new[]{HabitationKind.Galley,HabitationKind.Washroom,
                HabitationKind.Lounge,HabitationKind.Utility};
            int serviceCount=Math.Min(services.Length,Math.Max(0,shared.Count-(_designBeds>0 ? 0 : 1)));
            int next=0;
            foreach(var room in shared.OrderBy(r=>r.Width))
            {
                room.Habitat=next<serviceCount ? services[next++] : HabitationKind.Bunks;
                if(room.Habitat==HabitationKind.Bunks) _designBeds+=8*room.Width;
            }
        }
    }
}
