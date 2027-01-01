using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum OpGarrison { Redoubt, Outpost, Guard }

    public sealed partial class OpBlueprint
    {
        private OpReview _tacticalReview;

        // A separate projection leaves the recorded D1-D3 route budgets
        // intact. The garage uses exactly the same fit as deployment.
        public OpReview TacticalReview()
        {
            if(_tacticalReview==null)
            {
                OperationHull.Evaluate(this,out var review,true);
                _tacticalReview=review;
            }
            return _tacticalReview;
        }

        public OperationHull BuildTactical()
        {
            var hull=OperationHull.Evaluate(this,out var review,true);
            _tacticalReview=review;
            return hull ?? throw new InvalidOperationException("Invalid design: "+
                review.Issues.First(i=>i.Severity==2).Code);
        }

        public static OpBlueprint Flagship(OpFrame frame)
        {
            if(frame!=OpFrame.Tracked)
            {
                var fit=Exhibition(frame);
                if(frame==OpFrame.Wheeled) return fit;
                // Keep a return reserve after a moving engagement at the base.
                var rows=fit.Rows.ToArray();
                int armor=fit.Armor;
                if(frame==OpFrame.Walker)
                {
                    rows[0]=rows[0].Replace("XFDD","FFDD");
                    armor-=4;
                }
                else if(frame==OpFrame.Gravity)
                {
                    rows[0]=rows[0].Replace(".FDD","FFDD");
                    // The beams alone cannot answer a salvo on the far bank.
                    rows[3]=rows[3].Replace(".UAXSff","UAuuSff");
                }
                return new OpBlueprint(frame,rows,armor,fit.BowWeapon,fit.Paint,"",true);
            }
            return new OpBlueprint(frame,new[]
            {
                "..DFFFXDXGGGDXXSBBKKDyMMMMDkk",
                "...XJJXEWXXPPXXSVVHHXZLXXXUX",
                ".....hXQQXCCCCXSXxxQQXXiXX",
                ".......abRXXOOXSXXXXcc",
                "..........AXTTXSXd"
            },48,RangeWeapon.Laser,3,"",true);
        }
    }

    public sealed partial class OperationHull
    {
        public bool Tactical { get; private set; }
        public bool FieldOps { get; internal set; }
        public bool Outpost { get; }
        internal static OperationHull BorderPost()=>new(OpFrame.Base,true,true,null,null,true);

        // Only valid fitted hulls enter simulation. This is also used for
        // an existing opponent on the first refit of a legacy campaign.
        internal void EnableTactics()
        {
            if(Tactical) return;
            Tactical=true;
            InitSectors();
            InitPatrol();
        }

        public double TravelSpeed(ConvoyRoute road)=>TravelSpeed(road,SpeedLimit);
        internal double TravelSpeed(ConvoyRoute road,double limit)=>Stationary ? 0 :
            (double)ConvoyMobility.Speed(Chassis,road)*
            Math.Max(.05,limit/(double)ConvoyMobility.Cruise(Chassis));

        public double AvailableHorsePower
        {
            get
            {
                if(!Traction || Fuel<=0) return 0;
                return HealthyDrives*DriveHp*.01*OpBlueprint.Motor(Frame).HorsePower;
            }
        }

        // Catalogue gear ratios at full design load (10 HP/t). Spare
        // traction improves speed with diminishing returns up to gearing.
        private double SpeedForPower(double horsepower)
        {
            if(horsepower<=0 || MassKg<=0 || Stationary) return 0;
            double fullLoad=Frame switch
            {
                OpFrame.Wheeled=>11.25, OpFrame.Tracked=>6.10,
                _=>(double)ConvoyMobility.Cruise(Chassis)
            };
            double load=horsepower*FirstMarchBattery.KilogramsPerHorsePower/MassKg;
            return fullLoad*Math.Min(1.40,Math.Sqrt(load));
        }

        private double HealthyDrives
        {
            get
            {
                double available=0;
                foreach(var room in Rooms)
                    if(room.Role==OpRole.Engine && room.Active && Crew.CanWork(room.Id))
                        available+=(double)room.Hp/room.MaxHp;
                return available;
            }
        }
        private double LoadedCruise=>SpeedForPower((double)CapacityKg/FirstMarchBattery.KilogramsPerHorsePower);
    }

    public sealed partial class OperationRun
    {
        private bool _mobilized;
        private bool _visitedBase;
        public OpGarrison Garrison { get; private set; }
        public bool CanSetGarrison=>Player.Tactical && Stage==OpStage.Map && !_visitedBase && !BaseGone;

        public static OperationRun Sortie(OpBlueprint design,int seed=71,bool training=false)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var run=new OperationRun(design.Frame,seed,true,true,design,true);
            run.Exercise=training;
            return run;
        }

        // BM4 archives still replay instant launches. Only new expeditions
        // opt into the physical gate and field encounter rules.
        public static OperationRun FieldSortie(OpBlueprint design,int seed=71,bool training=false)
        {
            var run=Sortie(design,seed,training);
            run.StartFieldOps();
            return run;
        }

        private void StartFieldOps()
        {
            Player.FieldOps=_patrol.FieldOps=_redoubt.FieldOps=true;
        }

        private void StartTactics()
        {
            Player.EnableTactics();
            _patrol.EnableTactics();
            _redoubt.EnableTactics();
        }

        // Scenario choice, locked on the first departure to the site.
        // Retreat must never respawn its garrison or replenish its stores.
        public bool SetGarrison(OpGarrison choice)
        {
            if(!CanSetGarrison || choice==Garrison || choice<OpGarrison.Redoubt || choice>OpGarrison.Guard)
                return false;
            Garrison=choice;
            _redoubt=choice==OpGarrison.Redoubt ? OperationHull.Front(OpFrame.Base) : OperationHull.BorderPost();
            _redoubt.EnableTactics();
            _redoubt.FieldOps=Player.FieldOps;
            Record(15,(int)choice);
            return true;
        }
    }
}
