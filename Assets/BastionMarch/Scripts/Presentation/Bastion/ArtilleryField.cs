using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    internal sealed partial class FirstMarchLandscape
    {
        internal void ExtendRange(Transform root, FirstMarchRoad road, Material[] roads, Material flat)
        {
            // The first survey spans -96..480. Each new strip meets it at
            // exactly one shared edge. Static geometry spans the scout route.
            for (int i=1;i<roads.Length;i++)
            {
                var chunk = ArtilleryField.Node(root, "Quarry "+i);
                chunk.localPosition = new Vector3(i*576,0);
                if (i == 1) _secondSurvey = chunk;
                BuildRoad(chunk,road,roads[i]);
                Roadside(chunk,road,flat);
            }
        }

        internal void Relay(float x, float y)
        {
            float delta=x-3240;
            _far.position = new Vector3(95.1f-delta*.022f,y+1.24f);
            _middle.position = new Vector3(66.8f-delta*.086f,y);
            _sky.SetVector("_Observer",new Vector4(99-delta*.01f,y+2.4f,0,0));
        }

        internal void Sight(float x, bool mobile)
        {
            _far.position = new Vector3(x*.978f-13,1.24f);
            _middle.position = new Vector3(x*(mobile ? .94f : .874f),0);
            _sky.SetVector("_Observer",new Vector4(x*.99f,2.4f,0,0));
        }
    }

    /// <summary>The opponent scope has its own projection and is fed only
    /// a disclosed silhouette. No enemy model or transform follows a hidden
    /// target in the camera used for the player's firing line.</summary>
    internal sealed partial class ArtilleryField : IDisposable
    {
        internal readonly RenderTexture Image;
        internal readonly Transform Body;
        private readonly Camera _camera, _scope;
        private readonly Transform _root, _remote, _target;
        private readonly FirstMarchExterior _ours, _theirs;
        private readonly LongGun _mount, _otherMount;
        private readonly LongGunDamage _damage, _strike;
        private readonly LongGunScout _patrol, _intruder;
        private readonly FirstMarchLandscape _land;
        private readonly ShowcaseCrew _people = new();
        private readonly ArtilleryDetail _detail;
        private Transform _selection;
        private Guid? _selected;
        private readonly ShowcaseInterior _kit = new();
        private readonly Transform[] _rounds = new Transform[12];
        private readonly Func<float,float> _ground = _ => -(float)GunneryArc.Deck;
        private readonly Material _steel, _sprites, _flat, _scopeSky;
        private readonly Material[] _relayRoads;
        private readonly Transform _survey;
        private readonly FirstMarchLandscape _relay;
        private readonly Material[] _roads;
        private readonly QuarryCrossing _crossing;
        private readonly ArcWeatherView _weather;
        private bool _fromEast;
        private float? _lastFix;
        private Transform _rooms;
        private readonly GunneryRange _battle;
        private float _time, _blast = 5, _otherBlast = 5, _hit = 5, _splash = 5;
        private int _appearance = -1;
        private Vector2 _localPoint, _remotePoint;
        private const float ScopeY = -360;

        internal ArtilleryField(Transform parent, Camera camera, Material steel, Material flat, Material sky,
            Material ground, Material sprites, GunneryRange range)
        {
            _camera = camera;
            _battle = range;
            _steel = steel;
            _flat = flat;
            _sprites = sprites;
            _root = Node(parent, "Artillery line");
            var road = new FirstMarchRoad(_=>0);
            var ridge = Node(_root, "Quarry");
            _land = new FirstMarchLandscape(ridge,road,sky,ground,flat);
            Material Copy(Material source) => new(source) { hideFlags = HideFlags.DontSave };
            _roads = new Material[1+(range.Extent-480+575)/576];
            _roads[0]=ground;
            for (int i=1;i<_roads.Length;i++) _roads[i]=Copy(ground);
            _land.ExtendRange(ridge,road,_roads,flat);
            if (range.Mobile)
            {
                _crossing=new QuarryCrossing(_root,steel,flat,sprites);
                _weather=new ArcWeatherView(_root,flat,sprites);
            }
            float x=(float)range.Own.Center-24;
            ground.SetVector("_Vehicle",new Vector4(x,1,1,1));
            Body = Node(_root,"Home battery");
            Body.localPosition = new Vector3(x,(float)GunneryArc.Deck);
            _ours = new FirstMarchExterior(Body, range.Own.Equipment, steel, flat, sprites, true);
            _mount = new LongGun(Body,steel,flat,sprites);
            _detail = new ArtilleryDetail(Body,range.Own,_people,flat,sprites);
            if (range.Mobile) _homeFx=new RangeFx(Body,steel,flat,sprites);
            else _damage = new LongGunDamage(Body,flat,sprites);
            _patrol = new LongGunScout(_root,steel,flat,sprites,false);
            _intruder = new LongGunScout(_root,steel,flat,sprites,true);

            // The monitor depicts a known exterior type, never live enemy
            // compartments, crew, power, magazine or a hidden world origin.
            _remote = Node(_root,"Optical relay");
            _remote.gameObject.SetActive(false);
            _scopeSky = Copy(sky);
            _survey=Node(_remote,"Sighted ground");
            _relayRoads=new Material[range.Mobile ? 4 : 1];
            for (int i=0;i<_relayRoads.Length;i++)
            {
                _relayRoads[i]=Copy(ground);
                _relayRoads[i].SetVector("_Vehicle",new Vector4(-200,0,0,0));
                _relayRoads[i].SetVector("_Opponent",new Vector4(124,1,1,1));
            }
            _relay=new FirstMarchLandscape(_survey,road,_scopeSky,_relayRoads[0],flat);
            _relay.ExtendRange(_survey,road,_relayRoads,flat);
            _relay.Move(100,0);
            _remote.localPosition = new Vector3(0,ScopeY);
            // The quarry shader samples world coordinates, including the
            // offset used to keep the optical relay outside the main view.
            _scopeSky.SetVector("_Observer",new Vector4(99,ScopeY+2.4f,0,0));
            _target = Node(_remote,"Sighted hull");
            _target.localScale = new Vector3(-1,1,1);
            _target.localPosition = new Vector3(124,(float)GunneryArc.Deck);
            _theirs = new FirstMarchExterior(_target,FirstMarchBattery.Create(MarchChassis.Tracked,true),
                steel,flat,sprites,true);
            _ = new DuelLivery(_target,true,flat);
            _otherMount = new LongGun(_target,steel,flat,sprites);
            if (range.Mobile) _remoteFx=new RangeFx(_target,steel,flat,sprites);
            else _strike = new LongGunDamage(_target,flat,sprites);
            Image = new RenderTexture(1000,460,24,RenderTextureFormat.ARGB32)
                { name = "Optical range", hideFlags = HideFlags.DontSave };
            Image.Create();
            _scope = Object.Instantiate(camera,_remote);
            _scope.name = "Observer camera";
            _scope.tag = "Untagged";
            if (_scope.TryGetComponent<AudioListener>(out var listener)) listener.enabled = false;
            _scope.targetTexture = Image;
            _scope.depth = camera.depth-2;
            _scope.orthographicSize = 13;
            _scope.aspect = 1000f/460;
            _scope.transform.position = new Vector3(100,ScopeY+10,-50);
            for (int i=0;i<_rounds.Length;i++)
            {
                var b = new ShowcaseBatch();
                b.Triangle(-2,.04f,0,.12f,0,-.12f,-6.8f,0xf3913e);
                b.Disc(0,0,.32f,.11f,-6.9f,0xfffcbb);
                _rounds[i] = b.Finish(_root,"Artillery round",flat).transform;
                _rounds[i].gameObject.SetActive(false);
            }
        }

        internal void Frame(BastionArtillery view)
        {
            float height=1600/Mathf.Max(.1f,_camera.aspect);
            float visible=view.HudVisible ? Mathf.Max(170,height-ArtilleryControls.Header-ArtilleryControls.Height(view.Mobile)) : height;
            float mid=view.HudVisible ? ArtilleryControls.Header+visible/2 : height/2;
            float center=view.HudVisible ? 542 : 800;
            float scale=Mathf.Min(view.HudVisible ? 17.4f : 27, visible/27.5f);
            float x=view.HomeX, y=11.6f;
            if (view.FollowScout && view.Patrol is float patrol)
            {
                x=patrol;
                y=2.2f;
                scale=Mathf.Min(55,visible/10);
                if (view.Mobile)
                {
                    const float gap=(float)(RangeIntel.GapWest+RangeIntel.GapEast)/2;
                    float blend=Mathf.SmoothStep(1,0,Mathf.InverseLerp(22,84,Mathf.Abs(patrol-gap)));
                    x=Mathf.Lerp(x,gap,blend);
                    y=Mathf.Lerp(y,.6f,blend);
                    scale=Mathf.Lerp(scale,Mathf.Min(22,visible/17),blend);
                }
            }
            else if (view.Cutaway)
            {
                y=10.5f;
                scale=Mathf.Min(view.HudVisible ? 19 : 29,visible/24.5f);
            }
            float axis = x+(800-center)/scale;
            view.Lens.Frame(_camera, new Vector3(axis, y+(mid-height/2)/scale,-50), height/(2*scale));
            _land.Sight(_camera.transform.position.x,view.Mobile);
            _weather?.Sample(_camera,_battle.Weather,_time);
        }

        internal void Mark(BastionArtillery view)
        {
            _detail.Sample(view);
            if (_selected!=view.Selected.Id)
            {
                Clear(_selection);
                _selection=Node(Body,"Post selection");
                ShowcaseRooms.HighlightPost(_selection,view.Selected,_flat);
                _selected=view.Selected.Id;
            }
            _selection.gameObject.SetActive(view.Cutaway && view.HudVisible && !view.FollowScout);
        }

        internal void Reveal(BastionArtillery view)
        {
            Mark(view);
            bool cut=view.Cutaway;
            _ours.SetCutaway(cut);
            var battery=_battle.Own;
            var repair=battery.Repair;
            int appearance = cut ? HashCode.Combine(battery.Power,repair.LocationId,repair.State,
                battery.Equipment.Hull.ModuleCount,view.Hazards.MedicalAt,view.Hazards.TotalWounded) : -1;
            if (appearance == _appearance && (!cut || repair.Hits.Count==0)) return;
            _appearance=appearance;
            _homeFx?.Crew(null,_people);
            Clear(_rooms);
            _rooms=null;
            _kit.BeginLayout();
            if (!cut) return;
            _rooms=Node(Body,"Action stations");
            ShowcaseRooms.March(_rooms,battery.Layout,_kit,_people,_steel,_sprites,battery.Power,view.Shaft,
                repairTeam:repair.RepairTeamId);
            _homeFx?.Crew(_rooms,_people);
        }

        internal void Sample(BastionArtillery view, float dt)
        {
            _time+=dt;
            _kit.Tick(dt);
            _detail.Sample(view);
            var own = _battle.Own;
            float t = view.ShellTime;
            float left=view.HomeX-24;
            Body.localPosition=new Vector3(left,(float)GunneryArc.Deck);
            for (int i=0;i<_roads.Length;i++)
                _roads[i].SetVector("_Vehicle",new Vector4(left-i*576,1,1,1));
            if (view.NewLaunch && view.Effects)
            {
                if (_battle.Last.Roof.Work == GunneryWork.Fire) _blast=0;
                foreach (var projectile in _battle.Last.Flights)
                    if (!projectile.Friendly && projectile.Age == 0) _otherBlast=0;
            }
            if (view.Playing && !view.Mobile)
            {
                foreach (var e in _battle.Last.Events)
                {
                    if (!view.Crossed((float)e.Time)) continue;
                    float x=(float)e.Strike.Point.X;
                    float y=(float)e.Strike.Point.Y-(float)GunneryArc.Deck;
                    float home=Mathf.Lerp((float)own.Motion.From,(float)own.Center,(float)e.Time);
                    if (Mathf.Abs(x-home)<36)
                    {
                        _localPoint=new Vector2(x-home+24,y);
                        _hit=0;
                    }
                    if (view.Sighting is decimal enemy && Mathf.Abs(x-(float)enemy)<36)
                    {
                        _remotePoint=new Vector2(24+(float)(enemy-(_battle.ObservedTravel ?? 0)*(1-e.Time))-x,y);
                        _splash=0;
                    }
                }
            }

            _ours.Sample(view.HomeX-(float)own.Origin,_ground,own.Power,view.Playing ? (float)own.Motion.Travel : 0,dt);
            _mount.Sample(view.Order.Angle,view.Effects ? _blast : 5,own.Operable);
            _damage?.Sample(_time,own.Equipment,own.Repair.State == DamageControlState.Repairing ||
                own.Repair.State == DamageControlState.Stabilizing && own.Repair.RemainingSteps==0
                ? own.Repair.TargetId : null,view.Cutaway);
            _damage?.Impact(_localPoint,_hit);
            bool seen = view.Sighting.HasValue;
            if (_remote.gameObject.activeSelf != seen) _remote.gameObject.SetActive(seen);
            if (seen)
            {
                // The relay camera keeps the identified hull centred. Shift
                // the surveyed ground and shadows only while optics are live.
                if (view.Mobile && view.EnemyX is float fix)
                {
                    float bed=fix-1750;
                    _survey.localPosition=new Vector3(100-bed,0);
                    _relay.Relay(fix,ScopeY);
                    for (int i=0;i<_relayRoads.Length;i++)
                        _relayRoads[i].SetVector("_Opponent",new Vector4(bed+24-i*576,1,1,1));
                }
                float travel=(_lastFix-view.EnemyX) ?? 0;
                _theirs.Sample(_theirs.Distance+travel,_ground,true,dt>0 ? travel/dt : 0,dt);
                _otherMount.Sample(_battle.EnemyAngle ?? 50,view.Effects ? _otherBlast : 5,true);
                _strike?.Impact(_remotePoint,_splash);
            }
            else _splash=_otherBlast=5;

            _lastFix=view.EnemyX;
            if (_crossing!=null)
            {
                var intel=view.Observer;
                if (intel.BridgeWork>0 && intel.BridgeWork<RangeIntel.BridgePhases)
                    _fromEast=!(intel.Engineers && intel.PatrolX==RangeIntel.StopWest);
                var mission=_fromEast ? intel.EnemyMission : intel.Mission;
                _crossing.Sample(view.BridgeProgress,_fromEast,_time,
                    mission is EngineerMission.Foot or EngineerMission.Carrier);
                _patrol.Mission(intel.Mission,intel.Dismounted,intel.BuildWork>0);
                _intruder.Mission(intel.EnemyMission ?? EngineerMission.Scout,intel.EnemyDismounted,
                    intel.BridgeWork>0 && !intel.BridgeKnown && intel.EnemyPatrolX==RangeIntel.StopEast);
                Effects(view);
            }
            _patrol.Sample(view.Patrol,_time,_battle.Intel.Patrol==ScoutStatus.Returning);
            _intruder.Sample(view.OtherPatrol,_time,false);
            int next=0;
            if (view.Playing && view.Effects)
            {
                foreach (var shell in _battle.Last.Flights)
                {
                    if (!shell.Friendly && !seen) continue;
                    if (shell.Age==0 && t<=0 || t>(float)shell.Until) continue;
                    var arc=shell.Arc;
                    decimal age=shell.Age+(decimal)t;
                    var p=arc.At(age);
                    float angle = Mathf.Atan2((float)(arc.SpeedY-GunneryArc.Gravity*age),
                        (float)arc.VelocityXAt(age))*Mathf.Rad2Deg;
                    void Show(float x,float y)
                    {
                        if (next>=_rounds.Length) return;
                        var mark=_rounds[next++];
                        mark.gameObject.SetActive(true);
                        mark.SetPositionAndRotation(new Vector3(x,y),Quaternion.AngleAxis(angle,Vector3.forward));
                    }
                    if (Mathf.Abs((float)p.X-view.HomeX)<37) Show((float)p.X,(float)p.Y);
                    if (view.EnemyX is float enemy && Mathf.Abs((float)p.X-enemy)<35)
                        Show((float)p.X-enemy+100,ScopeY+(float)p.Y);
                }
            }
            for (int i=next;i<_rounds.Length;i++) _rounds[i].gameObject.SetActive(false);
            _blast+=dt;
            _otherBlast+=dt;
            _hit+=dt;
            _splash+=dt;
            view.Frame();
        }

        internal static Transform Node(Transform parent, string label)
        {
            var node = new GameObject(label).transform;
            node.SetParent(parent,false);
            return node;
        }

        private static void Clear(Transform root)
        {
            if (!root) return;
            root.gameObject.SetActive(false);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;
                if (!mesh || !mesh.name.StartsWith("Showcase",StringComparison.Ordinal)) continue;
                filter.sharedMesh=null;
                Object.Destroy(mesh);
            }
            Object.Destroy(root.gameObject);
        }

        public void Dispose()
        {
            if (_scope) { _scope.enabled=false; _scope.targetTexture=null; }
            if (Image) { Image.Release(); Object.Destroy(Image); }
            _ours.Dispose();
            _theirs.Dispose();
            _mount.Dispose();
            _otherMount.Dispose();
            _damage?.Dispose();
            _strike?.Dispose();
            _homeFx?.Dispose();
            _remoteFx?.Dispose();
            _patrol.Dispose();
            _intruder.Dispose();
            _crossing?.Dispose();
            _weather?.Dispose();
            _kit.Dispose();
            _people.Dispose();
            Clear(_root);
            for (int i=1;i<_roads.Length;i++) if (_roads[i]) Object.Destroy(_roads[i]);
            foreach (var m in _relayRoads) if (m) Object.Destroy(m);
            if (_scopeSky) Object.Destroy(_scopeSky);
        }
    }
}
