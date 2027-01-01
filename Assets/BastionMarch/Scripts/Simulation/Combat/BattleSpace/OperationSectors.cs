using System;

namespace BastionMarch.Simulation.Combat
{
    // Hull-local sectors. Reversing travel never turns the hull around.
    public enum OpSector { Auto, Bow, Stern, Both }

    public sealed partial class OpBlueprint
    {
        // Only explicit turret choices are stored. No dependency on post IDs,
        // which can change when a higher-priority installation is added.
        internal string Bearings { get; }

        private string NormalizeBearings(string input)
        {
            if(!Modern || input==null || input.Length!=Width*Height) return "";
            char[] map=null;
            for(int i=0;i<input.Length;i++)
            {
                if(input[i] is <'1' or >'3') continue;
                int x=i%Width, y=i/Width;
                if(OpWeapons.For(Rows[y][x])?.Turret!=true || Footprint(x,y).X!=x) continue;
                map??=new string('0',Width*Height).ToCharArray();
                map[i]=input[i];
            }
            return map==null ? "" : new string(map);
        }

        public OpSector BearingAt(int x,int y)
        {
            if(Bearings.Length==0 || !OperationDraft.Inside(x,y)) return OpSector.Auto;
            return (OpSector)(Bearings[y*Width+Footprint(x,y).X]-'0');
        }

        internal static OpSector Automatic(OpWeaponSpec gun,double center,double width)
        {
            if(gun.Bow) return OpSector.Bow;
            if(gun.Light || gun.Flak || gun.Rocket || gun.Key=='h') return OpSector.Both;
            return PositionSector(center,width);
        }

        internal static OpSector PositionSector(double center,double width) =>
            center*3<width ? OpSector.Stern : center*3>2*width ? OpSector.Bow : OpSector.Both;

        // Use the entire occupied hull, not the editor margins or the
        // width of just this deck. Works while the draft is still incomplete.
        public OpSector SectorAt(int x,int y)
        {
            if(!OperationDraft.Inside(x,y) || OpWeapons.For(Rows[y][x]) is not { } gun)
                return OpSector.Auto;
            var bearing=BearingAt(x,y);
            return bearing==OpSector.Auto ? NativeSector(gun,x,y) : bearing;
        }

        private OpSector NativeSector(OpWeaponSpec gun,int x,int y)
        {
            var box=Footprint(x,y);
            int left=Width,right=0;
            foreach(var row in Rows)
            {
                int start=0,end=Width;
                while(start<Width && row[start]=='.') start++;
                while(end>0 && row[end-1]=='.') end--;
                left=Math.Min(left,start);
                right=Math.Max(right,end);
            }
            return Automatic(gun,box.X-left+box.Width*.5,right-left);
        }

        // A central socket or a point-defence weapon already has full traverse.
        // On end sockets the wider bearing and servos are part of the load.
        public (int MassKg,int Demand) TraverseKit(int x,int y)
        {
            if(BearingAt(x,y)!=OpSector.Both) return default;
            var gun=OpWeapons.For(Rows[y][x]);
            if(NativeSector(gun,x,y)==OpSector.Both) return default;
            return (gun.MassKg*15/100,gun.Heavy ? 4 : 2);
        }
    }

    public sealed partial class OperationDraft
    {
        public OpBlueprint Bearing(int x,int y,OpSector bearing)
        {
            var p=Current;
            if(!p.Modern || !Inside(x,y) || bearing<OpSector.Auto || bearing>OpSector.Both ||
                OpWeapons.For(p.Rows[y][x])?.Turret!=true || p.BearingAt(x,y)==bearing) return p;
            var box=p.Footprint(x,y);
            var map=(p.Bearings.Length==0 ? new string('0',OpBlueprint.Width*OpBlueprint.Height) : p.Bearings).ToCharArray();
            map[y*OpBlueprint.Width+box.X]=(char)('0'+(int)bearing);
            return new OpBlueprint(p.Frame,p.Rows,p.Armor,p.BowWeapon,p.Paint,p.Marking,true,p.Dividers,new string(map),p.Blocks);
        }
    }

    public sealed partial class OpMount
    {
        public OpSector Sector { get; internal set; }=OpSector.Both;
        public bool Covers(bool rear)=>Sector==OpSector.Both || Sector==(rear ? OpSector.Stern : OpSector.Bow);
        public int MinElevation=>!Artillery ? -22 : Spec?.Key=='h' ? 50 : 20;
        public int MaxElevation=>Artillery ? 78 : 35;
    }

    public sealed partial class OperationHull
    {
        private void InitSectors()
        {
            foreach(var gun in Posts)
            {
                var room=Rooms[gun.RoomId];
                gun.Sector=Design?.Modern==true ? Design.SectorAt(DesignLeft+room.X,room.Y) :
                    gun.InBow ? OpSector.Bow : gun.Intercepts ? OpSector.Both :
                    OpBlueprint.PositionSector(gun.Pivot.X,Width);
                bool rear=gun.Sector==OpSector.Stern || gun.Sector==OpSector.Both && gun.Intercepts && gun.Pivot.X<Width*.5;
                gun.Angle=OperationBallistics.ParkedAngle(this,gun,rear);
            }
        }
    }

    public static partial class OperationBallistics
    {
        // Tangent clearance in a level workshop. At firing time Aim also
        // accounts for the actual curved path, pitch, drift, cover and range.
        public static bool ClearBearing(OperationHull hull,OpMount gun,bool rear,int elevation)
        {
            if(hull==null || gun==null || !hull.Tactical || !gun.Covers(rear) ||
                elevation<gun.MinElevation || elevation>gun.MaxElevation ||
                gun.Id<0 || gun.Id>=hull.Posts.Count || hull.Posts[gun.Id]!=gun) return false;
            var pose=new OpPose(hull,0);
            var pivot=pose.World(gun.Pivot);
            var axis=new OpPoint(1,0).Rotated(rear ? 180-elevation : elevation);
            // One sweep extends beyond the furthest edge in hull space.
            var ray=new OpTrajectory(gun.Weapon,pivot+axis*gun.Length,axis*(hull.Width+hull.Height+5),
                default,1,1,0,default,rear,spec:gun.Spec);
            return Clear(pose,pivot,ray,false,gun);
        }

        internal static double ParkedAngle(OperationHull hull,OpMount gun,bool rear)
        {
            if(gun.InBow) return gun.Artillery ? 25 : 0;
            int rest=gun.Artillery ? Math.Max(38,gun.MinElevation) : 0;
            for(int side=0;side<2;side++,rear=!rear)
            {
                if(!gun.Covers(rear)) continue;
                for(int angle=rest;angle<=gun.MaxElevation;angle++)
                    if(ClearBearing(hull,gun,rear,angle)) return rear ? 180-angle : angle;
            }
            // Stow a fully masked gun vertically rather than driving its
            // barrel through the upper deck. It still cannot fire at 90°.
            return 90;
        }
    }
}
