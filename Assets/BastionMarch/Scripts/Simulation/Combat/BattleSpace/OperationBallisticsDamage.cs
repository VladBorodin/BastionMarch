using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    // One resolution. The summary owns numbers, not live references to
    // mutable rooms or plates. Its budget includes the two side portions.
    public readonly struct OpStrike
    {
        public OpMark Mark { get; }
        public bool Penetrated { get; }
        public bool ThroughHole { get; }
        public int RoomId { get; }
        public int Damage { get; }
        public int ArmorDamage { get; }
        public int WallDamage { get; }
        public int GearDamage { get; }
        public int SealDamage { get; }
        public int Energy { get; }
        public int Absorbed { get; }
        public bool StoppedByShield => Absorbed>0 && Absorbed==Energy;
        public int Unspent => Energy-Absorbed-Damage-ArmorDamage-WallDamage-GearDamage-SealDamage;
        public OpPoint InternalEnd { get; }
        public OpPoint Reflection { get; }

        internal OpStrike(OpMark mark,bool penetrated,bool through,int id,int damage,int armor,
            int wall,int gear,int seal,int energy,OpPoint end,OpPoint reflection,int absorbed=0)
        {
            Mark=mark;
            Penetrated=penetrated;
            ThroughHole=through;
            RoomId=id;
            Damage=damage;
            ArmorDamage=armor;
            WallDamage=wall;
            GearDamage=gear;
            SealDamage=seal;
            Energy=energy;
            Absorbed=absorbed;
            InternalEnd=end;
            Reflection=reflection;
        }
    }

    public static partial class OperationBallistics
    {
        // Only the phase owner calls Apply, after ordering contacts from all
        // launches. A copy of the contact shares its single-use receipt.
        public static OpStrike Apply(OperationHull target,OpContact hit,RangeWeapon weapon)
        {
            var receipt=hit.Record;
            if (receipt==null || !ReferenceEquals(target,receipt.Hull) || weapon!=receipt.Weapon)
                throw new ArgumentException("Expected a confirmed hit on this hull with the launched weapon.");
            if (receipt.Applied.HasValue) return receipt.Applied.Value;
            if (receipt.Tick!=target.Tick)
                throw new InvalidOperationException("The phase of contact has ended.");
            int absorbed=receipt.Absorbed;
            if(receipt.Fields!=null) hit=receipt.Fields.Commit(weapon,out absorbed);
            var result=!hit.Hit || hit.Part==OpRole.Shield
                ? new OpStrike(OpMark.Dent,false,false,-1,0,0,0,0,0,Payload(weapon),hit.Local,default,absorbed)
                : new Impact(target,weapon).Resolve(hit,absorbed);
            receipt.Applied=result;
            return result;
        }

        private sealed partial class Impact
        {
            private readonly OperationHull _hull;
            private readonly RangeWeapon _weapon;
            private readonly bool _thermal;
            private int _armor,_wall,_gear,_seal,_room=-1;
            private OpMark _mark;
            private bool _penetrated,_through;
            private OpPoint _end;

            private sealed class Dose
            {
                internal OpRoom Room;
                internal int Damage,Fire;
            }
            private readonly List<Dose> _doses=new(4);

            internal Impact(OperationHull hull,RangeWeapon weapon)
            {
                _hull=hull;
                _weapon=weapon;
                _thermal=weapon is RangeWeapon.Incendiary or RangeWeapon.Plasma or
                    RangeWeapon.Laser or RangeWeapon.ContinuousLaser;
            }

            internal OpStrike Resolve(OpContact hit,int absorbed)
            {
                int budget=Payload(_weapon);
                int units=budget-absorbed;
                _end=hit.Local;
                var point=hit.Local;
                int panel=hit.PanelId;
                if (hit.Part!=OpRole.Hull)
                {
                    units=Equipment(hit,units);
                    if (units>0 && NextPanel(point,hit.Direction,true,out var entry,out int plate))
                    {
                        int intercepted=AfterFixture(hit,entry,units);
                        absorbed+=intercepted;
                        units-=intercepted;
                        point=entry;
                        panel=plate;
                    }
                }
                if (panel>=0 && units>0)
                {
                    var p=_hull.Panels[panel];
                    int side=_weapon switch
                    {
                        RangeWeapon.Plasma=>Math.Min(units/4,28),
                        RangeWeapon.HighExplosive=>Math.Min(units/4,38),
                        _=>0
                    };
                    _room=p.RoomId;
                    _end=point;
                    Surface(p,point,hit.Direction,units-2*side,true);
                    if (side>0)
                    {
                        Fan(p,point,p.Start,side);
                        Fan(p,point,p.End,side);
                    }
                }

                // Several fragments can reach one room. Deduct its actual
                // loss once so the crew is not wounded once per fragment.
                int total=0;
                foreach (var dose in _doses)
                {
                    var room=dose.Room;
                    _hull.Damage(room,dose.Damage,dose.Fire);
                    _hull.Note("op.module",room.Id,dose.Damage);
                    total+=dose.Damage;
                }
                return new OpStrike(_mark,_penetrated,_through,_room,total,_armor,_wall,_gear,_seal,
                    budget,_end,_reflection,absorbed);
            }

            private int Equipment(OpContact hit,int units)
            {
                // A fixture in front of a plate spends part of the incoming
                // budget. The rest can only travel further along this ray.
                var mount=hit.StationId>=2 ? _hull.Posts[hit.StationId] : null;
                var room=mount==null ? _hull.Find(hit.Part) : _hull.Rooms[mount.RoomId];
                if (hit.Part==OpRole.Engine)
                {
                    foreach (var other in _hull.Rooms)
                        if (other.Role==OpRole.Engine &&
                            Math.Abs(hit.Local.X-other.Center.X)<Math.Abs(hit.Local.X-room.Center.X))
                            room=other;
                }
                _room=room.Id;
                _mark=_thermal ? OpMark.Melt : _weapon==RangeWeapon.HighExplosive ?
                    OpMark.Blast : _weapon==RangeWeapon.MachineGun ? OpMark.Scratch : OpMark.Dent;
                int loss=Math.Max(1,units*(hit.Part==OpRole.Engine ? 3 : 2)/5);
                if (mount!=null)
                {
                    _gear=Math.Min(loss,mount.Hp);
                    mount.Hp-=_gear;
                }
                else switch (hit.Part)
                {
                    case OpRole.Turret:
                        _gear=Math.Min(loss,_hull.TurretHp);
                        _hull.TurretHp-=_gear;
                        break;
                    case OpRole.Gun:
                        _gear=Math.Min(loss,_hull.GunHp);
                        _hull.GunHp-=_gear;
                        break;
                    case OpRole.Engine:
                        _gear=Math.Min(loss,_hull.DriveHp);
                        _hull.DriveHp-=_gear;
                        break;
                    case OpRole.Radio:
                        // The aerial is part of the signal equipment. There
                        // is no second HP bar for the same radio module.
                        int radio=Reserve(room,loss,0);
                        _hull.Note("op.gear",_room,radio);
                        EquipmentScar(hit);
                        return units-radio;
                }
                _hull.Note("op.gear",_room,_gear);
                EquipmentScar(hit);
                return units-_gear;
            }

            private void EquipmentScar(OpContact hit)
            {
                _hull.Scar(new OpScar
                {
                    RoomId=_room,Point=hit.Local,Direction=hit.Direction,Mark=_mark,
                    Weapon=_weapon,Size=Radius(),Heat=Heat(0),External=true,
                    StationId=hit.StationId,Surface=hit.Surface,SurfacePoint=hit.SurfacePoint,
                    SurfaceDirection=hit.SurfaceDirection,SurfaceNormal=hit.SurfaceNormal,
                    SurfaceDepth=hit.SurfaceDepth
                });
            }

            // Pressure and plasma spread only around a shared edge inside
            // the affected radius. A missing neighbour wastes its share.
            private void Fan(OpPanel source,OpPoint contact,OpPoint seam,int units)
            {
                double radius=_weapon==RangeWeapon.Plasma ? 3 : 4;
                double available=radius-(contact-seam).Length;
                if (available<=0) return;
                foreach (var panel in _hull.Panels)
                {
                    if (panel==source) continue;
                    OpPoint end;
                    if ((panel.Start-seam).Length<Epsilon) end=panel.End;
                    else if ((panel.End-seam).Length<Epsilon) end=panel.Start;
                    else continue;
                    double extent=Math.Min((end-seam).Length,available);
                    var point=seam+.5*extent*(end-seam).Unit;
                    int share=(int)Math.Floor(units*available/radius);
                    if (share>0) Surface(panel,point,-panel.Normal,share,false);
                    return;
                }
            }

            private int Reserve(OpRoom room,int amount,int fire)
            {
                var dose=_doses.Find(d=>d.Room==room);
                int actual=Math.Min(room.Hp-(dose?.Damage ?? 0),amount);
                if (actual<=0) return 0;
                if (dose==null) _doses.Add(dose=new Dose { Room=room });
                dose.Damage+=actual;
                dose.Fire=Math.Max(dose.Fire,fire);
                if (_thermal) room.Heat=Math.Min(100,room.Heat+actual*2);
                return actual;
            }

            private void Scar(int panel,int room,OpPoint point,OpPoint direction,
                OpMark mark,double heat,double size,bool external)
            {
                _hull.Scar(new OpScar
                {
                    PanelId=panel,RoomId=room,Point=point,Direction=direction,
                    Mark=mark,Weapon=_weapon,Size=size,Heat=heat,External=external
                });
            }

            private double Radius() => _weapon switch
            {
                RangeWeapon.MachineGun => .074,
                RangeWeapon.Laser => .17,
                RangeWeapon.ContinuousLaser => .13,
                RangeWeapon.Plasma => .43,
                RangeWeapon.HighExplosive => .48,
                RangeWeapon.Piercing => .19,
                _ => .235
            };

            private double Heat(double previous) => Math.Min(100,previous+(_weapon switch
            {
                RangeWeapon.Plasma => 100,
                RangeWeapon.Incendiary => 73,
                RangeWeapon.Laser => 63,
                RangeWeapon.ContinuousLaser => 41,
                RangeWeapon.HighExplosive => 39,
                RangeWeapon.MachineGun => 4,
                _ => 18
            }));
        }
    }
}
