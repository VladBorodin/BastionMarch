using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    public readonly struct OpEvent
    {
        public readonly int Tick, RoomId, Value, Team;
        public readonly string Code;
        internal OpEvent(int tick,string code,int room,int value,int team)
        { Tick=tick; Code=code; RoomId=room; Value=value; Team=team; }
    }

    public sealed partial class OperationHull
    {
        private readonly List<OpEvent> _events=new();
        public IReadOnlyList<OpEvent> Events { get; private set; }
        public MarchChassis Chassis { get; private set; }
        public int MassKg { get; private set; }
        public int CapacityKg { get; private set; }
        public int FuelRate { get; private set; }
        public int ArmorKg { get; private set; }
        public int FuelLimit { get; private set; }
        public int ShellLimit { get; private set; }
        public int BeltLimit { get; private set; }
        public int KitLimit { get; private set; }
        public int SealLimit { get; private set; }
        public int Generation { get; private set; }
        public int Demand { get; private set; }
        public int Beds => _rooms.Where(r=>r.Role==OpRole.Quarters).Sum(r=>r.Width)*32;
        public double Cruise => Stationary ? 0 : (double)ConvoyMobility.Cruise(Chassis);

        private void Assemble()
        {
            Events=_events.AsReadOnly();
            // The plan is read keel first. Runs of identical letters are single rooms.
            // Engine widths come from the march catalogue, including adjacent drives.
            string[] rows=Frame switch
            {
                OpFrame.Tracked => new[]
                {
                    "FFDXGGXDXWWXBBXDXMMMDXNN",
                    "KKKKXXPPXXVVVXXHHHQQXX",
                    "QQQXXXXCCCCSSSQQQQ",
                    "RRRXXXXXXXOOOO",
                    "AAXXTTTXXX"
                },
                OpFrame.Walker => new[]
                {
                    "FFDDGGXDDWWXDDMMNN",
                    "KKKPPVVXBBHHHQQQ",
                    "QQQSSCCCXXOO",
                    "RRAXTTXX"
                },
                OpFrame.Wheeled => new[]
                {
                    "FFDGGWDXBBDMMNNN",
                    "KKKPPVXXHHHQQQ",
                    "SSQQCCXXOO",
                    "RAXTTX"
                },
                OpFrame.Gravity => new[]
                {
                    "FDDGXDDMMXDDNN",
                    "KKWPPVXBBHHQ",
                    "SSCCQXOO",
                    "RATT"
                },
                OpFrame.Base => new[]
                {
                    "FFFFGGGGXKKKKXMMMMXXXXNN",
                    "XXXXPPXXXVVVVXHHHHQQXX",
                    "WWWWXXSSXXBBBBQQQQXX",
                    "QQQQXXCCCCXXQQQQ",
                    "RRRRXXXXXXXX",
                    "AAAATTTT"
                },
                _=>throw new ArgumentOutOfRangeException(nameof(Frame))
            };
            // Dedicated stations under the light and auxiliary mounts. Preserve
            // the old room numbering and the single roof post on BM1 hulls.
            if(IsFront)
                rows[^1]=Frame switch
                {
                    OpFrame.Tracked=>"UAAXTTTYYU",
                    OpFrame.Walker=>"URRATTXU",
                    OpFrame.Wheeled=>"RAXTTU",
                    OpFrame.Gravity=>"RRATTU",
                    OpFrame.Base=>"UAATTTXU",
                    _=>throw new ArgumentOutOfRangeException(nameof(Frame))
                };
            Columns=rows[0].Length;
            Decks=rows.Length;
            Chassis=Frame switch
            {
                OpFrame.Gravity=>MarchChassis.Gravity, OpFrame.Walker=>MarchChassis.Walking,
                OpFrame.Wheeled=>MarchChassis.Wheeled, _=>MarchChassis.Tracked
            };
            var catalogue=FirstMarchCatalog.Create();
            var engine=catalogue.GetRequired(FirstMarchCatalog.DriveId(Chassis));
            var motor=engine.GetFeatures<PropulsionFeatureDefinition>().Single();
            int drives=0;
            for(int y=0;y<rows.Length;y++)
            {
                var layout=rows[y];
                int inset=(Columns-layout.Length)/2;
                for(int x=0;x<layout.Length;)
                {
                    char key=layout[x];
                    OpRole role=key switch
                    {
                        'D'=>OpRole.Engine,'C'=>OpRole.Command,'O'=>OpRole.Helm,'R'=>OpRole.Radio,
                        'F'=>OpRole.Fuel,'G'=>OpRole.Generator,'M'=>OpRole.Magazine,'H'=>OpRole.Hospital,
                        'P'=>OpRole.Pump,'V'=>OpRole.Vent,'W'=>OpRole.Workshop,'B'=>OpRole.Battery,
                        'T' or 'Y'=>OpRole.Turret,'N' or 'U'=>OpRole.Gun,'Q'=>OpRole.Quarters,'A'=>OpRole.Radar,
                        'K'=>OpRole.Hangar,'S'=>OpRole.Shaft,'X'=>OpRole.Hull,
                        _=>throw new InvalidOperationException("Unknown compartment")
                    };
                    int w=1;
                    int limit=role==OpRole.Engine ? engine.Size.Width : 4;
                    while(x+w<layout.Length && w<limit && layout[x+w]==key) w++;
                    if(role==OpRole.Engine)
                    {
                        if(w!=limit) throw new InvalidOperationException("Incomplete drive.");
                        drives++;
                    }
                    int hp=role==OpRole.Hull ? 90 : 85+w*10+(Stationary ? 20 : 0);
                    var room=new OpRoom{Id=_rooms.Count,Role=role,X=inset+x,Y=y,Width=w,Height=1,Hp=hp,MaxHp=hp};
                    _rooms.Add(room);
                    if(y==0) Plate(room,new OpPoint(room.Min.X,0),new OpPoint(room.Max.X,0));
                    if(y==Decks-1) Plate(room,room.Max,new OpPoint(room.Min.X,Height));
                    double overhang=y==0 ? 0 : (rows[y-1].Length-layout.Length)*1.5;
                    if(x==0) Plate(room,new OpPoint(room.Min.X,room.Max.Y),room.Min-new OpPoint(overhang,0));
                    if(x+w==layout.Length)
                        Plate(room,new OpPoint(room.Max.X+overhang,room.Min.Y),room.Max);
                    x+=w;
                }
            }

            foreach(var a in _rooms)
            foreach(var b in _rooms)
            {
                if(a.Id>=b.Id) continue;
                if(a.Y==b.Y && a.Max.X==b.Min.X)
                    Wall(a,b,new OpPoint(b.Min.X,b.Min.Y),a.Max,true);
                else if(a.Max.Y==b.Min.Y)
                {
                    double x=Math.Max(a.Min.X,b.Min.X), end=Math.Min(a.Max.X,b.Max.X);
                    if(end>x)
                    {
                        bool ladder=a.Role==OpRole.Shaft || b.Role==OpRole.Shaft ||
                            (a.Role!=OpRole.Magazine && a.Role!=OpRole.Fuel &&
                            (b.Role!=OpRole.Quarters || end-x>=6));
                        Wall(a,b,new OpPoint(x,b.Min.Y),new OpPoint(end,b.Min.Y),ladder);
                    }
                }
            }
            TurretPivot=new OpPoint(Find(OpRole.Turret).Center.X,Height+1.24);
            GunPivot=new OpPoint(Width-.52,Find(OpRole.Gun).Center.Y);
            BarrelLength=Stationary ? 8.6 : Frame==OpFrame.Tracked ? 8.15 : Frame==OpFrame.Walker ? 6.75 : 5.9;
            GunLength=Stationary || Frame==OpFrame.Tracked ? 4.5 : 3.65;
            CapacityKg=motor.HorsePower*drives*FirstMarchBattery.KilogramsPerHorsePower;
            MassKg=ArmorKg+drives*18000*engine.Size.Width+_rooms.Sum(r=>r.Role==OpRole.Engine ? 0 :
                r.Width*(r.Role==OpRole.Hull ? 950 : 2120))+20000;
            FuelRate=Stationary ? 0 : 30+drives*motor.FuelConsumptionPerTurn;
            Generation=Stationary ? 130 : 80;
            Demand=drives*4+_rooms.Count(r=>r.Role!=OpRole.Hull)*2+8;
            Fuel=FuelLimit=Stationary ? 60000 : Frame==OpFrame.Tracked ? 26000 : 18000;
            Shells=ShellLimit=Find(OpRole.Magazine).Width*12;
            Belts=BeltLimit=Frame==OpFrame.Tracked ? 288 : 216;
            Kits=KitLimit=Find(OpRole.Workshop).Width+3;
            Seals=SealLimit=Stationary || Frame==OpFrame.Tracked ? 4 : 2;
            ValidatePlan();
        }

        private void Wall(OpRoom a,OpRoom b,OpPoint start,OpPoint end,bool passage)
        {
            int hp=(a.Role==OpRole.Magazine || b.Role==OpRole.Magazine ? 75 : 43)+(passage ? 0 : 18);
            _walls.Add(new OpWall{A=a.Id,B=b.Id,Start=start,End=end,Passage=passage,Hp=hp,MaxHp=hp});
        }

        private void Plate(OpRoom room,OpPoint start,OpPoint end)
        {
            var normal=new OpPoint(end.Y-start.Y,start.X-end.X).Unit;
            bool bow=normal.X>.01;
            int thickness=(Frame switch {OpFrame.Tracked=>64,OpFrame.Walker=>45,OpFrame.Gravity=>34,
                OpFrame.Wheeled=>28,_=>72})+(bow ? 16 : normal.Y<0 ? -8 : 0);
            var material=bow ? OpPlate.Hardened : Frame==OpFrame.Gravity ? OpPlate.Composite : OpPlate.Steel;
            int hp=64+thickness;
            _panels.Add(new OpPanel{Id=_panels.Count,RoomId=room.Id,Start=start,End=end,Normal=normal,
                Thickness=thickness,Material=material,Hp=hp,MaxHp=hp});
            ArmorKg+=(int)Math.Ceiling((end-start).Length*thickness*(material==OpPlate.Composite ? 5.4 : 7.8));
        }

        private void ValidatePlan()
        {
            foreach(OpRole role in Enum.GetValues(typeof(OpRole)))
            {
                if(Stationary && (role==OpRole.Engine || role==OpRole.Helm)) continue;
                if(Find(role)==null) throw new InvalidOperationException("Missing station "+role);
            }
            var reached=new HashSet<int>();
            var queue=new Queue<int>();
            queue.Enqueue(Find(OpRole.Shaft).Id);
            while(queue.Count>0)
            {
                var id=queue.Dequeue();
                if(!reached.Add(id)) continue;
                foreach(var room in Neighbors(id)) queue.Enqueue(room.Id);
            }
            if(reached.Count!=_rooms.Count || !Stationary && MassKg>CapacityKg ||
                Demand>Generation || Find(OpRole.Turret).Max.Y!=Height || Find(OpRole.Gun).Max.X!=Width ||
                _panels.Any(p=>(p.Start-p.End).Length<.001 ||
                    _panels.Count(q=>(q.Start-p.End).Length<.001)!=1))
                throw new InvalidOperationException($"Invalid plan {Frame}: access {reached.Count}/{_rooms.Count}, mass {MassKg}/{CapacityKg}, load {Demand}/{Generation}");
        }
    }
}
