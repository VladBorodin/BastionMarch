using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using Object=UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    // Two disjoint sets. The telescope is dormant until an actual sighting.
    // Metres are translated together at the camera and at each flight sample.
    internal sealed partial class OperationTheatre : IDisposable
    {
        private const float Relay=-360;
        private readonly Camera _camera,_scope;
        private readonly Transform _root,_remote;
        private readonly Material _nextBed;
        private readonly Material _flat,_steel,_sprites,_sky,_bed,_sky2,_bed2;
        private readonly FirstMarchLandscape _ground;
        private readonly Transform _flatRoute;
        private readonly ArcWeatherView _weather;
        private enum Trail { Shell, Energy, Beam, Rocket }
        private readonly List<Transform>[] _lines={new(),new(),new(),new()};
        private readonly int[] _used=new int[4];
        private OperationModel _west,_east;
        private OperationHull _ours,_theirs;
        private OperationApproach _approach;
        private double _start;
        private float _roof,_gun,_enemyRoof,_enemyGun;
        private bool _hit,_otherHit;
        internal RenderTexture Screen { get; }
        internal float Radius => _scope.orthographicSize;

        internal OperationTheatre(Transform parent,Camera camera,Shader steel,Shader sky,Shader sprites,Shader bed)
        {
            Material Make(Shader s)=>new(s){hideFlags=HideFlags.DontSave};
            _flat=Make(steel);
            _flat.SetFloat("_Wear",0);
            _steel=Make(steel);
            _sprites=Make(sprites);
            _sky=Make(sky); _sky2=Make(sky);
            _bed=Make(bed); _bed2=Make(bed);
            _camera=camera;
            _root=ArtilleryField.Node(parent,"West bank");
            _remote=ArtilleryField.Node(_root,"East bank");
            var road=new FirstMarchRoad(_=>0);
            _flatRoute=ArtilleryField.Node(_root,"Firing line");
            _ground=new FirstMarchLandscape(_flatRoute,road,_sky,_bed,_flat);
            _nextBed=Make(bed);
            _ground.ExtendRange(_flatRoute,road,new[]{_bed,_nextBed},_flat);
            var depot=new FirstMarchLandscape(_remote,road,_sky2,_bed2,_flat);
            depot.Sight(100,false);
            _remote.localPosition=new Vector3(0,Relay);
            _sky2.SetVector("_Observer",new Vector4(99,Relay+2.4f,0,0));
            _bed2.SetVector("_Vehicle",new Vector4(-200,0,0,0));
            _bed2.SetVector("_Opponent",new Vector4(124,1,1,1));
            _weather=new ArcWeatherView(_root,_flat,_sprites);
            Screen=new RenderTexture(1120,560,24,RenderTextureFormat.ARGB32)
                { name="Fire control",hideFlags=HideFlags.DontSave };
            Screen.Create();
            _scope=Object.Instantiate(camera,_remote);
            _scope.tag="Untagged";
            if(_scope.TryGetComponent<AudioListener>(out var listener)) listener.enabled=false;
            _scope.targetTexture=Screen;
            _scope.depth=camera.depth-2;
            _scope.aspect=2;
            _scope.transform.position=new Vector3(100,Relay+8,-50);
            _scope.enabled=false;
            _remote.gameObject.SetActive(false);
        }

        // Each visible volley borrows as many trails as its actual flights.
        // Reflections may outnumber emitters. Reuse the peak for each style.
        private Transform Borrow(Trail style)
        {
            var group=_lines[(int)style];
            int slot=_used[(int)style]++;
            if(slot<group.Count) return group[slot];
            var shape=new ShowcaseBatch();
            if(style==Trail.Rocket)
            {
                shape.Triangle(0,0,.91f,.156f,.91f,-.156f,-8,0xbb9577);
                shape.Triangle(.63f,0,.91f,.094f,.91f,-.094f,-8.1f,0xffcb70);
                shape.Rect(.905f,-.101f,.081f,.202f,-8.2f,0x524f41);
                shape.Rect(.909f,.03f,.079f,.064f,-8.3f,0xcac7b2);
                shape.Triangle(.981f,-.104f,.981f,.104f,1,0,-8.3f,0x9b5140);
            }
            else
            {
                int core=style==Trail.Energy ? 0x9fe5fa : style==Trail.Beam ? 0xff4c24 : 0xffc167;
                shape.Rect(0,-.085f,1,.17f,-8,core);
                shape.Rect(0,-.036f,1,.072f,-8.1f,0xfff9d5);
            }
            var line=shape.Finish(_root,"Tracer",_flat).transform;
            group.Add(line);
            return line;
        }

        internal void Reset(float time)
        {
            ResetInspection();
            _approach?.Reset();
            _ours=null;
            _start=time;
            _hit=_otherHit=true;
        }

        internal void Before(OperationEngagement b)
        {
            _approach?.Before(b.Intel);
            if(_ours==b.Own) _west?.Before();
            if(_theirs!=null && _theirs==b.Observed) _east?.Before();
            _hit=_otherHit=false;
            _roof=(float)b.Own.Roof.Angle;
            _gun=(float)b.Own.Bow.Angle;
            _enemyRoof=(float)(b.Observed?.Roof.Angle ?? 0);
            _enemyGun=(float)(b.Observed?.Bow.Angle ?? 0);
        }

        internal Vector2 MapPoint(OpPoint local)
        {
            var p=_west.Root.TransformPoint((float)local.X,(float)local.Y,0);
            return _camera.WorldToScreenPoint(p);
        }

        internal int Select(Vector2 mouse)
        {
            var p=_west.Root.InverseTransformPoint(_camera.ScreenToWorldPoint(mouse));
            return _ours.RoomAt(new OpPoint(p.x,p.y))?.Id ?? -1;
        }

        private static OpPose Suspension(OpPose pose,float progress)
        {
            if(!pose.Hull.FieldOps) return pose;
            float y=Mathf.SmoothStep((float)pose.Hull.Landing.PreviousHeight,(float)pose.Y,progress);
            return new OpPose(pose.Hull,pose.X,pose.East,y,pose.Pitch,pose.Velocity);
        }

        internal void Display(BastionOperation game,float time)
        {
            var clock=new Vector4(1,time,0,0);
            _sky.SetVector("_OperationTime",clock);
            _sky2.SetVector("_OperationTime",clock);
            var h=game.Hull;
            var stage=game.Run?.Stage;
            var b=game.Combat ? game.Run.Battle : null;
            bool march=stage==OpStage.March;
            float t=game.Progress;
            if(march && _route==null) BeginTrip(h,game.Run.Route.Terrain);
            var pose=b?.WestPose ?? (march ? _route.Sample(game.Transit) : new OpPose(h,100,false,1.75));
            if(b!=null) pose=Suspension(pose,t);
            double center=pose.X+t*pose.Velocity;
            if(b!=null) _departure??=pose.X;
            float travel=march ? _route.Distance : b==null ? 0 : (float)(center-_departure.Value);
            // The road repeats every 576 metres. Never reverse the scenery
            // when the vehicle continues to move forward.
            if(game.Front && b!=null)
                _approach??=new OperationApproach(_root,_steel,_flat,_sprites);
            float? own=b!=null ? game.PatrolPosition(false) : null;
            float? other=b!=null ? game.PatrolPosition(true) : null;
            float subject=game.WatchingPosition ? game.PostPosition(game.WatchPost).Value :
                game.OnPatrol ? (game.WatchingEnemyPatrol ? other : own) ?? (float)center : (float)center;
            float along=travel+subject-(float)center;
            float anchor=march ? _route.X : 68+Mathf.Repeat(92+along,576);
            float x=anchor+((float)center-subject);
            AimCamera(game,anchor,pose);
            if(game.Front && b!=null)
                _approach.Sample(b,t,time,anchor-subject,subject,game.Effects,game.Bulletin,own,other,game);
            else _approach?.Reset();
            _weather.Sample(_camera,b?.Weather ?? (march ? game.Run.Weather : RangeWeather.Calm),time);
            bool newWest=_ours!=h;
            if(newWest)
            {
                _west?.Dispose();
                _ours=h;
                _west=new OperationModel(_root,h,true,_steel,_flat,_sprites);
            }
            Place(_west,pose,x);
            Sample(game,_west,pose,time,t,travel,newWest);
            ProjectGround(h,pose,x,anchor,march ? 68+travel : 160+along);
            _scope.enabled=game.Contact;
            _remote.gameObject.SetActive(game.Contact);
            if(game.Contact && b?.VisiblePose is OpPose east)
            {
                bool newEast=_theirs!=east.Hull;
                if(newEast)
                {
                    _east?.Dispose();
                    _theirs=east.Hull;
                    _east=new OperationModel(_remote,_theirs,false,_steel,_flat,_sprites);
                }
                _scope.orthographicSize=((float)_theirs.Width+15)/4;
                east=Suspension(east,t);
                Place(_east,east,100);
                ProjectScope(_east,east);
                Sample(game,_east,east,time,t,(float)(-east.X-t*east.Velocity),newEast);
            }
            else if(_east!=null)
            {
                _east.Dispose();
                _east=null;
                _theirs=null;
            }
            Array.Clear(_used,0,_used.Length);
            if(game.Playing && game.Effects && game.Progress>=.15f)
            {
                foreach(var f in b.Flights)
                {
                    if(!f.Friendly && !game.Contact) continue;
                    Tracer(f,game.ShotProgress,(float)(x-center),0);
                    if(game.Contact && b.VisiblePose is OpPose p)
                        Tracer(f,game.ShotProgress,(float)(100-p.X-p.Velocity*t),Relay);
                }
            }
            for(int k=0;k<_lines.Length;k++)
                for(int i=_used[k];i<_lines[k].Count;i++)
                    if(_lines[k][i].gameObject.activeSelf) _lines[k][i].gameObject.SetActive(false);
        }

        private static void Place(OperationModel model,OpPose pose,float x)
        {
            var offset=pose.WorldVector(new OpPoint(-pose.Hull.Width*.5,0));
            model.Root.localScale=new Vector3(pose.East ? -1 : 1,1,1);
            model.Root.localRotation=Quaternion.Euler(0,0,(float)(pose.East ? -pose.Pitch : pose.Pitch));
            model.Root.localPosition=new Vector3(x+(float)offset.X,(float)(pose.Y+offset.Y),0);
        }

        private void Sample(BastionOperation game,OperationModel model,OpPose pose,float time,float t,float distance,bool fresh)
        {
            var h=pose.Hull;
            var b=game.Run?.Battle;
            float swing=fresh || !game.Playing ? 1 : Mathf.Clamp01(game.Progress/.15f);
            float roof=Mathf.Lerp(pose.East ? _enemyRoof : _roof,(float)h.Roof.Angle,swing);
            float gun=Mathf.Lerp(pose.East ? _enemyGun : _gun,(float)h.Bow.Angle,swing);
            bool live=game.Playing && game.Progress>=.15f;
            float age=live ? game.ShotProgress*(float)game.PhaseDuration : 10;
            bool observe=!game.Playing || live && game.ShotProgress+1e-6>=(pose.East ? b.EnemyReveal : b.Reveal);
            model.Sample(time,distance,roof,gun,h.Roof.Status=="fired" ? age : 10,
                h.Bow.Status=="fired" ? age : 10,h.Bow.Weapon,game.Cutaway,game.Effects,
                t,observe,!fresh && live && time>_start,(float)pose.Y,(float)pose.Pitch,
                pose.East ? null : _route,game.Domestic,Rotation(game),game.Designing && game.DemonstrateLift,
                !pose.East && game.ShaftCutaway,swing,game.ShotProgress);
            if(!live || !observe || (pose.East ? _otherHit : _hit)) return;
            if(pose.East) _otherHit=true; else _hit=true;
            if(!game.Effects || fresh) return;
            foreach(var f in b.Flights)
            {
                if(!f.Hit || pose.East!=f.Friendly) continue;
                var point=pose.Local(f.End,f.Path.Instant ? 0 : f.Until-f.Age);
                if(f.ShieldHit)
                {
                    if(pose.East) model.RemoteFieldHit(point,f.ShieldNormal,time);
                    continue;
                }
                model.Contact(point,pose.LocalVector(f.Path.Tangent(f.Until)).Unit,f.Path.Effect,time);
            }
        }

        private void Tracer(OpFlight f,float t,float offset,float y)
        {
            bool ray=f.Path.Instant;
            double phase=ray ? 0 : f.Until-f.Age;
            if(t>phase+.03 && (!ray || t>.24f))
            {
                if(f.Reflection.Length>.01 && t<phase+.27)
                    Line(f.End,f.End+f.Reflection.Unit*(70*(t-phase)),offset,y,Trail.Shell);
                return;
            }
            double a=ray ? f.Until : Math.Min(f.Until,f.Age+t);
            var style=f.Path.Spec?.Rocket==true ? Trail.Rocket :
                f.Path.Effect==RangeWeapon.Plasma ? Trail.Energy :
                ray && f.Path.Effect!=RangeWeapon.MachineGun ? f.Path.Spec!=null ? Trail.Beam : Trail.Energy :
                Trail.Shell;
            Line(f.Path.At(ray ? 0 : Math.Max(0,a-.042)),f.Path.At(a),offset,y,style);
        }

        private void Line(OpPoint a,OpPoint z,float dx,float dy,Trail style)
        {
            var camera=dy==0 ? _camera : _scope;
            float radius=camera.orthographicSize*camera.aspect+1;
            float center=camera.transform.position.x;
            if(Math.Min(a.X,z.X)+dx>center+radius || Math.Max(a.X,z.X)+dx<center-radius) return;
            var line=Borrow(style);
            var v=z-a;
            line.localPosition=new Vector3(dx+(float)a.X,dy+(float)a.Y);
            line.localScale=new Vector3((float)v.Length,1,1);
            line.localRotation=Quaternion.Euler(0,0,(float)(Math.Atan2(v.Y,v.X)*180/Math.PI));
            line.gameObject.SetActive(true);
        }

        public void Dispose()
        {
            if(_scope) { _scope.enabled=false; _scope.targetTexture=null; }
            if(Screen) { Screen.Release(); Object.Destroy(Screen); }
            _east?.Dispose(); _west?.Dispose(); _weather.Dispose(); _approach?.Dispose();
            if(_root)
            {
                _root.gameObject.SetActive(false);
                foreach(var f in _root.GetComponentsInChildren<MeshFilter>(true))
                    if(f.sharedMesh && f.sharedMesh.name.StartsWith("Showcase ",StringComparison.Ordinal))
                        Object.Destroy(f.sharedMesh);
            }
            foreach(var m in new[]{_flat,_steel,_sprites,_sky,_bed,_sky2,_bed2,_nextBed})
                if(m) Object.Destroy(m);
        }
    }
}
