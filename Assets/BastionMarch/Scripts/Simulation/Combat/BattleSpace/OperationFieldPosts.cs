using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum OpEmplacement { MachineGun, Gun, Launcher, Missile }

    // One observer's snapshot. It carries no link to people, remaining rounds,
    // the destination of a walking party or an unreported enemy installation.
    public readonly struct OpFieldPostView
    {
        public int Id { get; }
        public decimal X { get; }
        public OpEmplacement Kind { get; }
        public bool Walking { get; }
        public bool SettingUp { get; }
        public bool Fired { get; }
        public bool Destroyed { get; }
        public decimal? TargetX { get; }

        internal OpFieldPostView(OpFieldPost post,decimal? target)
        {
            Id=post.Id;
            X=post.X;
            Kind=post.Kind;
            Destroyed=post.Disabled;
            Walking=!Destroyed && post.X!=post.Goal;
            SettingUp=!Walking && !Destroyed && post.Setup>0;
            Fired=post.FiredAt.HasValue;
            TargetX=Fired ? target : null;
        }
    }

    internal sealed class OpFieldPost
    {
        internal readonly int Id;
        internal readonly OpTeam Crew;
        internal readonly OpEmplacement Kind;
        internal readonly decimal Goal;
        internal decimal X,Previous;
        internal int Prepare,Setup,Rounds,Delay,Damage;
        internal bool Outside,Alerted,Watching,NewLoss;
        internal decimal? FiredAt;
        internal bool Disabled=>Damage>=100 || Crew.Ready<2;

        internal OpFieldPost(int id,OpTeam crew,OpEmplacement kind,decimal gate)
        {
            Id=id;
            Crew=crew;
            Kind=kind;
            X=Previous=gate;
            Goal=gate-(80+45*id);
            Prepare=2+id*3;
            Setup=kind switch { OpEmplacement.Gun=>12, OpEmplacement.Missile=>9, _=>6 };
            Rounds=kind switch { OpEmplacement.Gun=>8, OpEmplacement.Missile=>4,
                OpEmplacement.Launcher=>10, _=>18 };
        }

        // A light position has no path for targeting an armoured hull.
        // The only receiver is the opposing patrol damage budget.
        internal int Cover(OperationHull baseHull,RangeIntelView view,bool ordered)
        {
            Previous=X;
            Watching=ordered;
            FiredAt=null;
            if(!ordered || Disabled) return 0;
            if(!Outside)
            {
                if(!baseHull.Rooms[Crew.Home].Active || Crew.Room!=Crew.Home || Crew.Duty!=OpDuty.Watch ||
                    Crew.Morale<=25 || !baseHull.Working(OpRole.Command)) return 0;
                Alerted|=view.Visual || view.MinX.HasValue || view.EnemyPatrolX.HasValue;
                if(!Alerted) return 0;
                if(Prepare>0) { Prepare--; return 0; }
                Outside=true;
                Crew.Duty=OpDuty.Sortie;
                foreach(var person in Crew.People)
                    if(person.Ready && person.Room==Crew.Home) person.Outside=true;
            }
            if(X!=Goal)
            {
                X=Math.Max(Goal,X-EngineerMission.Foot.Cruise());
                return 0;
            }
            if(Setup>0) { Setup--; return 0; }
            if(Delay>0) Delay--;
            if(Delay>0 || Rounds==0 || !baseHull.RadioOnline || view.EnemyEvacuating ||
                view.EnemyPatrolX is not decimal target) return 0;
            var (range,interval,loss)=Kind switch
            {
                OpEmplacement.Gun=>(400,8,18),
                OpEmplacement.Launcher=>(310,6,12),
                OpEmplacement.Missile=>(580,12,26),
                _=>(255,4,8)
            };
            if(Math.Abs(target-X)>range || !OpField.ClearSight(X,1.8,target,1.35)) return 0;
            FiredAt=target;
            Rounds--;
            Delay=interval;
            return loss;
        }
    }

    public sealed partial class OpTeam
    {
        // A gun section lives in the barracks until sent out. It is not a
        // second operating watch for the room or a new main-battery station.
        internal OpTeam(int number,OpRoom home,OpRole role):this(number,home)
        {
            Role=role;
            Capacity=Staff(role);
        }
    }

    public sealed partial class OperationCrew
    {
        internal OpTeam MusterGunSection(OpRoom barracks)
        {
            var team=new OpTeam(_teams.Max(t=>t.Number)+1,barracks,OpRole.Gun);
            _teams.Add(team);
            Replenish(team);
            return team;
        }

        internal void HitPost(OpFieldPost post,int damage)
        {
            if(damage<=0 || post.Disabled) return;
            int previous=post.Damage;
            post.Damage=Math.Min(100,post.Damage+damage);
            // Crew are really outside. Only the detachment under the impact
            // takes losses, through the ordinary service and memorial ledger.
            for(int n=previous/40;n<post.Damage/40;n++)
            {
                var exposed=post.Crew.People.FirstOrDefault(p=>p.Alive && p.Outside);
                if(exposed==null) break;
                Die(exposed,false);
            }
        }
    }

    public sealed partial class OperationHull
    {
        internal OpFieldPost[] FieldPosts { get; private set; }=Array.Empty<OpFieldPost>();

        internal decimal[] FieldObservers() => FieldPosts.Length==0 || !RadioOnline ?
            Array.Empty<decimal>() : FieldPosts.Where(p=>p.Watching && p.Outside && !p.Disabled)
                .Select(p=>p.X).ToArray();

        internal void MusterPosts(OpGarrison formation,double center)
        {
            // The same defending hull can be met again after a withdrawal.
            // Reuse every detachment, position, casualty and remaining round.
            if(FieldPosts.Length!=0 || !Stationary || !FieldOps) return;
            var rooms=Rooms.Where(r=>r.Role==OpRole.Quarters).ToArray();
            if(rooms.Length==0) return;
            decimal gate=(decimal)(center-Width*.5)-4;
            int count=Outpost ? formation==OpGarrison.Guard ? 2 : 1 : 4;
            FieldPosts=new OpFieldPost[count];
            for(int i=0;i<count;i++)
            {
                var team=Crew.MusterGunSection(rooms[i%rooms.Length]);
                FieldPosts[i]=new OpFieldPost(i,team,(OpEmplacement)i,gate);
            }
        }
    }

    public sealed partial class OperationEngagement
    {
        public IReadOnlyList<OpFieldPostView> VisiblePosts { get; private set; }=Array.Empty<OpFieldPostView>();

        private int CoverFromPosts(RangeIntelView foe)
        {
            int damage=0;
            foreach(var post in _enemy.FieldPosts)
                damage+=post.Cover(_enemy,foe,Ai && !Stopped && _escape==0);
            return damage;
        }

        // Resolve exposed guns before they contribute to this phase's
        // optics. A direct shot can only be spent on one small target.
        private void ResolvePostHits()
        {
            foreach(var post in _enemy.FieldPosts)
            {
                post.NewLoss=false;
                // Deployed detachments already count as outside under
                // EvacuateWatch. They leave the field when the garrison flees.
                if(!post.Outside || _escape>0 && !post.Disabled) continue;
                bool wasAlive=!post.Disabled;
                foreach(var r in _groundHits)
                    if(!post.Disabled && !r.Spent && r.West && !r.Post.Artillery &&
                        Crosses(r,post.Previous,post.X,2))
                    {
                        r.Spent=true;
                        _enemy.Crew.HitPost(post,DirectHit(r));
                    }
                foreach(decimal x in _blasts)
                {
                    decimal distance=Math.Abs(x-post.X);
                    if(distance>OpField.FragmentRadius || !OpField.ClearSight(x,1,post.X,1)) continue;
                    _enemy.Crew.HitPost(post,distance<=RangeIntel.BlastRadius ? 100 : 25);
                }
                post.NewLoss=wasAlive && post.Disabled;
            }
        }

        private void ObservePosts()
        {
            _westSpot=Intel.EnemyPatrolVelocity.HasValue ? _westSpot+1 : 0;
            _eastSpot=_intel.East.EnemyPatrolVelocity.HasValue ? _eastSpot+1 : 0;
            if(_enemy.FieldPosts.Length==0) return;
            List<OpFieldPostView> snapshot=null;
            foreach(var post in _enemy.FieldPosts)
            {
                if(!post.Outside || _escape>0 && !post.Disabled || !_intel.SeesSmall(true,post.X)) continue;
                if(post.NewLoss) Own.Note("op.postDown");
                snapshot??=new List<OpFieldPostView>();
                snapshot.Add(new OpFieldPostView(post,Intel.PatrolX));
            }
            VisiblePosts=snapshot==null ? Array.Empty<OpFieldPostView>() : snapshot.AsReadOnly();
        }
    }
}
