using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    internal readonly struct OpFieldCrossing
    {
        internal readonly OpShield Shield;
        internal readonly OpContact Hit;
        internal OpFieldCrossing(OpShield shield,OpContact hit)
        {
            Shield=shield;
            Hit=hit;
        }
    }

    // One segment never charges a shield twice at a corner. Distinct fields
    // are independent contacts even when they occupy the same plane.
    internal sealed class OpShieldPath
    {
        private readonly OpContact _body;
        internal readonly List<OpFieldCrossing> Entries=new(4);
        internal OpShieldPath(OpContact body) => _body=body;

        internal OpContact Preview(RangeWeapon weapon) => Resolve(weapon,false,out _);
        internal OpContact Commit(RangeWeapon weapon,out int absorbed) => Resolve(weapon,true,out absorbed);

        private OpContact Resolve(RangeWeapon weapon,bool commit,out int absorbed)
        {
            int amount=OperationBallistics.Payload(weapon);
            absorbed=0;
            foreach(var entry in Entries)
            {
                absorbed+=entry.Shield.Absorb(entry.Hit,weapon,amount-absorbed,commit);
                if(absorbed==amount) return entry.Hit;
            }
            // The one-segment inspection API exposes unspent energy if a
            // field was crossed without a hull hit. Live flights below carry
            // that remainder into the next phase.
            return _body.Hit ? _body : Entries[0].Hit;
        }
    }

    public static partial class OperationBallistics
    {
        internal static int Payload(RangeWeapon weapon)
        {
            var profile=RangeImpactResolver.Profile(weapon);
            return (int)(profile.KineticUnits+profile.ExplosiveUnits+profile.ThermalUnits);
        }

        internal static OpShieldPath FieldsAlong(OpTrajectory shot,int age,OpPose pose,OpContact body)
        {
            OpShieldPath path=null;
            foreach(var field in pose.Hull.Shields)
            {
                if(!field.Active) continue;
                var sweep=new Sweep(shot,age,pose);
                sweep.ScanShield(field);
                if(!sweep.Hit) continue;
                var hit=sweep.Contact(shot,age,pose);
                if(hit.PathTime>body.PathTime || body.HitCover && hit.PathTime>=body.PathTime ||
                    age>0 && hit.PathTime<=age+1e-10) continue;
                if(field.Absorb(hit,shot.Weapon,Payload(shot.Weapon),false)==0) continue;
                path??=new OpShieldPath(body);
                path.Entries.Add(new OpFieldCrossing(field,hit));
            }
            path?.Entries.Sort((a,b)=>a.Hit.PathTime!=b.Hit.PathTime ?
                a.Hit.PathTime.CompareTo(b.Hit.PathTime) : a.Shield.RoomId.CompareTo(b.Shield.RoomId));
            return path;
        }

        private partial struct Sweep
        {
            internal Sweep(OpPoint from,OpPoint to) : this()
            {
                _origin=from;
                _velocity=to-from;
                _limit=1;
                _incidence=_panel=_station=-1;
            }

            internal double Fraction => _limit;
            internal OpPoint Face => _normal;

            internal void ScanShield(OpShield field)
            {
                if(field.Side==OpShieldSide.Global)
                {
                    Box(field.Start,field.End,OpRole.Shield,-1);
                    return;
                }
                var normal=field.Side switch
                {
                    OpShieldSide.Front=>new OpPoint(1,0),
                    OpShieldSide.Rear=>new OpPoint(-1,0),
                    OpShieldSide.Top=>new OpPoint(0,1),
                    _=>new OpPoint(0,-1)
                };
                Test(field.Start,field.End,normal,OpRole.Shield,-1);
            }
        }

        // A barrel can protrude past an otherwise intact shield. The first
        // hit still scars the barrel, but its residual ray must enter the
        // field before reaching the plate behind the mount.
        private sealed partial class Impact
        {
            private int AfterFixture(OpContact hit,OpPoint plate,int incoming)
            {
                List<(double fraction,OpShield emitter,OpPoint normal)> crossings=null;
                foreach(var field in _hull.Shields)
                {
                    if(!field.Active) continue;
                    var path=new Sweep(hit.Local,plate);
                    path.ScanShield(field);
                    if(!path.Hit || path.Fraction<=1e-10) continue;
                    crossings??=new();
                    crossings.Add((path.Fraction,field,path.Face));
                }
                if(crossings==null) return 0;
                int absorbed=0;
                foreach(var (fraction,field,normal) in crossings.OrderBy(c=>c.fraction))
                {
                    var point=hit.Local+fraction*(plate-hit.Local);
                    absorbed+=field.Absorb(point,normal,hit.Time,_weapon,incoming-absorbed,true);
                    if(absorbed==incoming) { _end=point; break; }
                }
                return absorbed;
            }
        }
    }

    public sealed partial class OperationEngagement
    {
        // Merge field entries and solid impacts across *all* concurrent
        // rounds. A frozen geometric contact is distinct from a promise to
        // absorb: intervening impacts can disable an emitter or drain it.
        private void ResolveFieldCrossings()
        {
            var events=new List<(double time,Round round,OpFieldCrossing crossing)>();
            foreach(var round in _rounds)
            {
                var target=round.West ? _eastPose : WestPose;
                var path=OperationBallistics.FieldsAlong(round.Path,Tick+1-round.Started,target,round.Contact);
                if(path!=null)
                    foreach(var entry in path.Entries) events.Add((entry.Hit.Time,round,entry));
                if(round.Contact.Hit) events.Add((round.Contact.Time,round,default));
            }

            foreach(var (time,round,entry) in events.OrderBy(e=>e.time))
            {
                var target=round.West ? _enemy : Own;
                var weapon=round.Path.Weapon;
                int total=OperationBallistics.Payload(weapon);
                if(round.Absorbed>=total) continue;
                if(entry.Shield==null)
                {
                    round.Contact.Record.Absorbed=round.Absorbed;
                    // Store the receipt here. Publication in ResolveFlights
                    // reuses it and cannot mutate the target a second time.
                    OperationBallistics.Apply(target,round.Contact,weapon);
                    continue;
                }
                int taken=entry.Shield.Absorb(entry.Hit,weapon,total-round.Absorbed,true);
                if(taken<=0) continue;
                round.Absorbed+=taken;
                if(!round.West) Reveal=Math.Max(Reveal,time);
                else if(Intel.Visual) EnemyReveal=Math.Max(EnemyReveal,time);
                if(round.Absorbed!=total) continue;
                round.Contact=entry.Hit;
                round.Contact.Record.Absorbed=total;
            }
        }
    }
}
