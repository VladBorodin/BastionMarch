using System;
using System.Linq;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace BastionMarch.Presentation.Bastions
{
    public enum MarchView { Exterior, Posts, Living }

    /// <summary>Presentation clock plays completed simulation phases. Pausing, inspecting
    /// a compartment and changing language never issue a simulation command.</summary>
    [DisallowMultipleComponent]
    public sealed partial class BastionMarchDemo : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _steelShader, _skyShader, _spriteShader, _bedShader;
        private readonly ShowcaseCrew _people = new();
        private readonly ShowcaseInterior _kit = new();
        private Transform _runtime, _body, _rooms, _highlight;
        private Material _steel, _flat, _sky, _sprites, _bed;
        private FirstMarchExterior _exterior;
        private FirstMarchLandscape _land;
        private FirstMarchControls _controls;
        private string _locale;
        private readonly ShowcaseRooms.ShaftDisplay _shaft = new();
        public bool ShaftCutaway => _shaft.Cutaway;
        private bool _drag;
        private Vector2 _dragStart, _dragCamera, _focus;
        private float _aspect, _sin, _cos, _deck, _centerX;
        private int _brigade { get => _active.Brigade; set => _active.Brigade = value; }
        private int _remaining { get => _active.Remaining; set => _active.Remaining = value; }
        private double _clock { get => _active.Clock; set => _active.Clock = value; }
        private Func<float, float> _contact;
        private const double PhaseSeconds = .8;
        public Camera ViewCamera => _camera;
        public FirstMarchScenario Scenario => _active?.State;
        public FirstMarchReadiness Status { get; private set; }
        public MarchView View { get; private set; }
        public MarchOrder Order { get => _active.Order; private set => _active.Order = value; }
        public int Duration { get => _active.Duration; private set => _active.Duration = value; }
        public bool Paused { get => _active.Paused; private set => _active.Paused = value; }
        public bool Playing { get => _active.Playing; private set => _active.Playing = value; }
        public bool HudVisible { get; private set; } = true;
        public bool Ready => Scenario != null && _controls != null && _locale != null;
        public float Magnification { get; private set; }
        public float Travel => _exterior.Distance;
        public float Pitch { get; private set; }
        public int TrackCount => _exterior.TrackCount;
        public int RoadWheelCount => _exterior.RoadWheelCount;
        public int LinkCount => _exterior.LinkCount;
        public GridPosition Selected { get => _active.Selection; private set => _active.Selection = value; }
        public FirstMarchAssignment Team => Scenario.Crew.Assignments[_brigade];
        public ModuleInstance Post =>
            Scenario.Battery.Hull.TryGetModuleAt(Selected, out var m) ? m : null;
        internal string Notice { get; private set; }
        internal bool CanRefit => !InConvoy && !HatchLocked && !Playing && Scenario.Speed == 0 &&
            !Scenario.Battery.Hull.Modules.Any(m => Scenario.Crew.IsFailed(m) || Scenario.Crew.IsPatched(m));

        private void Awake()
        {
            if (!_camera || !_steelShader || !_skyShader || !_spriteShader || !_bedShader)
                throw new InvalidOperationException("The saved First March scene is missing rendering references.");
            Material Make(Shader shader) => new(shader) { hideFlags = HideFlags.DontSave };
            _steel = Make(_steelShader);
            _flat = Make(_steelShader);
            _flat.SetFloat("_Wear", 0);
            _sky = Make(_skyShader);
            _sprites = Make(_spriteShader);
            _bed = Make(_bedShader);
            _runtime = Node(transform, "First March");
            _contact = LocalHeight;
            if (EventSystem.current == null)
            {
                var events = Node(_runtime, "March input").gameObject;
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            _controls = new FirstMarchControls(this, _runtime);
            _panel = new ConvoyControls(this, _runtime);
            Activate(MarchChassis.Tracked, _startConvoy);
            GameSettingsPanel.Attach(this);
        }

        private static Transform Node(Transform parent, string label)
        {
            var node = new GameObject(label).transform;
            node.SetParent(parent, false);
            return node;
        }

        private static void Clear(Transform root)
        {
            if (!root) return;
            root.gameObject.SetActive(false);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.name.StartsWith("Showcase", StringComparison.Ordinal)) continue;
                filter.sharedMesh = null;
                Destroy(mesh);
            }
            Destroy(root.gameObject);
        }

        private void OnDisable()
        {
            _drag = false;
            if (_runtime && gameObject.activeInHierarchy) _runtime.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_runtime) _runtime.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            _exterior?.Dispose();
            foreach (var slot in _sessions.Values) slot.Watch?.Dispose();
            Clear(_runtime);
            _kit.Dispose();
            _people.Dispose();
            foreach (var mat in new[] { _steel, _flat, _sky, _sprites, _bed })
                if (mat) Destroy(mat);
        }

        public void ResetRange()
        {
            if (InConvoy) Replay();
            else Activate(Chassis, false, true);
        }

        private void Rebuild()
        {
            _exterior?.Dispose();
            Clear(_body);
            _rooms = _highlight = null;
            _body = Node(_runtime, "Battery 24");
            _exterior = new FirstMarchExterior(_body, Scenario.Battery, _steel, _flat, _sprites);
            _hatch = Scenario.Battery.Shaft == null ? null : new ConvoyHatch(_body, _steel, _flat);
            _land.Refit(Scenario.Battery);
            Status = null;
            Refresh(true);
            Pose(_active.Position, _active.Velocity, 0);
        }

        private void Refresh(bool layout = false)
        {
            var previous = Status;
            Status = Scenario.Crew.Assess();
            if (previous != null && previous.HasPower != Status.HasPower)
                _exterior.Sample(_active.Position, _contact, Status.HasPower, _active.Velocity, 0,
                    InConvoy ? (float)Survey.FieldStrength((decimal)_active.Position) : 0, Overdrive);
            if (layout || previous?.HasPower != Status.HasPower)
            {
                _active.Watch?.BeginLayout(Scenario, Alarm);
                bool services = Status.HasPower && !Overdrive;
                _kit.BeginLayout();
                Clear(_rooms);
                _rooms = Node(_body, "March cutaway");
                _highlight = null;
                _exterior.SetCutaway(View != MarchView.Exterior);
                if (!InConvoy && View == MarchView.Exterior)
                    ShowcaseRooms.ServiceMarkers(_rooms, Scenario, _flat);
                if (View == MarchView.Posts)
                    ShowcaseRooms.March(_rooms, Scenario, _kit, _people, _steel, _sprites, services, _shaft,
                        _active.Watch, Overdrive);
                if (View == MarchView.Living)
                    ShowcaseRooms.BuildLiving(_rooms, Scenario.Battery.Hull, Scenario.Habitation,
                        Scenario.Battery.Shaft, _kit, _steel, _sprites, services,
                        Alarm || Scenario.Crew.Alert, true, true, _shaft);
                if (View == MarchView.Living) _active.Watch?.Living(_rooms, _sprites, services);
                Mark();
            }
            Report();
        }

        private void Report()
        {
            if (!BastionTexts.IsReady) return;
            _locale = BastionTexts.CurrentLanguageCode;
            if (InConvoy) _panel.Refresh();
            else _controls.Refresh();
        }

        private void Mark()
        {
            Clear(_highlight);
            _highlight = null;
            if (!HudVisible || View == MarchView.Exterior || Post == null) return;
            _highlight = Node(_rooms, "Selected compartment");
            ShowcaseRooms.HighlightPost(_highlight, Post, _flat);
        }

        public void ToggleShaft()
        {
            if (View == MarchView.Exterior || Scenario.Battery.Shaft == null) return;
            _shaft.Show(!ShaftCutaway);
            Report();
        }

        public void SetView(MarchView view)
        {
            View = view;
            Notice = null;
            Refresh(true);
        }

        public void Inspect(GridPosition cell)
        {
            if (!Scenario.Battery.Hull.IsHullCell(cell)) return;
            Selected = cell;
            Notice = null;
            Mark();
            Report();
        }

        public void CycleTeam(int delta)
        {
            if (InConvoy) return;
            int n = Scenario.Crew.Assignments.Count;
            _brigade = (_brigade + delta + n) % n;
            if (Team.Current != null) Selected = Team.Current.Position;
            SetView(MarchView.Posts);
        }

        public bool Assign(bool release)
        {
            if (InConvoy) return false;
            bool ok = release ? Scenario.Crew.TryRelease(Team.Brigade.Id) :
                Scenario.Crew.TryAssign(Team.Brigade.Id, Post);
            Notice = ok ? null : "noAccess";
            Refresh(true);
            return ok;
        }

        public bool DamageOrPrioritize()
        {
            if (InConvoy || HatchLocked) return false;
            var crew = Scenario.Crew;
            bool ok = crew.IsFailed(Post) ? crew.TryPatch(Post) : crew.TryDamage(Post);
            Notice = ok ? null : "noRepair";
            Refresh(true);
            return ok;
        }

        public bool Refit()
        {
            var cell = Scenario.Removed ?? Selected;
            if (!CanRefit || !Scenario.TryRefit(cell)) return false;
            Selected = cell;
            Notice = null;
            Rebuild();
            return true;
        }

        public void ToggleHud()
        {
            HudVisible = !HudVisible;
            Panels();
            Mark();
        }

        public void CycleDuration()
        {
            if (InConvoy) return;
            Duration = Duration switch { 0 => 1, 1 => 4, 4 => 12, _ => 0 };
            Report();
        }

        public void Issue(MarchOrder order)
        {
            if (InConvoy || HatchLocked) return;
            Order = order;
            Paused = false;
            Notice = null;
            _remaining = order == MarchOrder.Hold || Duration == 0 ? -1 : Duration;
            if (!Playing) BeginPhase();
            else Report();
        }

        private void BeginPhase()
        {
            var crew = Scenario.Crew;
            bool changed = crew.Alert || crew.Assignments.Any(a => a.Current != a.Target || !a.Working);
            if (!Scenario.TryAdvance(Scenario.Phase + 1, Order))
                throw new InvalidOperationException("First March phase refused.");
            _clock = 0;
            Playing = true;
            if (_remaining > 0) _remaining--;
            var step = Scenario.Last;
            if (step.Restriction != MarchRestriction.None)
            {
                Notice = "block" + step.Restriction;
                Order = MarchOrder.Hold;
                _remaining = -1;
            }
            if (Scenario.Speed == 0 && (Order == MarchOrder.Hold ||
                Order == MarchOrder.Forward && Scenario.Distance == FirstMarchRoad.End ||
                Order == MarchOrder.Reverse && Scenario.Distance == 0))
            {
                _remaining = 0;
                Order = MarchOrder.Hold;
            }
            Refresh(changed);
        }

        public void TogglePause()
        {
            if (!Playing && !InConvoy) return;
            Paused = !Paused;
            Report();
        }

        public void Step()
        {
            if (InConvoy || HatchLocked) return;
            Notice = null;
            if (!Playing)
            {
                _remaining = 1;
                BeginPhase();
            }
            _remaining = 0;
            Paused = false;
            AdvancePlayback(PhaseSeconds - _clock);
        }

        public void AdvancePlayback(double seconds)
        {
            if (Paused || seconds <= 0) return;
            _kit.Tick((float)seconds);
            if (InConvoy)
            {
                AdvanceConvoy(seconds);
                return;
            }
            if (!Playing)
            {
                Pose(Travel, 0, (float)seconds);
                return;
            }
            _clock += seconds;
            while (_clock >= PhaseSeconds - 1e-8)
            {
                double carry = Math.Max(0, _clock - PhaseSeconds);
                if (_remaining == 0)
                {
                    _clock = 0;
                    Playing = false;
                    Pose((float)Scenario.Distance, 0, (float)seconds, (float)carry);
                    Report();
                    return;
                }
                BeginPhase();
                _clock = carry;
            }
            // Linear change of speed integrates to the exact trapezoid used
            // by the phase. The motion clock cannot spend resources twice.
            var step = Scenario.Last;
            float t = (float)(_clock / PhaseSeconds);
            float a = (float)step.InitialSpeed, b = (float)step.FinalSpeed;
            float speed = Mathf.Lerp(a, b, t);
            float position = (float)step.Start + (a + speed) * .5f * t;
            Pose(Mathf.Clamp(position, (float)Math.Min(step.Start, step.End),
                (float)Math.Max(step.Start, step.End)), speed / (float)PhaseSeconds, (float)seconds);
        }

        private void Pose(float distance, float speed, float dt, float? standing = null)
        {
            bool couldPark = CanPark;
            bool couldOpen = CanDeploy;
            bool locked = HatchLocked;
            _active.Position = distance;
            _active.Velocity = speed;
            var pose = ActiveRoad.At((decimal)distance);
            float angle = Mathf.Atan((float)pose.Grade);
            Pitch = angle * Mathf.Rad2Deg;
            _sin = Mathf.Sin(angle);
            _cos = Mathf.Cos(angle);
            _deck = (float)pose.DeckY;
            _centerX = distance + FirstMarchRoad.HalfWidth;
            UpdateSuspension(pose, Stopped ? standing ?? dt : dt);
            _active.Ramp = ConvoyHatch.Advance(_active.Ramp, HatchRequested, dt);
            _hatch?.Sample(_active.Ramp, _contact, Status.HasPower && !Overdrive);
            _body.SetPositionAndRotation(new Vector3(_centerX - 24*_cos, _deck - 24*_sin, 0),
                Quaternion.AngleAxis(Pitch, Vector3.forward));
            _exterior.Sample(distance, _contact, Status.HasPower, speed, dt,
                InConvoy ? (float)Survey.FieldStrength((decimal)distance) : 0, Overdrive);
            _land.Move(distance, (float)pose.DeckY);
            Follow();
            if (couldOpen != CanDeploy || locked != HatchLocked || couldPark != CanPark) Report();
            if (Ready && InConvoy) _panel.Telemetry();
            else if (Ready) _controls.Telemetry();
        }

        // Intersect the actual surveyed ground with the local suspension axis.
        // On this road |gradient * tan(pitch)| < .02, so three iterations suffice.
        private float LocalHeight(float u)
        {
            float y = -(float)ConvoyMobility.Clearance(Chassis);
            float x = _centerX + (u - 24)*_cos;
            for (int i = 0; i < 3; i++)
                y = ((float)ActiveRoad.Height((decimal)(x - y*_sin)) - _deck - (u - 24)*_sin) / _cos;
            return y;
        }

        public void Fit() => SetCamera(new Vector2(25.3f, 2.26f), 1);
        public void SetCamera(Vector2 local, float zoom)
        {
            bool close = Magnification > 1.01f;
            _focus = new Vector2(Mathf.Clamp(local.x, -1, 52), Mathf.Clamp(local.y, -3, 12));
            _aspect = Mathf.Max(.1f, _camera.aspect);
            Magnification = Mathf.Clamp(zoom, 1, 7);
            _camera.orthographicSize = Mathf.Max(11.9f, 31.4f / _aspect) / Magnification;
            Follow();
            if (Ready && close != (Magnification > 1.01f) && _exterior != null)
            {
                if (InConvoy) _panel.ZoomLabel();
                else _controls.ZoomLabel();
            }
        }

        private void Follow()
        {
            if (!_body) return;
            Vector3 p = _body.TransformPoint(_focus);
            _camera.transform.position = new Vector3(p.x, p.y, -50);
        }

        private void Update()
        {
            if (!_camera || Scenario == null) return;
            if (!Mathf.Approximately(_aspect, _camera.aspect)) SetCamera(_focus, Magnification);
            if (BastionTexts.IsReady && (_controls.PreferencesChanged() || _locale != BastionTexts.CurrentLanguageCode)) Report();
            if (GameInput.Blocked) { _drag = false; return; }
            AdvancePlayback(Time.deltaTime * GamePreferences.Speed);
            if (GameInput.Pressed(GameCommand.NextLayer)) SetView(View == MarchView.Posts ? MarchView.Exterior : MarchView.Posts);
            if (GameInput.Pressed(GameCommand.Armor)) SetView(MarchView.Exterior);
            if (GameInput.Pressed(GameCommand.Posts)) SetView(MarchView.Posts);
            if (GameInput.Pressed(GameCommand.Living) || GameInput.Pressed(GameCommand.LivingLayer)) SetView(MarchView.Living);
            if (GameInput.Pressed(GameCommand.Lift)) ToggleShaft();
            if (GameInput.Pressed(GameCommand.ToggleHud)) ToggleHud();
            if (GameInput.Pressed(GameCommand.Home)) Fit();
            if (GameInput.Pressed(GameCommand.Mode)) ToggleMode();
            if (GameInput.Pressed(GameCommand.Chassis)) NextChassis();
            if (GameInput.Pressed(GameCommand.Replay)) Replay();
            if (GameInput.Pressed(GameCommand.Park)) ToggleParking();
            if (GameInput.Pressed(GameCommand.Hatch)) ToggleHatch();
            if (GameInput.Pressed(GameCommand.Forward)) Issue(MarchOrder.Forward);
            if (GameInput.Pressed(GameCommand.Hold)) Issue(MarchOrder.Hold);
            if (GameInput.Pressed(GameCommand.Reverse)) Issue(MarchOrder.Reverse);
            if (GameInput.Pressed(GameCommand.Pause)) TogglePause();
            if (GameInput.Pressed(GameCommand.Step)) Step();

            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 point = mouse.position.ReadValue();
            bool over = HudVisible && (InConvoy ? _panel.Contains(point) : _controls.Contains(point));
            if (GameInput.Pressed(GameCommand.Pan) && !over)
            {
                _drag = true;
                _dragStart = point;
                _dragCamera = _focus;
            }
            if (!GameInput.Held(GameCommand.Pan)) _drag = false;
            if (_drag)
            {
                float scale = 2*_camera.orthographicSize/Mathf.Max(1,_camera.pixelHeight);
                SetCamera(_dragCamera - (Vector2)_body.InverseTransformVector(GameCameraInput.Drag(point-_dragStart)*scale), Magnification);
            }
            if (over || _drag) return;
            Vector3 anchor = _camera.ScreenToWorldPoint(point);
            float scroll = GameCameraInput.Wheel;
            if (Mathf.Abs(scroll) > .001f)
            {
                SetCamera(_focus, Magnification*GameCameraInput.ZoomMultiplier(scroll));
                SetCamera(_focus + (Vector2)_body.InverseTransformVector(anchor-_camera.ScreenToWorldPoint(point)), Magnification);
            }
            if (GameInput.Pressed(GameCommand.Select) && View != MarchView.Exterior)
            {
                var cell = _body.InverseTransformPoint(anchor);
                Inspect(new GridPosition(Mathf.FloorToInt(cell.x/3), Mathf.FloorToInt(cell.y/2)));
            }
        }
    }
}
