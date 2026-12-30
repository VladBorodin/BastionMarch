using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class ArtilleryField
    {
        private readonly RangeFx _homeFx, _remoteFx;
        private readonly HashSet<(int,int,int)> _played=new();
        private int _tick;
        private readonly Flare[] _homeHits=new Flare[RangeFx.ContactSlots], _awayHits=new Flare[RangeFx.ContactSlots];
        private int _homeNext,_awayNext;

        private struct Flare
        {
            internal bool Valid;
            internal Vector2 Local;
            internal RangeWeapon Weapon;
            internal float At;
        }

        private static Vector2 Local(BattlePosition point,float center,bool home) =>
            new(24+((float)point.X-center)*(home ? 1 : -1),(float)(point.Y-GunneryArc.Deck));

        private void Effects(BastionArtillery view)
        {
            var report=_battle.Last;
            bool seen=view.EnemyX.HasValue;
            if (!seen) System.Array.Clear(_awayHits,0,_awayHits.Length);
            if (_tick!=_battle.Tick)
            {
                _tick=_battle.Tick;
                _played.Clear();
            }
            var own=_battle.Own;
            var active=view.Playing && report!=null;
            if (!view.BeforeHit) _homeFx.Damage(own.Fires,own.Repair,own.Equipment,own.Hazards);
            float age=active ? view.Progress*(float)BastionArtillery.PhaseSeconds : 2;
            float left=2,right=2,angle=0,other=0;
            var hostile=RangeWeapon.Standard;
            var bow=view.BowOrder;
            if ((view.Order.Direct || bow.Fire) && (bow.Intercept ? view.OtherPatrol : view.EnemyX) is float x)
            {
                float y=bow.Intercept ? 1-(float)GunneryArc.Deck : bow.Deck*2+1;
                angle=Mathf.Clamp(Mathf.Atan2(y-(float)RangeArmament.AxisY,
                    Mathf.Max(1,x-view.HomeX+24-(float)RangeArmament.AxisX))*Mathf.Rad2Deg,-24,18);
            }
            if (active)
                foreach (var r in report.Rays)
                {
                    if (r.Age>0) continue;
                    if (r.Friendly) {left=age;angle=(float)r.Degrees;}
                    else if (seen) {right=age;hostile=r.Weapon;other=(float)r.Degrees;}
                }

            _homeFx.Sample(_time,view.Effects,view.Cutaway,bow.Weapon,angle,left);
            _remoteFx.Sample(_time,view.Effects,false,hostile,other,right,seen);

            if (active)
            {
                foreach (var f in report.Facts)
                {
                    if (f.Notice is not (RangeNotice.Contact or RangeNotice.Miss)) continue;
                    if (view.ShellTime<(float)f.Time || view.Progress<=0) continue;
                    var e=report.Events[f.Index];
                    if (e.Friendly && !seen || !_played.Add(f.Key)) continue;
                    float center=e.Friendly
                        ? (float)(view.Sighting.Value-(_battle.ObservedTravel ?? 0)*(1-f.Time))
                        : Mathf.Lerp((float)own.Motion.From,(float)own.Center,(float)f.Time);
                    var p=Local(e.Strike.Point,center,!e.Friendly);
                    if (p.x < -12 || p.x > 60) continue;
                    var fx=e.Friendly ? _remoteFx : _homeFx;
                    if (e.Strike.Hit) fx.Scar(p,e.Weapon);
                    if (!view.Effects) continue;
                    var hits=e.Friendly ? _awayHits : _homeHits;
                    int slot=e.Friendly ? _awayNext++%RangeFx.ContactSlots : _homeNext++%RangeFx.ContactSlots;
                    hits[slot]=new Flare {Valid=true,Local=p,Weapon=e.Weapon,At=_time};
                }
                if (view.Effects)
                    foreach (var ray in report.Rays)
                    {
                        if (!ray.Friendly && !seen) continue;
                        Project(_homeFx,ray,true,view.HomeX,age,view.ShellTime);
                        if (seen) Project(_remoteFx,ray,false,view.EnemyX.Value,age,view.ShellTime);
                    }
            }
            for (int i=0;i<RangeFx.ContactSlots;i++)
            {
                Flare a=_homeHits[i],b=_awayHits[i];
                if (a.Valid && view.Effects) _homeFx.Impact(a.Local,a.Weapon,_time-a.At,i);
                if (b.Valid && view.Effects && seen) _remoteFx.Impact(b.Local,b.Weapon,_time-b.At,i);
            }
        }

        private static void Project(RangeFx fx,RangeRay ray,bool home,float center,float age,float t)
        {
            Vector2 start=Local(ray.Start,center,home), end=Local(ray.End,center,home);
            if (ray.Weapon==RangeWeapon.Plasma)
            {
                if (t>(float)ray.Until || ray.Until<=0) return;
                Vector2 bolt=Vector2.Lerp(start,end,t/(float)ray.Until);
                if (Mathf.Abs(bolt.x-24)<42) fx.Bolt(bolt,end-start,true);
                return;
            }

            // Keep the emitted end of a sustained ray attached to the
            // muzzle as the tracked battery moves under the camera.
            if (ray.Friendly==home)
            {
                float a=(float)ray.Degrees*Mathf.Deg2Rad;
                start=new Vector2((float)RangeArmament.AxisX,(float)RangeArmament.AxisY)+
                    new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(float)RangeArmament.Barrel;
            }
            fx.Ray(start,end,ray.Weapon,age,.29f);
        }
    }
}
