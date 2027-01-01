using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationEngagement
    {
        // Only a signed observation can cause a support launch. Neither the
        // physical movement of this phase nor a hidden target is a sight input.
        private int _westSpot, _eastSpot;

        private bool TrySupport(OpPose pose,OpPostOrder q,OpMount post,OpCommand cmd,
            RangeIntelView view,out Solution result)
        {
            result=default;
            bool explicitOrder=q.Mode==OpMode.Patrol;
            if(cmd.Withdraw && !post.Intercepts) return false;
            if(!explicitOrder && !post.Intercepts && (cmd.Fire==OpFire.Hold ||
                view.Visual && !view.EnemyPatrolFired)) return false;

            // Interceptors retain their local authority. An assigned heavy
            // weapon can track under Hold, but needs general fire permission.
            bool permitted=post.Intercepts || cmd.Fire!=OpFire.Hold;
            if(view.EnemyPatrolX is decimal x && (explicitOrder || !view.EnemyEvacuating))
            {
                double lead=q.Lead ? (double)(view.EnemyPatrolVelocity ?? 0) : 0;
                result=new Solution(new OpPoint((double)x,0),permitted,patrol:true,lead:lead);
                if(Calculate(pose,post,q,result).Valid || explicitOrder) return true;
            }
            if(!pose.East)
                foreach(var field in VisiblePosts)
                {
                    if(field.Destroyed) continue;
                    result=new Solution(new OpPoint((double)field.X,0),permitted,patrol:true);
                    if(Calculate(pose,post,q,result).Valid) return true;
                }
            // An unserviceable small target must not suppress a valid main
            // assignment. In dedicated mode show the actual cause of refusal.
            return explicitOrder && result.Point.HasValue;
        }

        public bool Supporting(OpCommand cmd,int index)
        {
            if(!Own.FieldOps || !cmd.Valid(Own) || index<0 || index>=Own.Posts.Count) return false;
            var pose=Forecast(cmd);
            return SelectTarget(cmd,Own.Posts[index],Intel,_observedSpeed,pose).Patrol;
        }

        private double Dispersion(OpPose pose,double center,bool small)
        {
            var h=pose.Hull;
            double spread=(1.1+Math.Abs(pose.Velocity)*.125+Math.Abs(center-pose.X)/420)*
                (double)GunneryWeather.Dispersion(Weather);
            if(h.Tactical)
            {
                int fixes=small ? (pose.East ? _eastSpot : _westSpot) : pose.East ? _eastFix : _westFix;
                spread*=1.8+Math.Max(0,30-fixes)*.125;
                if(pose.East && Ai && Bearing==OpBearing.Panic) spread*=1.65;
            }
            if(!h.Working(OpRole.Command)) spread*=2;
            return spread;
        }

        private OpTrajectory SupportLane(OpPose pose,OpMount post,OpTrajectory shot)
        {
            if(!shot.Valid) return shot;
            double x=shot.Target.X;
            if(x<0 || x>Length || Math.Abs(x-shot.Muzzle.X)>post.ReachFor(shot.Weapon)+1e-8)
                return new OpTrajectory(shot.Weapon,"op.range");
            if(!post.Artillery) return shot;
            var view=pose.East ? _intel.East : Intel;
            if(view.Patrol is ScoutStatus.Ready or ScoutStatus.Lost) return shot;
            if(view.PatrolX is decimal here)
            {
                // Check the whole projected stretch. A stationary prediction
                // is used if no speed was disclosed. Never query the true X.
                double start=(double)here;
                double end=start+(double)view.PatrolVelocity*shot.AimTime;
                double radius=(double)OpField.FragmentRadius+Dispersion(pose,x,true);
                if(x<Math.Min(start,end)-radius || x>Math.Max(start,end)+radius) return shot;
            }
            return new OpTrajectory(shot.Weapon,"op.smallRisk");
        }

        // Impact receipts live only between the common flight resolver and
        // RangePatrol.Advance in this watch. No separate flight or damage clock.
        private readonly List<Round> _groundHits=new();

        private static int DirectHit(Round round)
        {
            var shot=round.Path;
            int baseDamage=shot.Spec?.Solid==true ? 65 : shot.Weapon switch
            {
                RangeWeapon.Plasma=>55, RangeWeapon.Laser=>30,
                RangeWeapon.ContinuousLaser=>16, _=>18
            };
            return Math.Clamp(baseDamage*(shot.Spec?.PowerPercent ?? 100)/100,1,100);
        }

        private static bool Crosses(Round shot,decimal from,decimal to,double halfWidth)
        {
            // The solution points to the wheels at ground level. A stopped
            // or turning target can move clear even with a valid launch.
            double center=(double)from+(double)(to-from)*shot.Contact.Time;
            return Math.Abs(shot.Contact.Point.X-center)<=halfWidth;
        }

        private int ResolvePatrolShot(bool west,decimal from,decimal to)
        {
            int damage=0;
            var mission=(west ? _intel.West : _intel.East).Mission;
            foreach(var r in _groundHits)
            {
                if(r.West==west || r.Spent) continue;
                if(r.Post.Artillery)
                {
                    // RangePatrol already applies all fragments at the end
                    // of movement to both sides. Retain the source for a
                    // witnessed loss, without applying the explosion twice.
                    decimal where=(decimal)r.Contact.Point.X;
                    if(Math.Abs(where-to)>OpField.FragmentRadius || !OpField.ClearSight(where,1,to,1)) continue;
                }
                else
                {
                    if(!Crosses(r,from,to,mission==EngineerMission.Foot ? 1.15 : 2.8)) continue;
                    damage+=DirectHit(r);
                }
                if(r.West) _interceptor=r.Post;
            }
            return Math.Min(100,damage);
        }
    }
}
