using System;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationHull
    {
        private void LinkInstallations(OpReview report)
        {
            foreach(var room in Rooms)
            {
                var spec=OpWeapons.For(room.Key);
                if(spec==null) continue;
                var box=Design.Footprint(room.X+DesignLeft,room.Y);
                var head=spec.Height==1 ? room : _rooms.Find(r=>r.X==room.X && r.Key==room.Key &&
                    r.Y==box.Y+spec.Height-1 && r.Width==room.Width);
                if(head==null || box.Height!=spec.Height || box.X!=room.X+DesignLeft ||
                    (room.Key!='N' && room.Width!=spec.Width))
                {
                    report.At("footprint",2,room,DesignLeft);
                    continue;
                }
                room.Instance=head.Id;
                // Keep a real deck address for damage, passages and repair.
                // Only the top carries the crew, feed, load and fire order.
                if(head!=room) room.Role=OpRole.Hull;
            }
        }

        public bool InstallationReady(int roomId)
        {
            if(roomId<0 || roomId>=Rooms.Count || !Rooms[roomId].Active) return false;
            int instance=Rooms[roomId].Instance;
            if(instance<0 || OpWeapons.For(Rooms[roomId].Key)?.Height==1) return true;
            foreach(var section in Rooms)
                if(section.Instance==instance && !section.Active) return false;
            return true;
        }

        private void ReviewBatteries(OpReview report)
        {
            int heavySupply=0;
            foreach(var room in Rooms)
            {
                if(room.Instance>=0 && room.Instance!=room.Id) continue;
                var gun=OpWeapons.For(room.Key,Design.BowWeapon);
                if(gun==null && room.Key is not ('A' or 'a')) continue;
                if(!Design.OpenFace(room.X+DesignLeft,room.Y,room.Width,1,room.Key))
                    report.At(gun?.Bow==true ? "nose" : "ledge",2,room,DesignLeft);
                if(gun==null) continue;
                report.Posts++;
                if(!gun.Energy && !gun.Light) heavySupply++;
            }
            if(report.Posts==0) report.Mark("unarmed",0);
            int depots=Rooms.Count(r=>r.Role==OpRole.Magazine);
            if(depots==0 && Design.Mandatory('M')) report.Mark("needStore",key:'M');
            else if(heavySupply>depots) report.Mark("supply",1,key:'M');
        }

        // Preserve the sloping shoulder until a platform needs a horizontal
        // bearing. Plate() is the single source of collision, visuals and mass.
        private void CladLandings(int[] left,int[] right)
        {
            for(int y=0;y<Decks;y++)
            {
                if(left[y]>=right[y]) continue;
                int a=left[y],b=right[y];
                int low=y-1;
                bool support=low>=0 && left[low]<right[low];
                int heel=support ? Math.Min(left[low],a) : a;
                int toe=support ? Math.Max(right[low],b) : b;
                if(support)
                {
                    foreach(var below in Rooms)
                    {
                        if(below.Y!=low || !OpBlueprint.Exterior(below.Key)) continue;
                        int x=below.X+DesignLeft,end=x+below.Width;
                        if(end<=a) heel=Math.Max(heel,end);
                        if(x>=b) toe=Math.Min(toe,x);
                    }
                    // A frontal port must be vertical at the muzzle.
                    if(OpWeapons.For(Design.Rows[y][b-1])?.Bow==true) toe=b;
                    foreach(var below in Rooms)
                    {
                        if(below.Y!=low) continue;
                        int x=below.X+DesignLeft,end=x+below.Width;
                        if(x<heel) Flat(below,x,Math.Min(heel,end));
                        if(end>toe) Flat(below,Math.Max(toe,x),end);
                    }
                }
                foreach(var room in Rooms)
                {
                    if(room.Y!=y) continue;
                    if(y==0) Plate(room,room.Min,new OpPoint(room.Max.X,0));
                    if(y==Decks-1) Plate(room,room.Max,new OpPoint(room.Min.X,Height));
                    if(room.X+DesignLeft==a)
                        Plate(room,new OpPoint(room.Min.X,room.Max.Y),
                            new OpPoint(3*(heel-DesignLeft),room.Min.Y));
                    if(room.X+DesignLeft+room.Width==b)
                        Plate(room,new OpPoint(3*(toe-DesignLeft),room.Min.Y),room.Max);
                }
            }

            void Flat(OpRoom below,int first,int last)
            {
                if(last<=first) return;
                Plate(below,new OpPoint(3*(last-DesignLeft),below.Max.Y),
                    new OpPoint(3*(first-DesignLeft),below.Max.Y));
            }
        }
    }
}
