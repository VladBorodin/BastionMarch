using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using Object=UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    // Two disjoint sets. The telescope is dormant until an actual sighting.
    // Metres are translated together at the camera and at each flight sample.
    internal sealed class OperationTheatre : IDisposable
    {
        private const float Relay=-360;
        private readonly Camera _camera,_scope;
        private readonly Transform _root,_remote;
        private readonly Material _nextBed;
        private readonly Material _flat,_steel,_sprites,_sky,_bed,_sky2,_bed2;
        private readonly FirstMarchLandscape _ground;
        private readonly ArcWeatherView _weather;
        private readonly Transform[] _lines=new Transform[32];
        private int _used;
        private OperationModel _west,_east;
        private OperationHull _ours,_theirs;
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
            _ground=new FirstMarchLandscape(_root,road,_sky,_bed,_flat);
            _nextBed=Make(bed);
            _ground.ExtendRange(_root,road,new[]{_bed,_nextBed},_flat);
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
            for(int i=0;i<_lines.Length;i++)
            {
                var shape=new ShowcaseBatch();
                int core=i%2==0 ? 0xffc167 : 0x9fe5fa;
                shape.Rect(0,-.085f,1,.17f,-8,core);
                shape.Rect(0,-.036f,1,.072f,-8.1f,0xfff9d5);
                _lines[i]=shape.Finish(_root,"Tracer",_flat).transform;
                _lines[i].gameObject.SetActive(false);
            }
        }

        internal void Reset(float time)
        {
            _ours=null;
            _start=time;
            _hit=_otherHit=true;
        }

        internal void Before(OperationEngagement b)
        {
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

        internal void Display(BastionOperation game,float time)
        {
            var h=game.Hull;
            var stage=game.Run?.Stage;
            var b=game.Combat ? game.Run.Battle : null;
            bool march=stage==OpStage.March;
            float t=game.Playing ? Mathf.Clamp01((game.Progress-.15f)/.85f) : 1;
            var pose=b?.WestPose ?? new OpPose(h,100,false,march ? 2 : 1.75,
                march ? .53*Math.Sin(time*1.6)+.18*Math.Cos(time*3) : 0);
            double center=pose.X+t*pose.Velocity;
            float travel=march ? game.Transit*Mathf.Min((float)h.Cruise,8) :
                b==null ? 0 : (float)(center-(game.Run.Place==OpPlace.Redoubt ? 1090 : 1390));
            // The road repeats every 576 metres. Never reverse the scenery
            // when the vehicle continues to move forward.
            float x=68+Mathf.Repeat(92+travel,576);
            float focus=b!=null ? game.Zoom>1 ? 488 : 523 : stage==OpStage.March ? 800 : 540;
            float middle=b!=null ? 342 : march ? 430 : 409;
            float scale=Mathf.Min((b!=null ? 928 : march ? 1310 : 977)/((float)h.Width+12),22)*game.Zoom;
            float height=Mathf.Max(900,1600/_camera.aspect);
            float pan=0;
            if(game.Zoom>1 && game.Plan.Priority>=0)
                pan=(float)(h.Rooms[game.Plan.Priority].Center.X-h.Width*.5);
            _camera.orthographicSize=height/(2*scale);
            _camera.transform.position=new Vector3(x+pan+(800-focus)/scale,6.6f+(middle-450)/scale,-50);
            _ground.Sight(x,true);
            _bed.SetVector("_Vehicle",new Vector4(x-24,1,1,1));
            _nextBed.SetVector("_Vehicle",new Vector4(x-600,1,1,1));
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
            _scope.enabled=game.Contact;
            _remote.gameObject.SetActive(game.Contact);
            if(game.Contact && b?.VisiblePose is OpPose east)
            {
                bool newEast=_theirs!=east.Hull;
                if(newEast)
                {
                    _theirs=east.Hull;
                    _east=new OperationModel(_remote,_theirs,false,_steel,_flat,_sprites);
                }
                _scope.orthographicSize=((float)_theirs.Width+15)/4;
                Place(_east,east,100);
                Sample(game,_east,east,time,t,(float)(-east.X-t*east.Velocity),newEast);
            }
            else if(_east!=null)
            {
                _east.Dispose();
                _east=null;
                _theirs=null;
            }
            _used=0;
            if(game.Playing && game.Effects && game.Progress>=.15f)
            {
                foreach(var f in b.Flights)
                {
                    Tracer(f,t,(float)(x-center),0);
                    if(game.Contact && b.VisiblePose is OpPose p)
                        Tracer(f,t,(float)(100-p.X-p.Velocity*t),Relay);
                }
            }
            for(int i=_used;i<_lines.Length;i++)
                if(_lines[i].gameObject.activeSelf) _lines[i].gameObject.SetActive(false);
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
            float age=live ? t*(float)BastionOperation.PhaseSeconds : 10;
            bool observe=!game.Playing || live && t+1e-6>=(pose.East ? b.EnemyReveal : b.Reveal);
            model.Sample(time,distance,roof,gun,h.Roof.Status=="fired" ? age : 10,
                h.Bow.Status=="fired" ? age : 10,h.Bow.Weapon,game.Cutaway,game.Effects,
                t,observe,!fresh && live && time>_start,(float)pose.Y);
            if(!live || !observe || (pose.East ? _otherHit : _hit)) return;
            if(pose.East) _otherHit=true; else _hit=true;
            if(!game.Effects || fresh) return;
            foreach(var f in b.Flights)
            {
                if(!f.Hit || pose.East!=f.Friendly) continue;
                var point=pose.Local(f.End,f.Path.Instant ? 0 : f.Until-f.Age);
                model.Contact(point,pose.LocalVector(f.Path.Tangent(f.Until)).Unit,f.Path.Weapon,time);
            }
        }

        private void Tracer(OpFlight f,float t,float offset,float y)
        {
            bool ray=f.Path.Instant;
            double phase=ray ? 0 : f.Until-f.Age;
            if(t>phase+.03 && (!ray || t>.24f))
            {
                if(f.Reflection.Length>.01 && t<phase+.27)
                    Line(f.End,f.End+f.Reflection.Unit*(70*(t-phase)),offset,y,false);
                return;
            }
            double a=ray ? f.Until : Math.Min(f.Until,f.Age+t);
            Line(f.Path.At(ray ? 0 : Math.Max(0,a-.042)),f.Path.At(a),offset,y,
                f.Path.Weapon==RangeWeapon.Plasma || ray && f.Path.Weapon!=RangeWeapon.MachineGun);
        }

        private void Line(OpPoint a,OpPoint z,float dx,float dy,bool blue)
        {
            if(Math.Min(a.X,z.X)+dx>400 || Math.Max(a.X,z.X)+dx<0) return;
            if((_used%2==1)!=blue && _used<_lines.Length) _lines[_used++].gameObject.SetActive(false);
            if(_used>=_lines.Length) return;
            var line=_lines[_used++];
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
            _east?.Dispose(); _west?.Dispose(); _weather.Dispose();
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
