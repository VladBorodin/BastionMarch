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
    public sealed class BastionMarchDemo : MonoBehaviour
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
        private bool _drag;
        private Vector2 _dragStart, _dragCamera, _focus;
        private float _aspect, _sin, _cos, _deck, _centerX;
        private int _brigade = 1, _remaining;
        private double _clock;
        private Func<float, float> _contact;
        private const double PhaseSeconds = .8;
        public Camera ViewCamera => _camera;
        public FirstMarchScenario Scenario { get; private set; }
        public FirstMarchReadiness Status { get; private set; }
        public MarchView View { get; private set; }
        public MarchOrder Order { get; private set; }
        public int Duration { get; private set; }
        public bool Paused { get; private set; }
        public bool Playing { get; private set; }
        public bool HudVisible { get; private set; } = true;
        public bool Ready => Scenario != null && _controls != null && _locale != null;
        public float Magnification { get; private set; }
        public float Travel => _exterior.Distance;
        public float Pitch { get; private set; }
        public int TrackCount => _exterior.TrackCount;
        public int RoadWheelCount => _exterior.RoadWheelCount;
        public int LinkCount => _exterior.LinkCount;
        public GridPosition Selected { get; private set; }
        public FirstMarchAssignment Team => Scenario.Crew.Assignments[_brigade];
        public ModuleInstance Post =>
            Scenario.Battery.Hull.TryGetModuleAt(Selected, out var m) ? m : null;
        internal string Notice { get; private set; }
        internal bool CanRefit => !Playing && Scenario.Speed == 0 &&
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
            ResetRange();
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
            Clear(_runtime);
            _kit.Dispose();
            _people.Dispose();
            foreach (var mat in new[] { _steel, _flat, _sky, _sprites, _bed })
                if (mat) Destroy(mat);
        }

        public void ResetRange()
        {
            Scenario = new FirstMarchScenario();
            _land ??= new FirstMarchLandscape(_runtime, Scenario.Road, _sky, _bed, _flat);
            Selected = Scenario.Battery.Helm.Position;
            View = MarchView.Exterior;
            _brigade = 1;
            _clock = 0;
            Order = MarchOrder.Hold;
            Duration = _remaining = 0;
            Paused = Playing = _drag = false;
            Notice = null;
            Fit();
            Rebuild();
        }

        private void Rebuild()
        {
            _exterior?.Dispose();
            Clear(_body);
            _rooms = _highlight = null;
            _body = Node(_runtime, "Battery 24");
            _exterior = new FirstMarchExterior(_body, Scenario.Battery, _steel, _flat, _sprites);
            _land.Refit(Scenario.Battery);
            Refresh(true);
            Pose((float)Scenario.Distance, 0, 0);
        }

        private void Refresh(bool layout = false)
        {
            var previous = Status;
            Status = Scenario.Crew.Assess();
            if (layout || previous?.HasPower != Status.HasPower)
            {
                _kit.BeginLayout();
                Clear(_rooms);
                _rooms = Node(_body, "March cutaway");
                _highlight = null;
                _exterior.SetCutaway(View != MarchView.Exterior);
                if (View == MarchView.Posts)
                    ShowcaseRooms.March(_rooms, Scenario, _kit, _people, _steel, _sprites, Status.HasPower);
                if (View == MarchView.Living)
                    ShowcaseRooms.BuildLiving(_rooms, Scenario.Battery.Hull, Scenario.Habitation,
                        Scenario.Battery.Shaft, _kit, _steel, _sprites, Status.HasPower,
                        Scenario.Crew.Alert, true, true);
                Mark();
            }
            Report();
        }

        private void Report()
        {
            if (!BastionTexts.IsReady) return;
            _locale = BastionTexts.CurrentLanguageCode;
            _controls.Refresh();
        }

        private void Mark()
        {
            Clear(_highlight);
            _highlight = null;
            if (!HudVisible || View == MarchView.Exterior || Post == null) return;
            _highlight = Node(_rooms, "Selected compartment");
            ShowcaseRooms.HighlightPost(_highlight, Post, _flat);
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
            int n = Scenario.Crew.Assignments.Count;
            _brigade = (_brigade + delta + n) % n;
            if (Team.Current != null) Selected = Team.Current.Position;
            SetView(MarchView.Posts);
        }

        public bool Assign(bool release)
        {
            bool ok = release ? Scenario.Crew.TryRelease(Team.Brigade.Id) :
                Scenario.Crew.TryAssign(Team.Brigade.Id, Post);
            Notice = ok ? null : "noAccess";
            Refresh(true);
            return ok;
        }

        public bool DamageOrPrioritize()
        {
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
            _controls.Visible = HudVisible = !HudVisible;
            Mark();
        }

        public void CycleDuration()
        {
            Duration = Duration switch { 0 => 1, 1 => 4, 4 => 12, _ => 0 };
            Report();
        }

        public void Issue(MarchOrder order)
        {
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
            if (!Playing) return;
            Paused = !Paused;
            Report();
        }

        public void Step()
        {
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
            if (!Playing)
            {
                _exterior.Sample(Travel, _contact, Status.HasPower, 0, (float)seconds);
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
                    Pose((float)Scenario.Distance, 0, (float)seconds);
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

        private void Pose(float distance, float speed, float dt)
        {
            var pose = Scenario.Road.At((decimal)distance);
            float angle = Mathf.Atan((float)pose.Grade);
            Pitch = angle * Mathf.Rad2Deg;
            _sin = Mathf.Sin(angle);
            _cos = Mathf.Cos(angle);
            _deck = (float)pose.DeckY;
            _centerX = distance + FirstMarchRoad.HalfWidth;
            _body.SetPositionAndRotation(new Vector3(_centerX - 24*_cos, _deck - 24*_sin, 0),
                Quaternion.AngleAxis(Pitch, Vector3.forward));
            _exterior.Sample(distance, _contact, Status.HasPower, speed, dt);
            _land.Move(distance, _deck);
            Follow();
            if (Ready) _controls.Telemetry();
        }

        // Intersect the actual surveyed ground with the local suspension axis.
        // On this road |gradient * tan(pitch)| < .02, so three iterations suffice.
        private float LocalHeight(float u)
        {
            float y = -(float)FirstMarchRoad.Clearance;
            float x = _centerX + (u - 24)*_cos;
            for (int i = 0; i < 3; i++)
                y = ((float)Scenario.Road.Height((decimal)(x - y*_sin)) - _deck - (u - 24)*_sin) / _cos;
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
                _controls.ZoomLabel();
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
            if (BastionTexts.IsReady && _locale != BastionTexts.CurrentLanguageCode) Report();
            AdvancePlayback(Time.deltaTime);
            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.tabKey.wasPressedThisFrame) SetView(View == MarchView.Posts ? MarchView.Exterior : MarchView.Posts);
                if (keys.bKey.wasPressedThisFrame) SetView(MarchView.Living);
                if (keys.hKey.wasPressedThisFrame) ToggleHud();
                if (keys.homeKey.wasPressedThisFrame) Fit();
                if (keys.dKey.wasPressedThisFrame) Issue(MarchOrder.Forward);
                if (keys.sKey.wasPressedThisFrame) Issue(MarchOrder.Hold);
                if (keys.aKey.wasPressedThisFrame) Issue(MarchOrder.Reverse);
                if (keys.spaceKey.wasPressedThisFrame) TogglePause();
                if (keys.periodKey.wasPressedThisFrame) Step();
            }

            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 point = mouse.position.ReadValue();
            bool over = HudVisible && _controls.Contains(point);
            if (mouse.rightButton.wasPressedThisFrame && !over)
            {
                _drag = true;
                _dragStart = point;
                _dragCamera = _focus;
            }
            if (!mouse.rightButton.isPressed) _drag = false;
            if (_drag)
            {
                float scale = 2*_camera.orthographicSize/Mathf.Max(1,_camera.pixelHeight);
                SetCamera(_dragCamera - (Vector2)_body.InverseTransformVector((point-_dragStart)*scale), Magnification);
            }
            if (over) return;
            Vector3 anchor = _camera.ScreenToWorldPoint(point);
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > .001f)
            {
                SetCamera(_focus, Magnification*(scroll>0 ? 1.17f : 1f/1.17f));
                SetCamera(_focus + (Vector2)_body.InverseTransformVector(anchor-_camera.ScreenToWorldPoint(point)), Magnification);
            }
            if (mouse.leftButton.wasPressedThisFrame && View != MarchView.Exterior)
            {
                var cell = _body.InverseTransformPoint(anchor);
                Inspect(new GridPosition(Mathf.FloorToInt(cell.x/3), Mathf.FloorToInt(cell.y/2)));
            }
        }
    }
}
