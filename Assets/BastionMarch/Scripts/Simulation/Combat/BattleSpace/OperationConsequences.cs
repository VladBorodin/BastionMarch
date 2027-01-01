using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationHull
    {
        public OpMount Roof { get; private set; }=new(true);
        public OpMount Bow { get; private set; }=new(false);
        private int[] _smoke,_fire;
        private int _leak;
        public bool Working(OpRole role)
        {
            if(Design!=null)
            {
                foreach(var post in _rooms)
                    if(post.Role==role && Crew.CanWork(post.Id)) return true;
                return false;
            }
            var room=Find(role);
            return room!=null && room.Active && Crew.CanWork(room.Id);
        }
        public bool RadioOnline => Powered && Working(OpRole.Radio);
        public bool Traction => !Stationary && DriveHp>0 &&
            _rooms.Exists(r=>r.Role==OpRole.Engine && r.Active && Crew.CanWork(r.Id));
        public double SpeedLimit
        {
            get
            {
                if(!Traction || Fuel==0) return 0;
                if(!Powered || !Working(OpRole.Helm) || !Working(OpRole.Command)) return 1.2;
                if(Tactical) return SpeedForPower(AvailableHorsePower);
                return Cruise*DriveHp*.01*HealthyDrives/_rooms.Count(r=>r.Role==OpRole.Engine);
            }
        }
        public bool CanLeave => SpeedLimit>0 && Crew.Alive>0;
        public int Integrity => 100*_rooms.Sum(r=>r.Hp)/_rooms.Sum(r=>r.MaxHp);
        public int Protection => 100*_panels.Sum(p=>p.Hp)/_panels.Sum(p=>p.MaxHp);
        public int Openings => _scars.Count(s=>s.Open && s.External);
        public bool Safe => Fuse==0 && !_rooms.Exists(r=>r.Fire>0) && Crew.Severe==0;
        public int MobilityCost(double speed)
        {
            if(Stationary) return 0;
            return (int)Math.Ceiling(30+(FuelRate-30)*Math.Min(1,Math.Abs(speed)/Cruise));
        }

        // This is called by the single confirmed battle clock, never by a render sample.
        internal void BeginStep()
        {
            Tick++;
            if(_events.Count>800) _events.RemoveRange(0,200);
            bool vent=Powered && Working(OpRole.Vent);
            int loss=vent ? 9 : 5;
            foreach(var scar in _scars) scar.Heat=Math.Max(0,scar.Heat-loss);
            foreach(var panel in _panels) panel.Heat=Math.Max(0,panel.Heat-loss);
            foreach(var room in _rooms) room.Heat=Math.Max(0,room.Heat-loss);
            foreach(var post in Posts) post.Cycle(vent);
            if(Shields.Count>0) OpenShieldBudget();
            else if(AllCircuits && Working(OpRole.Battery))
                Charge=Math.Min(RangeArmament.Capacity,Charge+RangeArmament.Recharge);
        }

        internal void EndStep()
        {
            _smoke ??= new int[_rooms.Count];
            _fire ??= new int[_rooms.Count];
            if(Tactical) SprayFoam();
            bool vent=Powered && Working(OpRole.Vent);
            foreach(var r in _rooms)
            {
                _fire[r.Id]=r.Fire;
                _smoke[r.Id]=Math.Max(0,r.Smoke-(vent ? 2 : 1));
                if(r.Heat>=75 && r.Hp>0 && r.Fire==0) _fire[r.Id]=Math.Max(3,r.Fire);
                if(r.Fire>0) _smoke[r.Id]=Math.Min(8,Math.Max(_smoke[r.Id],r.Fire+2));
            }
            // Read only last phase's neighbours. Each distinct boundary is crossed at most once.
            foreach(var r in _rooms)
            {
                int limit=1;
                foreach(var next in Neighbors(r.Id,true))
                {
                    _smoke[next.Id]=Math.Max(_smoke[next.Id],r.Smoke-(vent ? 4 : 3));
                    if(!Tactical && limit>0 && r.Fire>=5 && next.Hp>0 && next.Fire==0 &&
                        !Crew.CanContain(r.Id))
                    {
                        _fire[next.Id]=Math.Max(3,_fire[next.Id]);
                        limit--;
                    }
                }
            }
            foreach(var r in _rooms)
            {
                if(r.Fire==0 && _fire[r.Id]>0) Note("spread",r.Id,_fire[r.Id]);
                if(r.Smoke<4 && _smoke[r.Id]>=4) Note("smoke",r.Id,_smoke[r.Id]);
                int damage=r.Fire;
                r.Fire=_fire[r.Id];
                r.Smoke=_smoke[r.Id];
                if(damage>0)
                {
                    Damage(r,damage);
                    r.Heat=Math.Min(70,r.Heat+damage);
                    if(r.Hp==0 || Tick%3==0) r.Fire=Math.Max(0,r.Fire-1);
                }
            }

            if(Design!=null)
            {
                AdvanceStores();
                if(Tactical) SpreadUncontainedFire();
                if(Shields.Count>0) RecoverShields();
                return;
            }
            var depot=Find(OpRole.Magazine);
            Leak(Find(OpRole.Fuel));
            if(Fuse>0 && Shells>0) depot.Fire=Math.Max(1,depot.Fire);
            bool pending=Fuse>0;
            Crew.Advance();
            if(Tactical) SpreadUncontainedFire();
            if(Shells<=0) Fuse=Cooling=0;
            else if(pending)
            {
                if(Fuse>0 && --Fuse==0)
                {
                    int amount=Shells;
                    Shells=Belts=Cooling=0;
                    Detonate(depot,amount);
                }
            }
            else if(depot.Fire>0 || depot.Hp==0)
            {
                Fuse=4;
                Note("fuse",depot.Id,Fuse);
            }
        }

        private void Detonate(OpRoom depot,int amount)
        {
            Note("blast",depot.Id,amount);
            Damage(depot,depot.Hp,6);
            depot.Smoke=8;
            var center=depot.Center;
            int impulse=Math.Min(125,22+amount*3);
            foreach(var wall in _walls)
            {
                if(wall.A!=depot.Id && wall.B!=depot.Id) continue;
                var neighbor=_rooms[wall.A==depot.Id ? wall.B : wall.A];
                int residual=Math.Max(0,impulse-(wall.Permeable ? wall.Hp/2 : wall.Hp));
                wall.Hp=Math.Max(0,wall.Hp-impulse);
                if(residual==0) continue;
                Damage(neighbor,residual,4);
                neighbor.Smoke=8;
                neighbor.Heat=80;
            }
            Scar(new OpScar{RoomId=depot.Id,Mark=OpMark.Blast,Point=center,Size=1.6,Heat=100,
                Direction=new OpPoint(0,1)});
            foreach(var p in _panels.Where(p=>p.RoomId==depot.Id))
            {
                p.Hp=Math.Max(0,p.Hp-impulse);
                p.Heat=100;
                Scar(new OpScar{PanelId=p.Id,RoomId=depot.Id,Mark=p.Hp>0 ? OpMark.Blast : OpMark.Hole,
                    Point=(p.Start+p.End)*.5,Size=1.2,Heat=100,Direction=p.Normal,External=true});
            }
        }

        internal void Travel(int fuel,int duration)
        {
            _shieldHits?.Clear();
            foreach(var field in Shields) field.Stow();
            SpendFuel(fuel);
            if(duration>0) Crew.RestOnMarch();
            int loss=Math.Min(100,5*duration);
            foreach(var s in _scars) s.Heat=Math.Max(0,s.Heat-loss);
            foreach(var p in _panels) p.Heat=Math.Max(0,p.Heat-loss);
            foreach(var r in _rooms)
            {
                r.Heat=Math.Max(0,r.Heat-loss);
                r.Smoke=Math.Max(0,r.Smoke-duration);
            }
            foreach(var post in Posts) post.Rest();
        }

        internal void Service()
        {
            RenewLifts();
            foreach(var r in _rooms) { r.Hp=r.MaxHp; r.Smoke=r.Fire=0; r.Heat=0; }
            foreach(var w in _walls) { w.Hp=w.MaxHp; w.Closed=false; }
            foreach(var p in _panels) { p.Hp=p.MaxHp; p.Heat=0; }
            // Leave welds and discolouration as the vehicle's service record.
            foreach(var s in _scars)
            {
                s.Heat=0;
                s.Seal=0;
                if(s.Mark==OpMark.Hole) s.Mark=OpMark.Patch;
            }
            DriveHp=100;
            Fuel=FuelLimit;
            Shells=ShellLimit;
            Belts=BeltLimit;
            Charge=120;
            Seals=SealLimit;
            Kits=KitLimit;
            Priority=-1;
            Emergency=OpOrder.Auto;
            Alarm=false;
            _burningWatches=null;
            _foamTick=null;
            Fuse=Cooling=_leak=0;
            if(Design!=null) InitializeLogistics();
            SmokeCharges=2;
            foreach(var post in Posts) post.Refit();
            Crew.Home();
            Note("service");
        }
    }

    public sealed partial class OpMount
    {
        public bool Artillery { get; }
        public int Loaded { get; internal set; }
        public int Delay { get; internal set; }
        public int Heat { get; internal set; }
        public int Fired { get; internal set; }
        public double Angle { get; internal set; }
        public string Status { get; internal set; }="hold";
        public int Deployment { get; internal set; }
        public const int DeploymentPhases=2;
        public RangeWeapon Weapon { get; internal set; }
        public double Traverse { get; internal set; }
        internal int Feeding;
        internal OpMount(bool artillery)
        {
            Artillery=artillery;
            Weapon=artillery ? RangeWeapon.Standard : RangeWeapon.ContinuousLaser;
            Angle=artillery ? 38 : 0;
            Refit();
        }
        internal void Cycle(bool vent)
        {
            if(Delay>0) Delay--;
            Heat=Math.Max(0,Heat-(vent ? RangeArmament.Cooling : 4));
        }
        internal void Rest()
        {
            Delivery=default;
            Heat=Delay=0;
            Deployment=0;
            Status="hold";
            Report=null;
            ReportTick=0;
        }
        internal void Refit()
        {
            Rest();
            Feeding=0;
            Hp=100;
            Loaded=Capacity;
        }
    }
}
