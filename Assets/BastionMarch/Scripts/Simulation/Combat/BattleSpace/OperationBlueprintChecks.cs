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
                if(Design.Modern && key is 'T' or 'N' or 'M') continue;
                else if(!Rooms.Any(r=>r.Key==key))
                {
                    if(key=='K' && Rooms.Any(r=>r.Key=='I')) report.Mark("footOnly",1,key:'K');
                    else report.Mark("missing",key:key);
                }

            int main=0,bow=0,aux=0,light=0;
            var stations=new List<(double centre,double radius)>();
            double roofStart=Rooms.First(r=>r.Y==Decks-1).Min.X;
            double roofEnd=Rooms[Rooms.Count-1].Max.X;
            foreach(var room in Rooms)
            {
                if(Design.Modern && room.Key!='K') continue;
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
            if(Design.Modern) ReviewBatteries(report);
            else
            {
                report.Posts=main+bow+aux+light;
                if(main+aux>Rooms.Count(r=>r.Key=='M')) report.Mark("supply",1,key:'M');
            }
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

        private void PlanHabitation(OpReview report=null,int crew=0)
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
                {
                    bool separated=Design?.Modern==true && a.Y!=b.Y && !edge.Passage;
                    report?.At(separated ? "housingDeck" : "housing",separated ? 1 : 2,
                        a.Key=='Q' ? a : b,DesignLeft);
                }
            }
            var shared=new List<OpRoom>();
            foreach(var room in Rooms)
            {
                if(room.Key=='Q') room.Habitat=HabitationKind.Bunks;
                else if(!excluded[room.Id] && room.Key!='a' && room.Instance<0 &&
                    room.Role is OpRole.Hull or OpRole.Command
                    or OpRole.Helm or OpRole.Radio or OpRole.Hospital or OpRole.Scouts
                    or OpRole.Engineers or OpRole.Assault) shared.Add(room);
            }

            int fixedBeds=Rooms.Sum(r=>r.Beds);
            int sharedCells=shared.Sum(r=>r.Width);
            int area=fixedBeds/OpRoom.QuartersBeds+sharedCells;
            int watch=(crew+1)/2;
            // BM3 replay uses the shortfall to compute morale. Preserve the
            // exact sleeping area of a cramped layout: the old four services
            // took the narrowest rooms, leaving at least one place to sleep.
            int count=Math.Clamp(shared.Count-(fixedBeds==0 ? 1 : 0),0,4);
            var compact=shared.OrderBy(r=>r.Width).Take(count).ToList();
            int previous=fixedBeds+OpRoom.CabinBeds*(sharedCells-compact.Sum(r=>r.Width));
            if(previous<watch)
            {
                var services=new[]{HabitationKind.Galley,HabitationKind.Washroom,
                    HabitationKind.Lounge,HabitationKind.Utility};
                for(int i=0;i<compact.Count;i++)
                    compact[compact.Count-i-1].Habitat=services[i];
            }
            else
            {
                int minimum=Math.Max(0,(watch-fixedBeds+OpRoom.CabinBeds-1)/OpRoom.CabinBeds);
                ArrangeServices(shared,area,sharedCells-minimum);
            }
            foreach(var room in shared)
                room.Habitat??=HabitationKind.Bunks;
            Beds=Rooms.Sum(r=>r.Beds);
        }

        private static void ArrangeServices(List<OpRoom> shared,int area,int limit)
        {
            if(shared.Count==0) return;
            // Budget by cells, assign whole rooms. Keep a majority for sleep
            // whenever the two essential rooms allow it. Ties follow the deck
            // plan, never the camera position, the watch or a random number.
            int budget=(area-1)/2;
            var options=shared.OrderBy(r=>r.Width).ToList();
            int essential=options.Take(2).Sum(r=>r.Width);
            budget=Math.Min(limit,Math.Max(budget,essential>limit ? options[0].Width : essential));

            void Place(HabitationKind kind,int target,int reserve=0)
            {
                var room=options.Where(r=>r.Width<=budget-reserve)
                    .OrderBy(r=>Math.Abs(r.Width-target))
                    .ThenBy(r=>r.Width==1 && kind==HabitationKind.Galley ? 1 : 0)
                    .ThenBy(r=>r.Role==OpRole.Hull ? 0 : 1).FirstOrDefault();
                if(room==null) return;
                room.Habitat=kind;
                options.Remove(room);
                budget-=room.Width;
            }

            // Allow one full galley and a separate sanitary block, never
            // multiple kitchens or a row of washers inside a single room.
            Place(HabitationKind.Galley,area>=18 ? 3 : 2,
                options.Count>1 && essential<=budget ? options[0].Width : 0);
            Place(HabitationKind.Washroom,2);
            if(area>=12) Place(HabitationKind.Lounge,1);
            if(area>=20) Place(HabitationKind.Utility,1);
        }
    }
}
