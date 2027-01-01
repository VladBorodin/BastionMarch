using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using static BastionMarch.Presentation.Bastions.LongGunEffects;

namespace BastionMarch.Presentation.Bastions
{
    public sealed partial class BastionOperation
    {
        private IReadOnlyList<OpFieldPostView> _lastPosts;
        internal int WatchPost=-1;
        public bool WatchingPosition=>FollowingScout && !Personnel && Front && Combat && WatchPost>=0 &&
            PostPosition(WatchPost).HasValue;

        // Only interpolate between two observations of the same detail.
        // Never reconstruct its trip across a blind interval.
        internal float? PostPosition(int id)
        {
            foreach(var post in Run.Battle.VisiblePosts)
            {
                if(post.Id!=id) continue;
                if(!Playing || _revealed && _lastPosts==null) return (float)post.X;
                if(_lastPosts!=null)
                    foreach(var previous in _lastPosts)
                        if(previous.Id==id) return Mathf.Lerp((float)previous.X,(float)post.X,Progress);
                if(_revealed) return (float)post.X;
            }
            return null;
        }
    }

    internal sealed partial class OperationApproach
    {
        private readonly Dictionary<int,Position> _posts=new();
        private Material _steel,_flat;
        private SpriteRenderer[] _flashes,_dust;
        private LongGunEffects _bursts;

        private void FieldDetail(BastionOperation game,float focus,float time,float? own,float? enemy)
        {
            foreach(var p in _posts.Values) p.VisibleNow=false;
            var battle=game.Run.Battle;
            foreach(var contact in battle.VisiblePosts)
            {
                if(game.PostPosition(contact.Id) is not float x || Mathf.Abs(x-focus)>180) continue;
                if(!_posts.TryGetValue(contact.Id,out var post) || contact.Kind!=post.Kind)
                {
                    if(post!=null) Visible(post.Root,false);
                    _posts[contact.Id]=post=new Position(_lane,_steel,_flat,contact.Kind);
                }
                post.Sample(contact,x,time);
            }
            foreach(var p in _posts.Values)
                if(!p.VisibleNow) Visible(p.Root,false);

            int used=0;
            if(game.Playing && game.Effects)
            {
                if(own.HasValue && enemy.HasValue)
                {
                    if(battle.Intel.PatrolFired) Volley(own.Value,enemy.Value,0);
                    if(battle.Intel.EnemyPatrolFired) Volley(enemy.Value,own.Value,.12f);
                }
                foreach(var post in battle.VisiblePosts)
                    if(post.TargetX is decimal target && game.PostPosition(post.Id) is float at)
                        Volley(at,(float)target,.04f*post.Id);
            }
            if(_bursts!=null)
                for(int i=used;i<_flashes.Length;i++) _flashes[i].enabled=_dust[i].enabled=false;

            void Volley(float from,float to,float delay)
            {
                float t=game.Progress-.25f-delay;
                if(t<0 || t>.56f || Mathf.Min(Mathf.Abs(from-focus),Mathf.Abs(to-focus))>180) return;
                if(_bursts==null)
                {
                    _bursts=new LongGunEffects(Node(_lane,"Patrol bursts"),_sprites);
                    _flashes=_bursts.Pool(_bursts.Body,6,Mask.Flame,15);
                    _dust=_bursts.Pool(_bursts.Body,6,Mask.Smoke,14);
                }
                if(used>=_flashes.Length) return;
                int index=used++;
                float fire=1-Mathf.Clamp01(t*3);
                float rise=Mathf.Clamp01((t-.12f)*2.3f);
                float direction=Mathf.Sign(to-from);
                Draw(_flashes[index],new Vector2(from+1.6f*direction,1.21f),
                    direction>0 ? 0 : 180,1.8f*fire,.58f*fire,new Color(1,.74f,.22f,fire));
                Draw(_dust[index],new Vector2(to-1.6f*direction,.3f+rise),23,1+rise*2,1.2f+rise*2.7f,
                    new Color(.65f,.5f,.36f,Mathf.Sin(rise*Mathf.PI)*.82f));
            }
        }

        private Material _sprites;
        private sealed class Position
        {
            internal readonly Transform Root;
            internal bool VisibleNow;
            internal readonly OpEmplacement Kind;
            private readonly Transform _piece,_shield;
            private readonly ShowcaseExterior.EngineerParty _detail;
            private float _x,_stride;

            internal Position(Transform parent,Material steel,Material flat,OpEmplacement kind)
            {
                Kind=kind;
                Root=Node(parent,"Field position "+kind);
                var crew=Node(Root,"Gunners");
                crew.localScale=new Vector3(-1,1,1);
                _detail=new ShowcaseExterior.EngineerParty(crew,steel,true);
                _piece=Node(Root,"Carriage");
                var b=new ShowcaseBatch();
                b.Line(-.39f,.49f,1.27f,.09f,.12f,-1.7f,0x423e33);
                b.Line(.27f,.47f,-.79f,.06f,.085f,-1.7f,0x655643);
                b.Plate(-.29f,.42f,.33f,.71f,-1.73f,0x514f3f);
                bool heavy=kind is OpEmplacement.Gun or OpEmplacement.Missile;
                bool tube=kind is OpEmplacement.Launcher or OpEmplacement.Missile;
                float length=heavy ? 1.77f : 1.22f, size=tube ? .24f : heavy ? .14f : .087f;
                b.Plate(-length,1.08f,length+.34f,size,-1.87f,0x3b3f34);
                b.Rect(-length,1.08f+size-.024f,length,.024f,-1.9f,0xb5a179);
                b.Plate(-length-.06f,1.05f,.17f,size+.06f,-1.92f,0x272b27);
                b.Plate(-.43f,.89f,.91f,.39f,-1.95f,0x574b3f);
                b.Rect(-.25f,1.08f,.52f,.059f,-1.99f,0xb35b39);
                for(int i=0;i<2;i++)
                {
                    float x=i==0 ? -.31f : .28f;
                    b.Disc(x,.29f,.31f,.31f,-2,0x20201f,16);
                    b.Disc(x,.29f,.233f,.233f,-2.02f,0x595c4e,16);
                    b.Disc(x,.29f,.093f,.093f,-2.04f,0x242f2d);
                }
                b.Finish(_piece,"Field weapon",flat);
                b=new ShowcaseBatch();
                for(int i=0;i<3;i++)
                    for(int j=0;j<5-i;j++)
                    {
                        float x=(j+i*.5f)*.54f-1.31f;
                        b.Plate(x,i*.192f,.53f,.21f,-2.22f,0x827154,.06f);
                        b.Rect(x+.06f,i*.192f+.143f,.37f,.03f,-2.25f,0xa79172);
                    }
                _shield=b.Finish(Root,"Earth bags",flat).transform;
            }

            internal void Sample(OpFieldPostView post,float at,float time)
            {
                VisibleNow=true;
                bool walking=post.Walking && Root.gameObject.activeSelf && _x!=at;
                if(walking) _stride=ShowcaseExterior.EngineerParty.AdvanceStride(_stride,at-_x,false);
                _x=at;
                Visible(Root,true);
                Root.localPosition=new Vector3(at,0,-3.3f);
                _piece.localRotation=Quaternion.Euler(0,0,post.Destroyed ? 28 : post.Walking ? -6 : 0);
                Visible(_shield,!post.Walking && !post.SettingUp);
                if(post.Destroyed) _detail.Hide();
                else _detail.Sample(true,false,post.SettingUp,time,walking ? 0 : 1,at,-1,_stride);
            }
        }
    }
}
