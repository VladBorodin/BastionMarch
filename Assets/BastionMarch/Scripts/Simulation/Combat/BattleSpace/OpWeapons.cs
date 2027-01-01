using System.Collections.Generic;
using static BastionMarch.Simulation.Combat.RangeWeapon;

namespace BastionMarch.Simulation.Combat
{
    // Equipment describes a mount. Flight, payloads and ammunition remain the
    // responsibility of the existing firing, stores and ballistics code.
    public sealed class OpWeaponSpec
    {
        public char Key { get; }
        public int Width { get; }
        public int Height { get; }
        public bool Bow { get; }
        public bool Turret { get; }
        public bool Heavy { get; }
        public bool RequiresAutoFeed => Key=='t';
        public bool Rocket { get; }
        public bool Rotary { get; }
        public bool Flak { get; }
        public bool Solid { get; }
        public bool Light => !Solid && _options[0]==MachineGun;
        public bool Artillery => !RangeArmament.Direct(_options[0]);
        public bool Energy => RangeArmament.Cost(_options[0])>0;
        public int Capacity { get; }
        public int Reload { get; }
        public int PowerPercent { get; }
        public int EnergyPercent { get; }
        public int Burst { get; }
        public double Barrel { get; }
        public double Elevation { get; }
        public double Radius => Width switch
        {
            1=>Turret ? 1.24 : .96, 2=>1.94, 4=>2.65, _=>3.8
        };
        public int MassKg { get; }
        public int Demand { get; }
        private readonly RangeWeapon[] _options;
        public RangeWeapon[] Options => (RangeWeapon[])_options.Clone();
        public int ReachFor(RangeWeapon weapon)=>Solid ? Heavy ? 1800 : 1400 : RangeArmament.Reach(weapon);
        public int Cost(RangeWeapon weapon)=>(RangeArmament.Cost(weapon)*EnergyPercent+99)/100;
        internal bool MainCalibre => Key=='T' || Heavy;

        // Interval between two launches with rounds already at the gun.
        // A trip to the magazine, cooling or a change of aim can extend it.
        public int ReloadDelay(RangeWeapon weapon)=>
            Reload+(Solid && !Rotary ? 3 : BaseDelay(weapon,MainCalibre));

        internal static int BaseDelay(RangeWeapon weapon,bool main)=>
            !RangeArmament.Direct(weapon) ? main ? 4 : 5 :
            weapon switch { Plasma=>4, Laser=>3, _=>1 };

        internal OpWeaponSpec(char key,int width,int tonnes,int power,double length,double elevation,
            RangeWeapon[] options,int capacity=0,int damage=100,int reload=0,int energy=100,
            int height=1,bool bow=false,bool turret=false,bool heavy=false,bool rocket=false,
            bool rotary=false,bool flak=false,bool solid=false,int burst=1)
        {
            Key=key; Width=width; Height=height; MassKg=tonnes*1000; Demand=power;
            Barrel=length; Elevation=elevation; _options=options; Capacity=capacity;
            PowerPercent=damage; Reload=reload; EnergyPercent=energy;
            Bow=bow; Turret=turret; Heavy=heavy; Rocket=rocket; Rotary=rotary; Flak=flak;
            Solid=solid; Burst=burst;
        }
    }

    public static class OpWeapons
    {
        private static readonly RangeWeapon[] Guns={Standard,Piercing,HighExplosive,Incendiary};
        private static readonly RangeWeapon[] DirectGun={MachineGun};
        private static readonly RangeWeapon[] Ray={Laser,ContinuousLaser};
        private static readonly RangeWeapon[] Torch={Plasma};
        private static readonly RangeWeapon[] Bomb={HighExplosive};
        private static readonly Dictionary<char,OpWeaponSpec> Types=new();
        static OpWeapons()
        {
            void Add(OpWeaponSpec gun)=>Types.Add(gun.Key,gun);
            Add(new('T',2,10,3,7.8,1.1,Guns,8,turret:true));
            Add(new('Y',2,8,3,5.45,.94,new[]{Standard,HighExplosive},4,82,turret:true));
            Add(new('N',1,4,3,4.5,0,Ray,bow:true));
            Add(new('U',1,2,1,1.94,.68,DirectGun,72,burst:6));
            Add(new('b',1,4,3,3.8,.87,DirectGun,6,78,turret:true,solid:true));
            Add(new('c',2,12,5,5.5,1.04,DirectGun,4,125,turret:true,solid:true));
            Add(new('d',1,4,4,2.7,.86,DirectGun,96,165,turret:true,rotary:true,burst:12));
            Add(new('e',2,9,6,4.2,1,DirectGun,12,155,turret:true,rotary:true,solid:true,burst:3));
            Add(new('f',2,10,8,4.7,1,Ray,turret:true));
            Add(new('g',2,11,9,4.1,1,Torch,turret:true));
            Add(new('h',1,3,2,2.2,.72,Bomb,3,55,1));
            Add(new('i',1,4,3,3,.83,DirectGun,8,60,flak:true,solid:true,burst:2));
            Add(new('j',1,5,7,2.3,.74,new[]{Laser},damage:60,energy:65,flak:true));
            Add(new('k',2,10,4,4.8,0,DirectGun,4,125,bow:true,solid:true));
            Add(new('l',2,10,6,4.3,0,Ray,damage:120,energy:125,bow:true));
            Add(new('m',2,12,7,4.6,0,Torch,damage:125,energy:130,bow:true));
            Add(new('n',2,13,5,5,0,DirectGun,12,160,bow:true,rotary:true,solid:true,burst:3));
            Add(new('o',2,13,4,6,0,Guns,5,110,bow:true));
            Add(new('p',4,28,8,7.4,0,DirectGun,2,220,3,bow:true,solid:true,heavy:true));
            Add(new('q',6,45,11,9.3,0,Guns,2,305,5,bow:true,heavy:true));
            Add(new('r',4,24,16,6.6,0,Ray,damage:215,energy:225,bow:true,heavy:true));
            Add(new('s',4,29,18,6.4,0,Torch,damage:230,energy:240,bow:true,heavy:true));
            Add(new('t',6,62,15,12.7,1.58,Guns,2,340,6,turret:true,heavy:true));
            Add(new('u',2,9,4,3.5,.9,Bomb,4,95,1,rocket:true));
            Add(new('v',1,14,5,1.9,.45,Bomb,1,165,3,height:3,rocket:true));
            Add(new('w',2,32,8,2.4,.53,Bomb,2,245,5,height:3,rocket:true,heavy:true));
        }

        private static readonly OpWeaponSpec BeltBow=new('N',1,4,3,3.8,0,DirectGun,72,bow:true,burst:6);
        private static readonly OpWeaponSpec PlasmaBow=new('N',1,4,3,4.2,0,Torch,bow:true);
        public static OpWeaponSpec For(char key)=>Types.TryGetValue(key,out var spec) ? spec : null;
        public static OpWeaponSpec For(char key,RangeWeapon bowWeapon) =>
            key!='N' ? For(key) : bowWeapon switch
            {
                MachineGun=>BeltBow, Plasma=>PlasmaBow, _=>For(key)
            };
    }
}
