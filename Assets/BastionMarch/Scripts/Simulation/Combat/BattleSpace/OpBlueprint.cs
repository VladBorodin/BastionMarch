using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat
{
    // One placed unit. Mass and generation scale with the occupied area;
    // a contiguous room shares the same duty team and power connection.
    public readonly struct OpPart
    {
        public OpRole Role { get; }
        public int Width { get; }
        public int Height { get; }
        public int MassKg { get; }
        public int Generation { get; }
        public int Demand { get; }
        public int Crew { get; }
        public bool Required { get; }

        public int Fuel => Role==OpRole.Fuel ? Width*Height*OpBlueprint.Fuel : 0;
        public int Shells => Role==OpRole.Magazine ? Width*Height*OpBlueprint.Shells : 0;
        public int Belts => Role==OpRole.Magazine ? Width*Height*OpBlueprint.Belts : 0;
        public int Berths => Role==OpRole.Quarters ? Width*Height*OpRoom.QuartersBeds : 0;
        public int RepairKits => Role==OpRole.Workshop ? Width*Height : 0;

        // The invoice and the assembled hull use the same section costs.
        // Fixed-height weapons divide their mass between addresses later.
        internal OpPart(OpPart unit,int width,int height)
        {
            Role=unit.Role;
            Width=width;
            Height=height;
            MassKg=unit.MassKg*width*height/unit.Width;
            Generation=unit.Generation*width*height;
            Demand=unit.Demand*(Role==OpRole.Shield ? width : 1)*height;
            Crew=unit.Crew*height;
            Required=unit.Required;
        }

        internal OpPart(char key,int width,int mass,int draw,int height=1)
        {
            Role=OpBlueprint.Role(key);
            Width=width;
            Height=height;
            MassKg=mass;
            Generation=key=='G' ? OpBlueprint.Power : 0;
            Demand=draw;
            Crew=OpTeam.Staff(Role,key);
            Required=OpBlueprint.Required.IndexOf(key)>=0;
        }
    }

    /// <summary>
    /// A fixed-size drawing board, origin at the lower left. Keep the margins
    /// in saved drawings. Combat positions are relative to the portmost cell.
    /// No presentation state, IDs from a previous hull, or mutable room data.
    /// </summary>
    public sealed partial class OpBlueprint
    {
        public const int Width=32, Height=6;
        public const int MinArmor=16, MaxArmor=96;
        public const int Shells=12, Belts=96, Fuel=12000, SpareKits=3, Power=40;
        public const string Keys="XDGSFMCORAVBPWHQKTNYULEIZJ";
        internal const string Required="DGSFMCORAVBPWHKTN";

        public OpFrame Frame { get; }
        public int Armor { get; }
        public RangeWeapon BowWeapon { get; }
        public const int Finishes=6, MarkingLimit=12;
        public int Paint { get; }
        public string Marking { get; }
        public static bool Letter(char value)=>value is >= 'А' and <= 'Я' or 'Ё'
            or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or ' ';

        public OpBlueprint WithLivery(int paint,string marking)=>
            new(Frame,Rows,Armor,BowWeapon,paint,marking,Modern,Dividers,Bearings,Blocks);
        public IReadOnlyList<string> Rows { get; }
        internal bool Malformed { get; }
        private OpReview _review;

        public OpBlueprint(OpFrame frame,IEnumerable<string> rows,int armor,RangeWeapon bowWeapon,
            int paint=0,string marking="",bool modern=false,IReadOnlyList<uint> dividers=null,string bearings=null,
            string blocks=null)
        {
            if(paint<0 || paint>=Finishes) throw new ArgumentOutOfRangeException(nameof(paint));
            Paint=paint;
            Marking=(marking ?? "").Trim().ToUpperInvariant();
            if(Marking.Length>MarkingLimit || !Marking.All(Letter))
                throw new ArgumentException("Unsupported hull marking.",nameof(marking));
            Frame=frame;
            Armor=armor;
            BowWeapon=bowWeapon;
            var grid=new string[Height];
            int y=0;
            if(rows==null) Malformed=true;
            else foreach(var row in rows)
            {
                if(y==Height) { Malformed=true; break; }
                if(row==null || row.Length>Width) Malformed=true;
                var cells=row ?? string.Empty;
                grid[y++]=cells.Length>Width ? cells.Substring(0,Width) : cells.PadRight(Width,'.');
            }
            while(y<Height) grid[y++]=new string('.',Width);
            Rows=Array.AsReadOnly(grid);
            Modern=modern;
            Dividers=Array.AsReadOnly(NormalizeDividers(grid,modern ? dividers : null));
            Blocks=NormalizeBlocks(blocks);
            Bearings=NormalizeBearings(bearings);
        }

        public OpReview Review()
        {
            if(_review==null)
            {
                OperationHull.Evaluate(this,out var report);
                _review=report;
            }
            return _review;
        }

        public OperationHull Build()
        {
            var hull=OperationHull.Evaluate(this,out var report);
            _review=report;
            return hull ?? throw new InvalidOperationException("Invalid design: "+
                report.Issues.First(i=>i.Severity==2).Code);
        }

        public static int MaxDecks(OpFrame frame) => frame switch
        {
            OpFrame.Tracked=>5,
            OpFrame.Walker or OpFrame.Wheeled or OpFrame.Gravity=>4,
            _=>0
        };

        internal static int StockArmor(OpFrame frame) => frame switch
        {
            OpFrame.Tracked=>64, OpFrame.Walker=>45, OpFrame.Wheeled=>28, OpFrame.Gravity=>34, _=>72
        };

        // Refitted service examples. Keep the original operation plans frozen
        // for prior recordings. Every new example is built by the editor's
        // normal validation and deployment path, with no exemptions.
        public static OpBlueprint Template(OpFrame frame)
        {
            string[] hull=frame switch
            {
                OpFrame.Tracked=>new[]
                {
                    "FFDXGGXDXWWSBBXDKKMMMDNN",
                    "XXXXXXPPXXSVVVHHHXXXXX",
                    "QQQXCCCCSXXXXXQQQQ",
                    "RRRXXXSXXXOOOO",
                    "UAAXSTTYYU"
                },
                OpFrame.Walker=>new[]
                {
                    "XFDDGGDDSWWDDMMKNN",
                    "BBPPXVXSXXHHHXXX",
                    "QQQCCSOOOXXX",
                    "URASTTXU"
                },
                OpFrame.Wheeled=>new[]
                {
                    "FFDGGWDSBBDMMKNN",
                    "XXQPPVSHHHXXXX",
                    "RCCSOOOX",
                    "UASXTT"
                },
                OpFrame.Gravity=>new[]
                {
                    "FDDGGDDSKDDMMN",
                    "WWPPVVSBBHHX",
                    "RRCCSOOQ",
                    "UAXSTT"
                },
                _=>throw new ArgumentOutOfRangeException(nameof(frame))
            };
            var weapon=frame switch
            {
                OpFrame.Walker=>RangeWeapon.Plasma, OpFrame.Wheeled=>RangeWeapon.MachineGun,
                _=>RangeWeapon.Laser
            };
            return new OpBlueprint(frame,hull.Select(r=>new string('.',(Width-r.Length)/2)+r),
                StockArmor(frame),weapon);
        }

        internal static OpRole Role(char key) => key switch
        {
            'X'=>OpRole.Hull,'D'=>OpRole.Engine,'G'=>OpRole.Generator,'S'=>OpRole.Shaft,
            'F'=>OpRole.Fuel,'M'=>OpRole.Magazine,'C'=>OpRole.Command,'O'=>OpRole.Helm,
            'R'=>OpRole.Radio,'A'=>OpRole.Radar,'V'=>OpRole.Vent,'B'=>OpRole.Battery,
            'P'=>OpRole.Pump,'W'=>OpRole.Workshop,'H'=>OpRole.Hospital,'Q'=>OpRole.Quarters,
            'K'=>OpRole.Hangar,'T' or 'Y'=>OpRole.Turret,'N' or 'U'=>OpRole.Gun,
            'L'=>OpRole.Feed,'I'=>OpRole.Assault,'E'=>OpRole.Engineers,'Z'=>OpRole.Scouts,
            'J'=>OpRole.Shield,'a'=>OpRole.Radio,'x'=>OpRole.Scanner,'y'=>OpRole.Suppression,
            _ when OpWeapons.For(key)!=null=>OpWeapons.For(key).Artillery ? OpRole.Turret : OpRole.Gun,
            _=>throw new ArgumentOutOfRangeException(nameof(key))
        };

        internal static MarchChassis Chassis(OpFrame frame) => frame switch
        {
            OpFrame.Gravity=>MarchChassis.Gravity, OpFrame.Walker=>MarchChassis.Walking,
            OpFrame.Wheeled=>MarchChassis.Wheeled, _=>MarchChassis.Tracked
        };

        private static readonly Modules.Catalog.ModuleDefinitionCatalog Catalog=FirstMarchCatalog.Create();

        internal static PropulsionFeatureDefinition Motor(OpFrame frame) =>
            Catalog.GetRequired(FirstMarchCatalog.DriveId(Chassis(frame)))
                .GetFeatures<PropulsionFeatureDefinition>().Single();

        public static OpPart Part(char key,OpFrame frame)
        {
            if(key=='x') return new OpPart(key,2,8200,8);
            if(key=='y') return new OpPart(key,1,1900,1);
            if(key=='a') return new OpPart(key,1,950,1);
            if(NewKeys.Contains(key)) return MountPart(key);
            if(key=='D')
            {
                var motor=Catalog.GetRequired(FirstMarchCatalog.DriveId(Chassis(frame)));
                return new OpPart(key,motor.Size.Width,(int)motor.MassKg,(int)motor.ActivePowerConsumption);
            }
            // Figures for a single bay in the operation, including its loaded
            // stores. Standard command/utility modules use their catalogue
            // mass divided across the footprint, with one shared shift.
            var (kg,load)=key switch
            {
                'X'=>(1000,0),'G'=>(12000,1),'S'=>(1000,0),'F'=>(7000,1),
                'M'=>(3250,1),'C'=>(4000,2),'O'=>(3500,2),'R'=>(6000,2),
                'A'=>(2500,2),'V'=>(7000,2),'B'=>(3000,1),'P'=>(2200,2),
                'W'=>(3000,2),'H'=>(4500,2),'Q'=>(1600,1),'K'=>(2000,2),
                'T'=>(5000,3),'Y'=>(4000,3),'N'=>(3500,3),'U'=>(1800,1),
                'L'=>(5000,4),'I'=>(3000,1),'E'=>(3500,1),'Z'=>(2000,1),
                'J'=>(5000,6),
                _=>throw new ArgumentOutOfRangeException(nameof(key))
            };
            return new OpPart(key,1,kg,load);
        }
    }
}
