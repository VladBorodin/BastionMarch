using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace BastionMarch.Presentation.Bastions
{
    [DisallowMultipleComponent]
    public sealed class BastionArtillery : MonoBehaviour
    {
        public const double PhaseSeconds = .94;
        [SerializeField] private bool _mobile;
        public bool Mobile => _mobile;
        public bool Effects { get; private set; }=true;
        public bool LogOpen => _mobile && _panel.LogOpen;
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _steelShader, _skyShader, _spriteShader, _bedShader;
        private Material _steel, _flat, _sky, _sprites, _bed;
        private Transform _runtime;
        private ArtilleryField _field;
        private ArtilleryControls _panel;
        private string _locale;
        private bool _baseEffects = true;
        internal TrackingMagnifier Lens;
        internal readonly ShowcaseRooms.ShaftDisplay Shaft = new();
        public bool ShaftCutaway => Shaft.Cutaway;
        private double _clock;
        private float _aspect, _previousShell;
        private float? _previousPatrol;
        private RangeIntelView _previousIntel;
        private bool _manualSelection;
        private readonly Dictionary<Guid,(int health,int team,bool working,int morale)> _stations=new();
        private DamageControlReport _lastRepair;
        private RangeFireReport _lastFires;
        private RangeHazardReport _lastHazards;
        private int _lastPackages,_lastMagazines;
        internal int Packages => BeforeHit ? _lastPackages : Battle.Own.Packages;
        internal int Magazines => BeforeHit ? _lastMagazines : Battle.Own.Magazines;
        internal RangeHazardReport Hazards => BeforeHit ? _lastHazards : Battle.Own.Hazards;
        private float _impactTime;
        internal bool BeforeHit => Mobile && Playing && ShellTime<_impactTime;
        internal RangeFireReport FireReport => BeforeHit ? _lastFires : Battle.Own.Fires;
        internal int VisibleFires => FireReport.Count;
        internal DamageControlReport VisibleRepair => BeforeHit ? _lastRepair : Battle.Own.Repair;
        internal int Health(ModuleInstance post) => BeforeHit ? _stations[post.Id].health : post.CurrentDurability;

        internal (int health,int team,bool working,int morale) Station(ModuleInstance post)
        {
            if (BeforeHit) return _stations[post.Id];
            var own=Battle.Own;
            var duty=own.Layout.Crew.Assignments.FirstOrDefault(b=>b.Current==post &&
                b.Brigade.Id!=own.Repair.RepairTeamId);
            return (post.CurrentDurability,duty?.Brigade.Number ?? 0,duty?.Working ?? false,duty?.Brigade.Morale ?? 0);
        }
        public Camera ViewCamera => _camera;
        public GunneryRange Battle { get; private set; }
        public bool Ready => Battle != null && _locale != null;
        public bool Playing { get; private set; }
        public bool Paused { get; private set; }
        public bool Planning => !Playing && !Battle.Resolving;
        public bool CanInterrupt => Playing && !Paused && Battle.CanInterrupt;
        public bool HudVisible { get; private set; } = true;
        public bool Cutaway { get; private set; }
        public bool FollowScout { get; private set; }
        public bool Repeat { get; private set; }
        public int Speed { get; private set; } = 1;
        public int Duration { get; private set; } = 12;
        public ModuleInstance Selected { get; private set; }
        public GunneryOrder Order { get; private set; }
        private RangeWeapon _roofType, _bowType;
        private bool _patrolTarget;
        public bool OtherEnabled { get; private set; }

        // Selecting a station changes the edit focus. The other station keeps
        // its own shell type or deck/interception order. Only the primary
        // command has authority over travel, weather and the patrol.
        public GunneryOrder RoofOrder => !Order.Direct ? Order :
            new GunneryOrder(Order.X,Order.Radius,Order.Angle,OtherEnabled,weapon:_roofType);
        public GunneryOrder BowOrder => Order.Direct ? Order :
            new GunneryOrder(Order.X,fire:OtherEnabled,weapon:_bowType,deck:Order.Deck,intercept:_patrolTarget);
        private GunneryOrder? Companion => !OtherEnabled ? null : Order.Direct ? RoofOrder : BowOrder;
        public float Progress => Playing ? (float)(_clock/PhaseSeconds) : 1;
        public float ShellTime => Mathf.Clamp01((Progress-.12f)/.88f);
        internal bool NewLaunch => Playing && _previousShell<=0 && ShellTime>0;
        internal bool Crossed(float t) => _previousShell<t && ShellTime>=t;
        // The resolver already knows the end of the move. Wait until the
        // animation reaches sight range before opening the optical relay.
        private bool InSight(float x) => Mathf.Abs(x-HomeX)<=(float)Battle.Sight ||
            Battle.Own.Radio && Patrol is float p && Mathf.Abs(x-p)<=(float)Battle.Sight;
        internal RangeIntelView Observer => Playing && !_previousIntel.Visual &&
            Battle.Intel.IdentifiedX is decimal x && !InSight((float)x)
            ? _previousIntel : Battle.Intel;
        internal decimal? Sighting => Battle.Practice ? Battle.IdentifiedX : Observer.IdentifiedX;
        internal float HomeX => Mathf.Lerp((float)Battle.Own.Motion.From,(float)Battle.Own.Center,ShellTime);
        internal float? EnemyX => (float?)(Sighting-(Battle.ObservedTravel ?? 0)*(1-(decimal)ShellTime));
        internal float? OtherPatrol
        {
            get
            {
                float? current=(float?)Battle.Intel.EnemyPatrolX;
                if (!_mobile || !Playing || !current.HasValue) return current;
                if (_previousIntel.EnemyPatrolX is decimal previous)
                    return Mathf.Lerp((float)previous,current.Value,Progress);
                return InSight(current.Value) ? current : null;
            }
        }
        internal float BridgeProgress
        {
            get
            {
                int now=Observer.BridgeWork;
                if (!Playing || now!=_previousIntel.BridgeWork+1) return now/(float)RangeIntel.BridgePhases;
                return (now-1+Progress)/RangeIntel.BridgePhases;
            }
        }
        internal bool CanIssue => Planning && (!RoofOrder.Fire || Battle.TryForecast(RoofOrder,out _));
        public float? Patrol
        {
            get
            {
                float? current=(float?)Battle.Intel.PatrolX;
                if (!Playing || !current.HasValue) return current;
                return Mathf.Lerp(_previousPatrol ?? (float)Battle.Own.Motion.From,current.Value,Progress);
            }
        }

        private void Awake()
        {
            if (!_camera || !_steelShader || !_skyShader || !_spriteShader || !_bedShader)
                throw new InvalidOperationException("Artillery scene references are missing.");
            Material Make(Shader shader) => new(shader) { hideFlags = HideFlags.DontSave };
            _steel=Make(_steelShader);
            _flat=Make(_steelShader);
            _flat.SetFloat("_Wear",0);
            _sky=Make(_skyShader);
            _sprites=Make(_spriteShader);
            _bed=Make(_bedShader);
            _runtime=ArtilleryField.Node(transform,"Range command");
            if (EventSystem.current==null)
            {
                var events=ArtilleryField.Node(_runtime,"Artillery input").gameObject;
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            _panel=new ArtilleryControls(this,_runtime);
            Restart(!_mobile);
            GameSettingsPanel.Attach(this);
        }

        // A disclosed calibration target can never be carried into a new
        // blind engagement. Changing exercise creates a fresh sensor history.
        public bool Restart(bool practice, ulong? seed=null, bool shortStart=false)
        {
            if (Playing) return false;
            if (shortStart && !_mobile) return false;
            _panel.ResetWindows();
            _field?.Dispose();
            Battle=new GunneryRange(practice,seed ?? BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0),_mobile,shortStart,battleStations:_mobile);
            _field=new ArtilleryField(_runtime,_camera,_steel,_flat,_sky,_bed,_sprites,Battle);
            _panel.Bind(_field.Image);
            _manualSelection=Cutaway=FollowScout=Repeat=false;
            Lens = default;
            _clock=0;
            _impactTime=0;
            OtherEnabled=_patrolTarget=false;
            _roofType=RangeWeapon.Standard;
            _bowType=RangeWeapon.ContinuousLaser;
            _previousPatrol=null;
            _previousIntel=null;
            Duration=12;
            Speed=1;
            Selected=Battle.Own.Equipment.TurretPost;
            Order=_mobile ? new GunneryOrder(Battle.IdentifiedX ?? 3150,fire:practice,engineers:true)
                : new GunneryOrder(Battle.IdentifiedX ?? 1200);
            Frame();
            _field.Sample(this,0);
            Refresh();
            return true;
        }

        public bool Plan(GunneryOrder order,int duration)
        {
            if (!Planning || duration<1 || duration>DuelRange.MaximumDuration || !order.ValidFor(Battle.Own) ||
                order.Scout!=ScoutOrder.Keep && (!Battle.Own.Radio || Battle.Practice && !_mobile) ||
                order.Scout==ScoutOrder.Send && !Battle.Intel.CanSend ||
                order.Scout==ScoutOrder.Recall && !Battle.Intel.CanRecall) return false;
            Order=order;
            if (order.Direct)
            {
                _bowType=order.Weapon;
                _patrolTarget=order.Intercept;
            }
            else _roofType=order.Weapon;
            Duration=duration;
            _field.Sample(this,0);
            Refresh();
            return true;
        }

        internal bool Amend(decimal? x=null, decimal? radius=null, int? angle=null, bool? fire=null,
            ScoutOrder? scout=null, int? duration=null, MarchOrder? course=null, EngineerMission? mission=null, bool? search=null,
            RangeWeapon? weapon=null,int? deck=null,bool? intercept=null) =>
            Plan(new GunneryOrder(x ?? Order.X,radius ?? Order.Radius,angle ?? Order.Angle,
                fire ?? Order.Fire,scout ?? Order.Scout,course ?? Order.Course,false,
                search ?? (!scout.HasValue && Order.Search),weapon ?? Order.Weapon,deck ?? Order.Deck,
                intercept ?? Order.Intercept,mission ?? Order.Mission),duration ?? Duration);

        public bool SelectWeapon(RangeWeapon weapon,bool keepStationOrders=false)
        {
            if (!_mobile || !Planning || weapon<RangeWeapon.Standard || weapon>RangeWeapon.MachineGun)
                return false;
            bool switching=Order.Direct!=RangeArmament.Direct(weapon);
            bool transfer=switching && (OtherEnabled || keepStationOrders);
            bool fire=transfer ? OtherEnabled : Order.Fire;
            if (transfer) OtherEnabled=Order.Fire;
            return Amend(weapon:weapon,fire:fire,
                intercept:weapon==RangeWeapon.MachineGun && _patrolTarget);
        }

        public bool ToggleStation(bool bow)
        {
            if (!_mobile || !Planning) return false;
            if (bow==Order.Direct) return Amend(fire:!Order.Fire);
            OtherEnabled=!OtherEnabled;
            _field.Sample(this,0);
            Refresh();
            return true;
        }

        public bool Emergency(RangeEmergency request)
        {
            if (!Planning || !Battle.SetEmergency(Battle.Time,request)) return false;
            Refresh();
            return true;
        }

        public bool MagazineDrill()
        {
            if (!Planning || !Battle.DrillMagazine(Battle.Time)) return false;
            _panel.ResetWindows();
            FollowScout=Repeat=false;
            OtherEnabled=false;
            // Pause for the first alarm before requesting further action.
            Plan(new GunneryOrder(Order.X,fire:false,mission:Order.Mission),1);
            GoTo(Battle.Own.Equipment.Store.Id);
            Refresh();
            return true;
        }

        public void ToggleEffects()
        {
            if (!_mobile) return;
            Effects=!Effects;
            _field.Sample(this,0);
            Refresh();
        }

        public void ToggleLog()
        {
            if (!_mobile) return;
            if (!HudVisible) ToggleHud();
            _panel.Window(this,true);
        }

        internal void GoTo(Guid post)
        {
            if (!Battle.Own.Equipment.Hull.TryGetModule(post,out var module)) return;
            _panel.ResetWindows();
            FollowScout=false;
            if (!Cutaway) ToggleCutaway();
            Inspect(module.Position);
            Frame();
        }

        public bool SetAim(decimal x) => Amend(x:Math.Clamp(x,0,Battle.Extent));

        public bool SetWeather(RangeWeather weather)
        {
            if (!Planning || !Battle.SetWeather(Battle.Time,weather)) return false;
            _field.Sample(this,0);
            Refresh();
            return true;
        }

        public bool AimAhead() => !Order.Direct && Battle.LeadPoint(Order.Angle) is decimal x && Amend(x:x,radius:0);

        internal void ToggleExercise()
        {
            if (Battle.Practice)
            {
                if (Planning && Battle.SetMovingTarget(Battle.Time,!Battle.MovingTarget)) Refresh();
            }
            else Amend(scout:Order.Search ? ScoutOrder.Keep : ScoutOrder.Send,search:!Order.Search);
        }

        public bool AimContact()
        {
            if (Battle.IdentifiedX is decimal x) return Amend(x:x,radius:0);
            if (!(Battle.Intel.MinX is decimal lo) || !(Battle.Intel.MaxX is decimal hi)) return false;
            return Amend(x:(lo+hi)/2,radius:Math.Min(180,(hi-lo)/2));
        }

        public bool Defense()
        {
            if (!Planning) return false;
            bool ok = Battle.Practice ? Battle.OrderPair(Battle.Time,Order.Weapon,Order.Deck) :
                Battle.SetEnemy(Battle.Time,!Battle.EnemyEnabled);
            Refresh();
            return ok;
        }

        public bool Priority()
        {
            if (!Planning) return false;
            var own = Battle.Own;
            Guid? next=own.PriorityId==Selected.Id || !own.CanPrioritize(Selected.Id) ? null : Selected.Id;
            if (next==null && !own.PriorityId.HasValue || !Battle.Prioritize(Battle.Time,next)) return false;
            Refresh();
            return true;
        }

        public void NextPost()
        {
            var list=Battle.Own.Equipment.Hull.Modules
                .Where(m=>Health(m)<m.Definition.MaxDurability || m==Battle.Own.Equipment.TurretPost)
                .OrderBy(m=>m.Position.Deck).ThenBy(m=>m.Position.X).ToArray();
            Inspect(list[(Array.IndexOf(list,Selected)+1)%list.Length].Position);
        }

        public void Inspect(GridPosition position)
        {
            if (!Battle.Own.Equipment.Hull.TryGetModuleAt(position,out var post)) return;
            Selected=post;
            _manualSelection=true;
            _field.Mark(this);
            Refresh();
        }

        public bool Issue()
        {
            if (!CanIssue || !Battle.Issue(Battle.Time,Duration,Order,Companion)) return false;
            _panel.CloseWeapons();
            Playing=true;
            BeginPhase();
            return true;
        }

        private void BeginPhase()
        {
            // Simulation commits the whole phase at once. Keep the pre-hit
            // values for any station the player may inspect during flight.
            _impactTime=0;
            if (Mobile)
            {
                _lastRepair=Battle.Own.Repair;
                _lastFires=Battle.Own.Fires;
                _lastHazards=Battle.Own.Hazards;
                _lastPackages=Battle.Own.Packages;
                _lastMagazines=Battle.Own.Magazines;
                _stations.Clear();
                foreach (var m in Battle.Own.Equipment.Hull.Modules) _stations[m.Id]=Station(m);
            }
            _previousIntel=Battle.Intel;
            _previousPatrol=(float?)_previousIntel.PatrolX;
            _clock=0;
            _previousShell=0;
            if (!Battle.Advance(Battle.Time)) throw new InvalidOperationException("Artillery playback lost its phase.");
            if (Battle.Own.Hazards.Detonated) _impactTime=.24f;
            if (!Battle.Intel.PatrolX.HasValue) FollowScout=false;
            if (Order.Scout!=ScoutOrder.Keep)
                Order=new GunneryOrder(Order.X,Order.Radius,Order.Angle,Order.Fire,ScoutOrder.Keep,
                    Order.Course,false,false,Order.Weapon,Order.Deck,Order.Intercept,Order.Mission);
            if (Mobile)
                foreach (var e in Battle.Last.Events)
                    if (!e.Friendly && e.Strike.Hit) _impactTime=Mathf.Max(_impactTime,(float)e.Time);
            _field.Sample(this,0);
            if (!BeforeHit) ShowDamage();
            Refresh();
        }

        private void ShowDamage()
        {
            if (!_manualSelection && Battle.Last.Repair.Hits.Count>0 &&
                Battle.Own.Equipment.Hull.TryGetModule(Battle.Last.Repair.Hits[0].ModuleId,out var post)) Selected=post;
            _field.Reveal(this);
        }

        public bool Interrupt()
        {
            if (!CanInterrupt || !Battle.Interrupt(Battle.Time)) return false;
            Repeat=false;
            Refresh();
            return true;
        }

        public void ToggleSeries()
        {
            if (!Planning && !Repeat) return;
            Repeat=!Repeat;
            Refresh();
        }

        public void TogglePause()
        {
            if (!Playing) return;
            Paused=!Paused;
            Refresh();
        }

        public void ChangeSpeed()
        {
            Speed=Speed==4 ? 1 : Speed*2;
            Refresh();
        }

        public void ToggleHud()
        {
            HudVisible=!HudVisible;
            _panel.Visible=HudVisible;
            _field.Mark(this);
            Frame();
        }

        public void ToggleShaft()
        {
            if (!Cutaway || FollowScout) return;
            Shaft.Show(!ShaftCutaway);
            _field.Mark(this);
            Refresh();
        }

        public void ToggleCutaway()
        {
            Cutaway=!Cutaway;
            Lens = default;
            FollowScout=false;
            _field.Reveal(this);
            Frame();
            Refresh();
        }

        public void TrackScout()
        {
            FollowScout=!FollowScout && Patrol.HasValue;
            Lens = default;
            _field.Mark(this);
            Frame();
            Refresh();
        }

        public void AdvancePlayback(double seconds)
        {
            if (Paused || !double.IsFinite(seconds) || seconds<=0) return;
            if (!Playing)
            {
                _field.Sample(this,(float)seconds);
                return;
            }
            // Bound catch-up after a suspended editor to avoid an unbounded
            // stream of orders if the application has been asleep.
            seconds=Math.Min(60,seconds)*Speed;
            while (Playing && seconds>0)
            {
                var previous=Observer;
                bool pending=BeforeHit;
                bool sighted=OtherPatrol.HasValue;
                _previousShell=ShellTime;
                double step=Math.Min(PhaseSeconds-_clock,seconds);
                _clock+=step;
                seconds-=step;
                _field.Sample(this,(float)step);
                if (pending && !BeforeHit) ShowDamage();
                if (pending!=BeforeHit || previous!=Observer || sighted!=OtherPatrol.HasValue || Battle.Last.Events.Any(e=>Crossed((float)e.Time)) ||
                    Mobile && (NewLaunch || Crossed(1))) Refresh();
                else _panel.Animate();
                if (_clock<PhaseSeconds-1e-8) return;
                if (Battle.Resolving) BeginPhase();
                else if (Repeat && !Battle.Last.Interrupted && Battle.Issue(Battle.Time,Duration,Order,Companion))
                {
                    BeginPhase();
                }
                else
                {
                    Playing=false;
                    _previousShell=1;
                    _field.Sample(this,0);
                    Refresh();
                }
            }
        }

        private void Refresh()
        {
            if (!BastionTexts.IsReady) return;
            _locale=BastionTexts.CurrentLanguageCode;
            _panel.Show(this);
        }

        internal void Frame()
        {
            _aspect=_camera.aspect;
            _panel.Resize(_aspect);
            _field.Frame(this);
        }

        private void Update()
        {
            if (BastionTexts.IsReady && (_panel.PreferencesChanged() || _locale!=BastionTexts.CurrentLanguageCode))
            {
                if (_baseEffects != GamePreferences.Effects)
                {
                    Effects = _baseEffects = GamePreferences.Effects;
                    _field.Sample(this,0);
                }
                Refresh();
            }
            if (!Mathf.Approximately(_aspect,_camera.aspect)) Frame();
            var mouse=Mouse.current;
            if (Lens.Navigate(_camera, mouse != null && HudVisible &&
                _panel.Contains(mouse.position.ReadValue(),_camera))) Frame();
            _panel.ReadPlot(mouse != null && HudVisible ? mouse.position.ReadValue() : (Vector2?)null, _camera);
            if (GameInput.Blocked) return;
            if (GameInput.Pressed(GameCommand.Home)) { Lens = default; Frame(); }
            if (GameInput.Pressed(GameCommand.Armor) && Cutaway ||
                GameInput.Pressed(GameCommand.Posts) && !Cutaway) ToggleCutaway();
            if (GameInput.Pressed(GameCommand.ToggleHud)) ToggleHud();
            if (GameInput.Pressed(GameCommand.NextLayer)) ToggleCutaway();
            if (GameInput.Pressed(GameCommand.TrackScout)) TrackScout();
            if (_mobile)
            {
                if (GameInput.Pressed(GameCommand.Journal)) ToggleLog();
                if (GameInput.Pressed(GameCommand.Stations) && HudVisible) _panel.ToggleStations(this);
                if (GameInput.Pressed(GameCommand.Direct)) ToggleStation(!Order.Direct);
                if (GameInput.Pressed(GameCommand.Weapons) && HudVisible) _panel.Window(this,false);
                if (GameInput.Pressed(GameCommand.Effects)) ToggleEffects();
                if (GameInput.Pressed(GameCommand.Cancel)) _panel.ResetWindows();
                if (GameInput.Pressed(GameCommand.Reverse)) Amend(course:MarchOrder.Reverse);
                if (GameInput.Pressed(GameCommand.Hold)) Amend(course:MarchOrder.Hold);
                if (GameInput.Pressed(GameCommand.Forward)) Amend(course:MarchOrder.Forward);
            }
            if (GameInput.Pressed(GameCommand.Pause)) TogglePause();
            if (GameInput.Pressed(GameCommand.Interrupt)) Interrupt();
            else if (GameInput.Pressed(GameCommand.Issue)) Issue();
            if (GameInput.Pressed(GameCommand.AimLeft)) SetAim(Order.X-1);
            if (GameInput.Pressed(GameCommand.AimRight)) SetAim(Order.X+1);
            if (mouse!=null && GameInput.Pressed(GameCommand.Select) && HudVisible)
            {
                Vector2 p=mouse.position.ReadValue();
                if (_panel.ScopePoint(p,_camera,out float offset))
                {
                    if (Battle.IdentifiedX is decimal fix) Amend(x:fix+(decimal)offset,radius:0);
                }
                else if (Cutaway && !FollowScout && !_panel.Contains(p,_camera))
                {
                    Vector3 local=_field.Body.InverseTransformPoint(_camera.ScreenToWorldPoint(p));
                    Inspect(new GridPosition(Mathf.FloorToInt(local.x/3),Mathf.FloorToInt(local.y/2)));
                }
            }
            AdvancePlayback(Time.deltaTime * GamePreferences.Speed);
        }

        private void OnDisable()
        {
            if (_runtime && gameObject.activeInHierarchy) _runtime.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_runtime) _runtime.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            _field?.Dispose();
            if (_runtime) Destroy(_runtime.gameObject);
            foreach (var m in new[] { _steel, _flat, _sky, _sprites, _bed })
                if (m) Destroy(m);
        }
    }
}
