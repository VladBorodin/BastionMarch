using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum OpFrame { Tracked, Walker, Wheeled, Gravity, Base }
    public enum OpRole { Hull, Command, Helm, Radio, Engine, Generator, Fuel, Magazine, Hospital,
        Pump, Vent, Workshop, Battery, Turret, Gun, Quarters, Shaft, Radar, Hangar }
    public enum OpOrder { Auto, Cool, Seal, Rescue, Repair }
    public enum OpPlate { Steel, Hardened, Composite }
    public enum OpMark { Dent, Scratch, Ricochet, Hole, Scorch, Melt, Spall, Blast, Patch }

    public readonly struct OpPoint
    {
        public readonly double X, Y;
        public OpPoint(double x,double y) { X=x; Y=y; }
        public double Length => Math.Sqrt(X*X+Y*Y);
        public OpPoint Unit => Length<1e-10 ? default : this/Length;
        public static OpPoint operator +(OpPoint a,OpPoint b) => new(a.X+b.X,a.Y+b.Y);
        public static OpPoint operator -(OpPoint a,OpPoint b) => new(a.X-b.X,a.Y-b.Y);
        public static OpPoint operator -(OpPoint a) => new(-a.X,-a.Y);
        public static OpPoint operator *(OpPoint a,double b) => new(a.X*b,a.Y*b);
        public static OpPoint operator *(double b,OpPoint a) => a*b;
        public static OpPoint operator /(OpPoint a,double b) => new(a.X/b,a.Y/b);
        public static double Dot(OpPoint a,OpPoint b) => a.X*b.X+a.Y*b.Y;
        public static double Cross(OpPoint a,OpPoint b) => a.X*b.Y-a.Y*b.X;
        public OpPoint Rotated(double degrees)
        {
            double t=degrees*Math.PI/180, c=Math.Cos(t),s=Math.Sin(t);
            return new OpPoint(X*c-Y*s,X*s+Y*c);
        }
    }

    public sealed class OpRoom
    {
        public int Id { get; internal set; }
        public int X { get; internal set; }
        public int Y { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        public OpRole Role { get; internal set; }
        public OpPoint Min => new(X*3,Y*2);
        public OpPoint Max => new((X+Width)*3,(Y+Height)*2);
        public OpPoint Center => (Min+Max)*.5;
        public int Hp { get; internal set; }
        public int MaxHp { get; internal set; }
        public int Fire { get; internal set; }
        public int Smoke { get; internal set; }
        public double Heat { get; internal set; }
        public bool Active => Hp>MaxHp/4 && Fire<4;
    }

    public sealed class OpWall
    {
        public int A { get; internal set; }
        public int B { get; internal set; }
        public OpPoint Start { get; internal set; }
        public OpPoint End { get; internal set; }
        public bool Passage { get; internal set; }
        public bool Closed { get; internal set; }
        public int Hp { get; internal set; }
        public int MaxHp { get; internal set; }
        public bool Permeable => Hp<=0 || Passage && !Closed;
    }

    public sealed class OpPanel
    {
        public int Id { get; internal set; }
        public int RoomId { get; internal set; }
        public OpPoint Start { get; internal set; }
        public OpPoint End { get; internal set; }
        public OpPoint Normal { get; internal set; }
        public OpPlate Material { get; internal set; }
        public int Hp { get; internal set; }
        public int MaxHp { get; internal set; }
        public int Thickness { get; internal set; }
        public double Heat { get; internal set; }
    }

    public sealed class OpScar
    {
        public int PanelId { get; internal set; } = -1;
        public int RoomId { get; internal set; } = -1;
        public int StationId { get; internal set; } = -1;
        public OpSurface Surface { get; internal set; }
        public OpPoint SurfacePoint { get; internal set; }
        public OpPoint SurfaceDirection { get; internal set; }
        public OpPoint SurfaceNormal { get; internal set; }
        public double SurfaceDepth { get; internal set; }
        public OpPoint Point { get; internal set; }
        public OpPoint Direction { get; internal set; }
        public OpMark Mark { get; internal set; }
        public double Heat { get; internal set; }
        public double Size { get; internal set; }
        public int Seal { get; internal set; }
        public bool Open => Mark==OpMark.Hole && Seal<=0;
        public bool External { get; internal set; }
        public RangeWeapon Weapon { get; internal set; }
        public int Tick { get; internal set; }
    }

    // One persistent identity for the whole sortie. Both corners and decals
    // are in hull-local metres. Only the encounter maps them into world space.
    public sealed partial class OperationHull
    {
        private readonly List<OpRoom> _rooms=new();
        private readonly List<OpPanel> _panels=new();
        private readonly List<OpWall> _walls=new();
        private readonly List<OpScar> _scars=new();
        public OpFrame Frame { get; }
        public bool Stationary => Frame==OpFrame.Base;
        public int Columns { get; private set; }
        public int Decks { get; private set; }
        public double Width => Columns*3;
        public double Height => Decks*2;
        public IReadOnlyList<OpRoom> Rooms { get; }
        public IReadOnlyList<OpPanel> Panels { get; }
        public IReadOnlyList<OpWall> Walls { get; }
        public IReadOnlyList<OpScar> Scars { get; }
        public OpRoom Find(OpRole role) => _rooms.Find(r=>r.Role==role);
        public OpRoom RoomAt(OpPoint p) => _rooms.Find(r=>p.X>=r.Min.X && p.Y>=r.Min.Y &&
            p.X<r.Max.X && p.Y<r.Max.Y);
        public IEnumerable<OpRoom> Neighbors(int roomId,bool air=false)
        {
            foreach(var wall in _walls)
            {
                if(wall.A!=roomId && wall.B!=roomId) continue;
                if(air ? wall.Permeable : wall.Passage && !wall.Closed)
                    yield return _rooms[wall.A==roomId ? wall.B : wall.A];
            }
        }
        public OpPoint TurretPivot { get; private set; }
        public OpPoint GunPivot { get; private set; }
        public double BarrelLength { get; private set; }
        public double GunLength { get; private set; }
        public int TurretHp { get=>Roof.Hp; internal set=>Roof.Hp=value; }
        public int GunHp { get=>Bow.Hp; internal set=>Bow.Hp=value; }
        public int DriveHp { get; internal set; }=100;
        public int Shells { get; internal set; }
        public int Belts { get; internal set; }
        public int Fuel { get; internal set; }
        public int Charge { get; internal set; }=120;
        public int Kits { get; internal set; }
        public int Seals { get; internal set; }
        public int Fuse { get; internal set; }
        public int Cooling { get; internal set; }
        public int Tick { get; internal set; }
        public bool Powered => Find(OpRole.Generator).Active && Fuel>0;
        public OperationCrew Crew { get; }
        public OpOrder Emergency { get; internal set; }
        public int Priority { get; internal set; }=-1;
        public bool IsFront { get; }
        public bool DetailedMounts { get; }
        public bool MastUpright => !DetailedMounts || Find(OpRole.Radio).Active;
        public static OperationHull Front(OpFrame frame)=>new(frame,true);
        public OperationHull(OpFrame frame):this(frame,false) {}
        internal OperationHull(OpFrame frame,bool front,bool detailedMounts=true)
        {
            IsFront=front;
            DetailedMounts=front && detailedMounts;
            Frame=frame;
            Rooms=_rooms.AsReadOnly();
            Walls=_walls.AsReadOnly();
            Panels=_panels.AsReadOnly();
            Scars=_scars.AsReadOnly();
            Assemble();
            FitPosts();
            if(DetailedMounts)
                foreach(var post in Posts) post.BuildProfile(frame);
            Crew=new OperationCrew(this);
        }

        public void Scar(OpScar scar)
        {
            scar.Tick=Tick;
            if(scar.Surface==OpSurface.Hull)
            {
                scar.SurfacePoint=scar.Point;
                scar.SurfaceDirection=scar.Direction;
                if(scar.PanelId>=0) scar.SurfaceNormal=Panels[scar.PanelId].Normal;
            }
            _scars.Add(scar);
        }

        public void Damage(OpRoom room,int amount,int fire=0)
        {
            int lost=Math.Clamp(amount,0,room.Hp);
            room.Hp-=lost;
            room.Fire=Math.Clamp(Math.Max(fire,room.Fire),0,6);
            if(lost>0) Crew.ReportHit(room,lost);
        }

        public void Note(string code,int roomId=-1,int value=0,int team=0) =>
            _events.Add(new OpEvent(Tick,code,roomId,value,team));
    }
}
