using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // One gun, its own compartment, its crew and feed. Options are ammunition
    // or beam modes that fit this particular piece of equipment.
    public sealed partial class OpMount
    {
        public int Id { get; private set; }
        public int RoomId { get; private set; }
        public OpPoint Pivot { get; private set; }
        public double Length { get; private set; }
        public int Hp { get; internal set; }=100;
        public IReadOnlyList<RangeWeapon> Options { get; private set; }
        public int Capacity { get; private set; }
        public bool Light => !Artillery && Weapon==RangeWeapon.MachineGun;
        public string Report { get; internal set; }
        public RangeWeapon ReportWeapon { get; internal set; }
        public int ReportTick { get; internal set; }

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
            var list=new List<OpMount>(5);
            Posts=list.AsReadOnly();
            Roof.Install(list,Find(OpRole.Turret),TurretPivot,BarrelLength,8,
                RangeWeapon.Standard,RangeWeapon.Piercing,RangeWeapon.HighExplosive,RangeWeapon.Incendiary);
            var direct=Design!=null ? Design.BowWeapon switch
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
            if(Posts.Count>OpCommand.MaxPosts || Posts.Any(p=>p.Pivot.X<0 || p.Pivot.X>Width))
                throw new InvalidOperationException("Invalid mount position or count.");
        }
    }

    public enum OpFire { Hold, Ready, Visual, Area, Stop }
    public enum OpMode { Crew, Player, Hold, Patrol }

    public struct OpPostOrder
    {
        public OpMode Mode;
        public RangeWeapon Weapon;
        public int X, Offset, Height, Angle;
        public bool Track, Lead;

        internal bool Valid(OpMount post,int length) =>
            Mode>=OpMode.Crew && Mode<=OpMode.Patrol && (Mode!=OpMode.Patrol || post.Light) &&
            post.Options.Contains(Weapon) && X>=0 && X<=length && Height>=0 && Height<=22 &&
            Offset>=-42 && Offset<=42 && (Angle==0 || post.Artillery && Angle is 38 or 50 or 65);
    }

    // Value semantics are deliberate. Editing a preview cannot change either a
    // committed order or another station. There are no mutable array aliases.
    public partial struct OpCommand
    {
        public const int MaxPosts=5;

        public OpPostOrder GetPost(int index)=>index switch
        {
            0=>_main, 1=>_bow, 2=>_forward, 3=>_rear, 4=>_aux,
            _=>throw new ArgumentOutOfRangeException(nameof(index))
        };

        public void SetPost(int index,OpPostOrder order)
        {
            switch(index)
            {
                case 0:_main=order; break;
                case 1:_bow=order; break;
                case 2:_forward=order; break;
                case 3:_rear=order; break;
                case 4:_aux=order; break;
                default:throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        internal static OpCommand Deploy(OperationHull hull)
        {
            var result=Initial;
            if(!hull.IsFront) return result;
            result.Course=2;
            if(hull.Find(OpRole.Hangar)==null) result.Scout=ScoutOrder.Keep;
            result.Fire=OpFire.Hold;
            result.X=OpField.Length/2;
            result.Direct=hull.Bow.Weapon;
            foreach(var post in hull.Posts)
            {
                result.SetPost(post.Id,new OpPostOrder
                {
                    Weapon=post.Id==0 ? result.Shell : post.Options[0],
                    Track=true,Lead=true,X=result.X,Height=post.Artillery ? 6 : 5
                });
            }
            return result;
        }

        private bool StationsValid(OperationHull h)
        {
            if(!h.IsFront) return true;
            if(Fire<OpFire.Hold || Fire>OpFire.Stop || ScoutX<0 || ScoutX>OpField.Length) return false;
            foreach(var post in h.Posts)
                if(!GetPost(post.Id).Valid(post,OpField.Length)) return false;
            return true;
        }
    }
}
