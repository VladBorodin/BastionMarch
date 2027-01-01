using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class OperationEngagement
    {
        private readonly List<OpFlight> _bursts=new();

        private readonly struct Solution
        {
            public readonly OpPoint? Point;
            public readonly bool Patrol,Area,Permission;
            public readonly double Lead;
            public readonly string Hold;

            public Solution(string hold) : this() { Hold=hold; }
            public Solution(OpPoint point,bool permission=true,bool patrol=false,bool area=false,double lead=0)
            {
                Point=point;
                Patrol=patrol;
                Area=area;
                Permission=permission;
                Lead=lead;
                Hold=null;
            }
        }

        // Target selection has no access to the actual position of either enemy
        // vehicle. Patrol self-defence is local and never authorizes heavy guns.
        private Solution SelectTarget(OpCommand cmd,OpMount post,RangeIntelView view,double speed)
        {
            var q=cmd.GetPost(post.Id);
            if(cmd.Fire==OpFire.Stop || Stopped) return new Solution("cease");
            if(q.Mode==OpMode.Hold) return new Solution("hold");
            bool personal=q.Mode==OpMode.Player;
            bool cover=post.Intercepts && !personal;
            if(cover && view.EnemyPatrolX is decimal x)
                return new Solution(new OpPoint((double)x,1.35),patrol:true);
            if(q.Mode==OpMode.Patrol) return new Solution("noPatrol");
            if(cmd.Withdraw) return new Solution("hold");
            bool permitted=personal || cmd.Fire!=OpFire.Hold;
            if(personal && !q.Track)
            {
                if(!post.Artillery && !view.Visual) return new Solution("blind");
                return new Solution(new OpPoint(q.X,q.Height));
            }
            if(view.IdentifiedX is decimal enemy)
            {
                var point=new OpPoint((double)enemy+(personal ? q.Offset : 0),q.Height);
                return new Solution(point,permitted,lead:q.Lead ? speed : 0);
            }
            if(post.Artillery && !personal && cmd.Fire==OpFire.Area && view.AreaAim(.5) is double center)
                return new Solution(new OpPoint(center,q.Height),area:true);
            if(post.Artillery && !personal && cmd.Fire==OpFire.Ready)
            {
                bool west=view==Intel;
                if(Tick-(west ? _westSeenAt : _eastSeenAt)<=2)
                    return new Solution(new OpPoint(west ? _westLast : _eastLast,q.Height));
            }
            return new Solution(cover ? "cover" : "noFix");
        }

        public OpPoint? AimPoint(OpCommand cmd,int index)
        {
            if(!cmd.Valid(Own) || index<0 || index>=Own.Posts.Count) return null;
            if(!Own.IsFront) return new OpPoint(cmd.Track && SeenX.HasValue ? SeenX.Value+cmd.Offset : cmd.X,cmd.Height);
            return SelectTarget(cmd,Own.Posts[index],Intel,_observedSpeed).Point;
        }

        private OpTrajectory Calculate(OpPose pose,OpMount p,OpPostOrder q,Solution s) =>
            s.Point is OpPoint point ? OperationBallistics.Aim(pose,point,q.Weapon,q.Angle,Weather,s.Lead,true,p)
                : new OpTrajectory(q.Weapon,s.Hold);

        public OpTrajectory Preview(OpCommand cmd,int index)
        {
            if(!cmd.Valid(Own) || index<0 || index>=Own.Posts.Count) return default;
            if(!Own.IsFront) return Preview(cmd,index==1);
            var post=Own.Posts[index];
            var pose=Maneuver(Own,_west,false,cmd.Withdraw ? -1 : cmd.Course);
            return Calculate(pose,post,cmd.GetPost(index),SelectTarget(cmd,post,Intel,_observedSpeed));
        }

        private static string Equipment(OperationHull h,OpMount p,RangeWeapon type,out OpFeedRoute route)
        {
            route=default;
            if(p.Hp<=0 || h.Rooms[p.RoomId].Hp<=0 ||
                p.Spec!=null && !h.InstallationReady(p.RoomId)) return "op.mount";
            if(!h.AllCircuits || !h.Working(OpRole.Generator)) return "power";
            if(!h.Crew.CanWork(p.RoomId)) return "unmanned";
            int cost=p.Cost(type);
            if(cost>0) return !h.Working(OpRole.Battery) || h.Charge<cost ? "charge" : null;
            if(p.Loaded>=p.RoundsPerShot)
                return p.Spec?.RequiresAutoFeed==true && !h.HasAutomaticRoute(p) ? "feed" : null;
            int stock=p.UsesShells ? h.Shells : h.Belts;
            if(p.Spec==null ? stock==0 : stock+p.Loaded<p.RoundsPerShot) return "empty";
            if(h.Design!=null)
            {
                route=h.FeedRoute(p);
                return route.Available ? "loading" : "feed";
            }
            return h.Working(OpRole.Magazine) && (!p.Artillery || h.Working(OpRole.Shaft)) ? "loading" : "feed";
        }

        // D3 gun performance belongs to the installation. Adding another
        // battery may change the display order, never the existing guns' rates.
        private static bool MainCalibre(OperationHull hull,OpMount post)=>
            post.Spec?.MainCalibre ?? (post==hull.Roof);

        private static double TraverseSpeed(OperationHull h,OpMount post)=>
            post.Heavy ? 4 : post.Artillery ? !MainCalibre(h,post) ? 12 : h.Frame==OpFrame.Tracked ? 7 : 10 :
                post.Intercepts ? 48 : 14;

        private static string Setup(OpPose pose,OpMount post)
        {
            if(!post.Heavy) return null;
            if(pose.Velocity!=0) return "stationary";
            return post.Deployment<OpMount.DeploymentPhases ? "deploy" : null;
        }

        private static string Clearance(OpMount p,Solution s,OpTrajectory shot)
        {
            if(!s.Permission) return "pending";
            if(p.Delay>0) return "reload";
            return p.Heat+RangeArmament.Heat(shot.Weapon)>100 ? "hot" : "ready";
        }

        public string Readiness(OpCommand cmd,int index)
        {
            if(!cmd.Valid(Own) || index<0 || index>=Own.Posts.Count) return "op.mount";
            var p=Own.Posts[index];
            if(!Own.IsFront) return p.Status;
            var q=cmd.GetPost(index);
            var s=SelectTarget(cmd,p,Intel,_observedSpeed);
            if(s.Hold is "cease" or "hold") return s.Hold;
            string state=Equipment(Own,p,q.Weapon,out _);
            if(state!=null) return state;
            var pose=Maneuver(Own,_west,false,cmd.Withdraw ? -1 : cmd.Course);
            var setup=Setup(pose,p);
            if(setup!=null) return setup;
            if(!s.Point.HasValue) return s.Hold;
            var shot=Calculate(pose,p,q,s);
            if(!shot.Valid) return shot.Error;
            if(p.Weapon!=q.Weapon || Math.Abs(shot.LocalAngle-p.Angle)>TraverseSpeed(Own,p)) return "aim";
            return Clearance(p,s,shot);
        }

        private static void Reload(OperationHull h,OpMount p)
        {
            if(++p.Feeding<2) return;
            p.Feeding=0;
            int count=Math.Min(p.Capacity-p.Loaded,p.Artillery ? h.Shells : h.Belts);
            if(p.Artillery) h.Shells-=count; else h.Belts-=count;
            p.Loaded+=count;
        }

        private int ExecuteBattery(OpPose pose,OpCommand cmd,RangeIntelView view,double speed)
        {
            var h=pose.Hull;
            int damage=0;
            foreach(var post in h.Posts)
            {
                var q=cmd.GetPost(post.Id);
                var target=SelectTarget(cmd,post,view,speed);
                if(!pose.East && post==h.Posts[0] && target.Point.HasValue) _westMarker=target.Point.Value.X;
                string status=Engage(pose,post,q,target,view);
                // A completed phase counts once, even while the gun holds fire.
                // Planning, aim previews and repeated tokens cannot deploy it.
                if(post.Heavy)
                {
                    if(pose.Velocity!=0 || !h.AllCircuits || !h.Crew.CanWork(post.RoomId)
                        || post.Hp<=0 || !h.InstallationReady(post.RoomId)) post.Deployment=0;
                    else if(post.Deployment<OpMount.DeploymentPhases) post.Deployment++;
                }
                if(status=="fired")
                {
                    if(target.Patrol)
                    {
                        damage+=Math.Max(1,50*(post.Spec?.PowerPercent ?? 100)/100);
                        if(!pose.East) _interceptor=post;
                    }
                    h.Note(target.Patrol ? "patrolFire" : "fired",post.RoomId,(int)q.Weapon,post.Id+1);
                }
                else if(post.Status!=status && status is not ("aim" or "hold" or "cease" or "reload" or "cover" or "noFix" or "noPatrol"))
                    h.Note(status,post.RoomId,0,post.Id+1);
                post.Status=status;
            }
            return Math.Min(damage,100);
        }

        private string Engage(OpPose pose,OpMount p,OpPostOrder q,Solution target,RangeIntelView view)
        {
            if(target.Hold is "cease" or "hold") return target.Hold;
            var h=pose.Hull;
            var state=Equipment(h,p,q.Weapon,out var route);
            if(h.Design!=null)
            {
                if(route.Available) h.Deliver(p,route);
                else p.Delivery=default;
            }
            else if(state=="loading") Reload(h,p);
            if(state!=null) return state;
            string setup=Setup(pose,p);
            if(setup!=null) return setup;
            if(!target.Point.HasValue) return target.Hold;
            var shot=Calculate(pose,p,q,target);
            if(!shot.Valid) return shot.Error;
            double traverse=TraverseSpeed(h,p);
            double delta=shot.LocalAngle-p.Angle;
            p.Traverse=Math.Clamp(delta,-traverse,traverse);
            p.Angle+=p.Traverse;
            bool changed=p.Weapon!=q.Weapon;
            p.Weapon=q.Weapon;
            if(Math.Abs(delta)>traverse || changed) return "aim";
            string clearance=Clearance(p,target,shot);
            if(clearance!="ready") return clearance;

            if(p.Artillery)
            {
                // Three distinct channels per post. The estimation error belongs
                // to the disclosed area, the remaining scatter to the gun.
                // Keep legacy channels for replay. Reserve disjoint ranges
                // for both sides on custom hulls, including post 25 and up.
                uint key=(p.Spec==null ? pose.East ? 910u : 810u :
                    pose.East ? 13000u : 12000u)+4u*(uint)p.Id;
                double center=target.Area ? view.AreaAim(_random.SampleUnit(Turn,Phase,_lane,key)).Value
                    : target.Point.Value.X;
                double drift=_random.SampleUnit(Turn,Phase,_lane,key+1)+
                    _random.SampleUnit(Turn,Phase,_lane,key+2)-1;
                double spread=(1.1+Math.Abs(pose.Velocity)*.125+Math.Abs(center-pose.X)/420)*
                    (double)GunneryWeather.Dispersion(Weather);
                if(h.Tactical)
                {
                    int fixes=pose.East ? _eastFix : _westFix;
                    // Guns walk the first salvos onto a continuously spotted
                    // target. Breaking sight removes the ranging benefit.
                    spread*=1.8+Math.Max(0,30-fixes)*.125;
                    if(pose.East && Ai && Bearing==OpBearing.Panic) spread*=1.65;
                }
                if(!h.Working(OpRole.Command)) spread*=2;
                var point=new OpPoint(center+drift*spread,q.Height);
                shot=OperationBallistics.Aim(pose,point,q.Weapon,q.Angle,Weather,target.Lead,true,p);
                if(!shot.Valid) return shot.Error;
                if(Math.Abs(shot.LocalAngle-p.Angle)>traverse) return "aim";
            }

            p.Angle=shot.LocalAngle;
            p.Loaded-=p.RoundsPerShot;
            h.Charge-=p.Cost(q.Weapon);
            p.Heat+=RangeArmament.Heat(q.Weapon);
            p.Delay=p.Spec?.ReloadDelay(q.Weapon) ?? OpWeaponSpec.BaseDelay(q.Weapon,p==h.Roof);
            p.Delay=TacticalDelay(p,pose,p.Delay);
            p.Fired++;
            if(target.Patrol)
            {
                if(!pose.East || Intel.Visual) _bursts.Add(new OpFlight(shot,!pose.East));
            }
            else _rounds.Add(new Round{Path=shot,Started=Tick+1,West=!pose.East,Seen=!pose.East || Intel.Visual,Post=p});
            return "fired";
        }
    }
}
