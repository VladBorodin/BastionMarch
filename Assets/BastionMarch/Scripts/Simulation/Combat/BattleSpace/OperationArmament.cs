using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // One gun, its own compartment, its crew and feed. Options are ammunition
    // or beam modes that fit this particular piece of equipment.
    public sealed partial class OpMount
    {
        public int Id { get; private set; }=-1;
        public int RoomId { get; private set; }=-1;
        public OpPoint Pivot { get; private set; }
        public double Length { get; private set; }
        public int Hp { get; internal set; }=100;
        public IReadOnlyList<RangeWeapon> Options { get; private set; }=Array.Empty<RangeWeapon>();
        public int Capacity { get; private set; }
        public OpWeaponSpec Spec { get; private set; }
        public bool InBow => Spec?.Bow ?? (Id==1 && !_portable);
        public bool Heavy => Spec?.Heavy==true;
        public bool Light => Spec?.Light ?? (!Artillery && Weapon==RangeWeapon.MachineGun);
        public bool Intercepts => Light || Spec?.Flak==true;
        public bool UsesShells => Artillery || Spec?.Solid==true;
        public OpSignal Signature => Light || Spec?.Key is 'b' or 'e' or 'i' ? OpSignal.Light :
            UsesShells ? OpSignal.Artillery : OpSignal.Energy;
        public int RoundsPerShot => UsesShells || Light ? Spec?.Burst ?? (Artillery ? 1 : RangeArmament.Burst) : 0;
        public int Reach => ReachFor(Weapon);
        internal int ReachFor(RangeWeapon weapon) =>
            Spec?.ReachFor(weapon) ?? RangeArmament.Reach(weapon);
        public int Cost(RangeWeapon weapon)=>Spec?.Cost(weapon) ?? RangeArmament.Cost(weapon);
        public bool InGroup(OpBatteryGroup group)=>group switch
        {
            OpBatteryGroup.All=>true,
            OpBatteryGroup.Artillery=>Artillery,
            OpBatteryGroup.Direct=>!Artillery && !Intercepts,
            OpBatteryGroup.Defense=>Intercepts,
            _=>false
        };
        public string Report { get; internal set; }
        public RangeWeapon ReportWeapon { get; internal set; }
        public int ReportTick { get; internal set; }

        internal OpMount(OpWeaponSpec spec):this(spec.Artillery) => Spec=spec;

        internal void Install(List<OpMount> rack,OpRoom crew,OpPoint pivot,double length,
            int capacity,params RangeWeapon[] choices)
        {
            if(choices.Length==0 || choices.Any(w=>RangeArmament.Direct(w)==Artillery) ||
                rack.Any(p=>p.RoomId==crew.Id))
                throw new InvalidOperationException("Invalid fire control station");
            Id=rack.Count;
            RoomId=crew.Id;
            Pivot=pivot;
            Length=length;
            Capacity=capacity;
            Options=Array.AsReadOnly(choices);
            Weapon=choices[0];
            Refit();
            rack.Add(this);
        }
    }

    public sealed partial class OperationHull
    {
        public IReadOnlyList<OpMount> Posts { get; private set; }
        public int SmokeCharges { get; internal set; }=2;

        private void FitPosts()
        {
            var list=new List<OpMount>();
            Posts=list.AsReadOnly();
            if(Design?.Modern==true)
            {
                FitDrawing(list);
                return;
            }
            if(Outpost)
            {
                Roof=new OpMount(OpWeapons.For('h'));
                Roof.Install(list,Find(OpRole.Turret),TurretPivot,Roof.Spec.Barrel,Roof.Spec.Capacity,
                    RangeWeapon.HighExplosive);
                BarrelLength=Roof.Length;
            }
            else Roof.Install(list,Find(OpRole.Turret),TurretPivot,BarrelLength,8,
                RangeWeapon.Standard,RangeWeapon.Piercing,RangeWeapon.HighExplosive,RangeWeapon.Incendiary);
            var direct=Outpost ? new[]{RangeWeapon.MachineGun} : Design!=null ? Design.BowWeapon switch
            {
                RangeWeapon.MachineGun=>new[]{RangeWeapon.MachineGun},
                RangeWeapon.Plasma=>new[]{RangeWeapon.Plasma},
                _=>new[]{RangeWeapon.Laser,RangeWeapon.ContinuousLaser}
            } : IsFront ? Frame switch
            {
                OpFrame.Walker or OpFrame.Base=>new[]{RangeWeapon.Plasma},
                OpFrame.Wheeled=>new[]{RangeWeapon.MachineGun},
                OpFrame.Gravity=>new[]{RangeWeapon.Laser,RangeWeapon.ContinuousLaser},
                _=>new[]{RangeWeapon.ContinuousLaser,RangeWeapon.Laser}
            } : new[]{RangeWeapon.ContinuousLaser,RangeWeapon.Laser,RangeWeapon.Plasma,RangeWeapon.MachineGun};
            Bow.Install(list,Find(OpRole.Gun),GunPivot,GunLength,
                direct.Contains(RangeWeapon.MachineGun) ? RangeArmament.Belt : 0,direct);
            if(!IsFront) return;

            // Powered roof machine guns have their own operators, sector and belt.
            // Station 2 is always forward, the next one covers the rear.
            foreach(var room in Rooms.Where(r=>r.Role==OpRole.Gun && r.Id!=Bow.RoomId)
                .OrderByDescending(r=>r.X))
            {
                var mount=new OpMount(false);
                var axis=new OpPoint(room.Center.X,Height+.68);
                mount.Install(list,room,axis,1.94,RangeArmament.Belt,RangeWeapon.MachineGun);
                if(mount.Id==3) mount.Angle=180;
            }
            foreach(var room in Rooms.Where(r=>r.Role==OpRole.Turret && r.Id!=Roof.RoomId))
            {
                var axis=new OpPoint(room.Center.X,Height+.94);
                var mount=new OpMount(true);
                mount.Install(list,room,axis,5.45,4,RangeWeapon.Standard,RangeWeapon.HighExplosive);
            }
            if(Posts.Any(p=>p.Pivot.X<0 || p.Pivot.X>Width))
                throw new InvalidOperationException("Invalid mount position or count.");
        }

        // The layout is the persistent identity. Only complete installations own
        // a post. The order is deterministic for refits and command replays.
        private void FitDrawing(List<OpMount> list)
        {
            foreach(var room in Rooms.Where(r=>r.Role is OpRole.Turret or OpRole.Gun)
                .OrderBy(r=>r.Key=='T' ? 0 : r.Key=='N' ? 1 : 2)
                .ThenByDescending(r=>r.X).ThenBy(r=>r.Y))
            {
                var spec=OpWeapons.For(room.Key,Design.BowWeapon);
                var post=new OpMount(spec);
                var axis=spec.Bow ? new OpPoint(room.Max.X-.52,room.Center.Y) :
                    new OpPoint(room.Center.X,room.Max.Y+spec.Elevation);
                post.Install(list,room,axis,spec.Barrel,spec.Capacity,spec.Options);
                if(!post.InBow && post.Intercepts && axis.X<Width*.5) post.Angle=180;
            }

            // These aliases serve the two older sight channels. A missing
            // channel is inert, belongs to no room and is never added to Posts.
            Roof=list.FirstOrDefault(p=>p.Artillery) ?? new OpMount(true){ Hp=0 };
            Bow=list.FirstOrDefault(p=>p.InBow && !p.Artillery) ??
                list.FirstOrDefault(p=>!p.Artillery) ?? new OpMount(false){ Hp=0 };
            TurretPivot=Roof.Pivot;
            BarrelLength=Roof.Length;
            GunPivot=Bow.Pivot;
            GunLength=Bow.Length;
        }
    }

    public enum OpFire { Hold, Ready, Visual, Area, Stop }
    public enum OpMode { Crew, Player, Hold, Patrol }
    public enum OpBatteryGroup { All, Artillery, Direct, Defense }

    public struct OpPostOrder
    {
        public OpMode Mode;
        public RangeWeapon Weapon;
        public int X, Offset, Height, Angle;
        public bool Track, Lead;

        internal bool Valid(OpMount post,int length,bool fieldOps) =>
            Mode>=OpMode.Crew && Mode<=OpMode.Patrol && (Mode!=OpMode.Patrol || fieldOps || post.Intercepts) &&
            post.Options.Contains(Weapon) && X>=0 && X<=length && Height>=0 && Height<=22 &&
            Offset>=-42 && Offset<=42 && (Angle==0 || post.Artillery && Angle is 38 or 50 or 65);
    }

    // Value semantics are deliberate. Editing a preview cannot change either a
    // committed order or another station. There are no mutable array aliases.
    public partial struct OpCommand
    {
        public int PostCount => _posts?.Length ?? 0;

        public OpPostOrder GetPost(int index)
        {
            if((uint)index>=(uint)PostCount) throw new ArgumentOutOfRangeException(nameof(index));
            return _posts[index];
        }

        public void SetPost(int index,OpPostOrder order)
        {
            if((uint)index>=(uint)PostCount) throw new ArgumentOutOfRangeException(nameof(index));
            var copy=(OpPostOrder[])_posts.Clone();
            copy[index]=order;
            _posts=copy;
        }

        // One group edit replaces the array once. It preserves each sight,
        // ammunition selection and lead, and never modifies a confirmed order.
        public int SetGroup(OperationHull hull,OpBatteryGroup group,OpMode mode)
        {
            if(hull==null || !hull.IsFront || hull.Posts.Count!=PostCount ||
                mode<OpMode.Crew || mode>OpMode.Patrol) return 0;
            int changed=0;
            OpPostOrder[] copy=null;
            foreach(var post in hull.Posts)
            {
                if(!post.InGroup(group) || mode==OpMode.Patrol && !hull.FieldOps && !post.Intercepts ||
                    _posts[post.Id].Mode==mode) continue;
                copy??=(OpPostOrder[])_posts.Clone();
                copy[post.Id].Mode=mode;
                changed++;
            }
            if(copy!=null) _posts=copy;
            return changed;
        }

        internal static OpCommand Deploy(OperationHull hull)
        {
            var result=Initial;
            if(!hull.IsFront) return result;
            result.Course=2;
            if(hull.Find(OpRole.Hangar)==null || hull.Tactical && !hull.CanLaunch(result.Kit))
                result.Scout=ScoutOrder.Keep;
            result.Fire=OpFire.Hold;
            result.X=OpField.Length/2;
            result.Direct=hull.Bow.Weapon;
            result._posts=new OpPostOrder[hull.Posts.Count];
            foreach(var post in hull.Posts)
            {
                result._posts[post.Id]=new OpPostOrder
                {
                    Weapon=(post.Spec==null ? post==hull.Roof : post.Spec.Key=='T') &&
                        post.Options.Contains(result.Shell) ? result.Shell : post.Options[0],
                    Track=true,Lead=true,X=result.X,Height=post.Artillery ? 6 : 5
                };
            }
            return result;
        }

        private bool StationsValid(OperationHull h)
        {
            if(!h.IsFront) return true;
            if(Fire<OpFire.Hold || Fire>OpFire.Stop || ScoutX<0 || ScoutX>OpField.Length ||
                h.Posts.Count!=PostCount) return false;
            foreach(var post in h.Posts)
                if(!GetPost(post.Id).Valid(post,OpField.Length,h.FieldOps)) return false;
            return true;
        }
    }
}
