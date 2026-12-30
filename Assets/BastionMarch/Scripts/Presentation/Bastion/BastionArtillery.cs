using System;
using System.Linq;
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
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _steelShader, _skyShader, _spriteShader, _bedShader;
        private Material _steel, _flat, _sky, _sprites, _bed;
        private Transform _runtime;
        private ArtilleryField _field;
        private ArtilleryControls _panel;
        private string _locale;
        private double _clock;
        private float _aspect, _previousShell;
        private float? _previousPatrol;
        private RangeIntelView _previousIntel;
        private bool _manualSelection;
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
        public float Progress => Playing ? (float)(_clock/PhaseSeconds) : 1;
        public float ShellTime => Mathf.Clamp01((Progress-.12f)/.88f);
        internal bool NewLaunch => Playing && _previousShell<=0 && ShellTime>0;
        internal bool Crossed(float t) => _previousShell<t && ShellTime>=t;
        // The resolver already knows the end of the move. Wait until the
        // animation reaches sight range before opening the optical relay.
        internal RangeIntelView Observer => Playing && !_previousIntel.Visual &&
            Battle.Intel.IdentifiedX is decimal x && Patrol is float p &&
            Mathf.Abs((float)x-p)>(float)RangeIntel.Sight ? _previousIntel : Battle.Intel;
        internal decimal? Sighting => Battle.Practice ? Battle.IdentifiedX : Observer.IdentifiedX;
        internal bool CanIssue => Planning && (!Order.Fire || Battle.TryForecast(Order,out _));
        public float? Patrol
        {
            get
            {
                float? current=(float?)Battle.Intel.PatrolX;
                if (!Playing || !current.HasValue) return current;
                return Mathf.Lerp(_previousPatrol ?? (float)Battle.Own.Center,current.Value,Progress);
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
            Restart(true);
        }

        // A disclosed calibration target can never be carried into a new
        // blind engagement. Changing exercise creates a fresh sensor history.
        public bool Restart(bool practice, ulong? seed=null)
        {
            if (Playing) return false;
            _field?.Dispose();
            Battle=new GunneryRange(practice,seed ?? BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0));
            _field=new ArtilleryField(_runtime,_camera,_steel,_flat,_sky,_bed,_sprites,Battle);
            _panel.Bind(_field.Image);
            _manualSelection=Cutaway=FollowScout=Repeat=false;
            _clock=0;
            _previousPatrol=null;
            Duration=12;
            Speed=1;
            Selected=Battle.Own.Equipment.TurretPost;
            Order=new GunneryOrder(Battle.IdentifiedX ?? 1200);
            Frame();
            _field.Sample(this,0);
            Refresh();
            return true;
        }

        public bool Plan(GunneryOrder order,int duration)
        {
            if (!Planning || duration<1 || duration>DuelRange.MaximumDuration || order.X<0 ||
                order.X>GunneryRange.Length || order.Radius<0 || order.Radius>180 ||
                order.Angle!=38 && order.Angle!=50 && order.Angle!=65 ||
                order.Scout<ScoutOrder.Keep || order.Scout>ScoutOrder.Recall ||
                order.Scout!=ScoutOrder.Keep && (!Battle.Own.Radio || Battle.Practice) ||
                order.Scout==ScoutOrder.Send && !Battle.Intel.CanSend ||
                order.Scout==ScoutOrder.Recall && !Battle.Intel.CanRecall) return false;
            Order=order;
            Duration=duration;
            _field.Sample(this,0);
            Refresh();
            return true;
        }

        internal bool Amend(decimal? x=null, decimal? radius=null, int? angle=null, bool? fire=null,
            ScoutOrder? scout=null, int? duration=null) =>
            Plan(new GunneryOrder(x ?? Order.X,radius ?? Order.Radius,angle ?? Order.Angle,
                fire ?? Order.Fire,scout ?? Order.Scout),duration ?? Duration);

        public bool SetAim(decimal x) => Amend(x:Math.Clamp(x,0,GunneryRange.Length));
        public bool AimContact()
        {
            if (Battle.IdentifiedX is decimal x) return Amend(x:x,radius:0);
            if (!(Battle.Intel.MinX is decimal lo) || !(Battle.Intel.MaxX is decimal hi)) return false;
            return Amend(x:(lo+hi)/2,radius:Math.Min(180,(hi-lo)/2));
        }

        public bool Defense()
        {
            if (!Planning) return false;
            bool ok = Battle.Practice ? Battle.OrderPair(Battle.Time) :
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
                .Where(m=>m.CurrentDurability<m.Definition.MaxDurability || m==Battle.Own.Equipment.TurretPost)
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
            if (!CanIssue || !Battle.Issue(Battle.Time,Duration,Order)) return false;
            Playing=true;
            BeginPhase();
            return true;
        }

        private void BeginPhase()
        {
            _previousIntel=Battle.Intel;
            _previousPatrol=(float?)_previousIntel.PatrolX;
            _clock=0;
            _previousShell=0;
            if (!Battle.Advance(Battle.Time)) throw new InvalidOperationException("Artillery playback lost its phase.");
            if (!Battle.Intel.PatrolX.HasValue) FollowScout=false;
            if (Order.Scout!=ScoutOrder.Keep)
                Order=new GunneryOrder(Order.X,Order.Radius,Order.Angle,Order.Fire);
            _field.Sample(this,0);
            if (!_manualSelection && Battle.Last.Repair.Hits.Count>0 &&
                Battle.Own.Equipment.Hull.TryGetModule(Battle.Last.Repair.Hits[0].ModuleId,out var post)) Selected=post;
            _field.Reveal(this);
            Refresh();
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

        public void ToggleCutaway()
        {
            Cutaway=!Cutaway;
            FollowScout=false;
            _field.Reveal(this);
            Frame();
            Refresh();
        }

        public void TrackScout()
        {
            FollowScout=!FollowScout && Patrol.HasValue;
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
                _previousShell=ShellTime;
                double step=Math.Min(PhaseSeconds-_clock,seconds);
                _clock+=step;
                seconds-=step;
                _field.Sample(this,(float)step);
                if (previous!=Observer || Battle.Last.Events.Any(e=>Crossed((float)e.Time))) Refresh();
                else _panel.Animate();
                if (_clock<PhaseSeconds-1e-8) return;
                if (Battle.Resolving) BeginPhase();
                else if (Repeat && !Battle.Last.Interrupted && Battle.Issue(Battle.Time,Duration,Order))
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
            if (BastionTexts.IsReady && _locale!=BastionTexts.CurrentLanguageCode) Refresh();
            if (!Mathf.Approximately(_aspect,_camera.aspect)) Frame();
            var keys=Keyboard.current;
            if (keys!=null)
            {
                if (keys.hKey.wasPressedThisFrame) ToggleHud();
                if (keys.tabKey.wasPressedThisFrame) ToggleCutaway();
                if (keys.vKey.wasPressedThisFrame) TrackScout();
                if (keys.spaceKey.wasPressedThisFrame) TogglePause();
                if (keys.iKey.wasPressedThisFrame) Interrupt();
                else if (keys.enterKey.wasPressedThisFrame) Issue();
                if (keys.leftArrowKey.wasPressedThisFrame) SetAim(Order.X-1);
                if (keys.rightArrowKey.wasPressedThisFrame) SetAim(Order.X+1);
            }
            var mouse=Mouse.current;
            if (mouse!=null && mouse.leftButton.wasPressedThisFrame && HudVisible)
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
            AdvancePlayback(Time.deltaTime);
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
