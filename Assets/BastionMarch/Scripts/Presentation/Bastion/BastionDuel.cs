using System;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace BastionMarch.Presentation.Bastions
{
    // One observer, both machines in plain sight. The clock below only plays
    // resolved facts. Mid-frame input can never change the displayed phase.
    [DisallowMultipleComponent]
    public sealed class BastionDuel : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _steelShader, _skyShader, _spriteShader, _bedShader;
        private Material _steel, _flat, _sky, _sprites, _bed;
        private Transform _runtime, _stage;
        private DuelEffects _effects;
        private Vehicle _west, _east;
        private DuelControls _controls;
        private string _locale;
        private TrackingMagnifier _lens;
        private double _elapsed;
        private float _aspect;
        private bool _marked;

        public const double PhaseSeconds = 1.45;
        private const float Origin = 100;
        public Camera ViewCamera => _camera;
        public DuelRange Range { get; private set; }
        public bool Ready => Range != null && _locale != null;
        public bool Playing { get; private set; }
        public bool Paused { get; private set; }
        public bool Planning => !Playing && !Range.Resolving;
        public bool CanInterrupt => Playing && !Paused && Range.CanInterrupt;
        public bool HudVisible { get; private set; } = true;
        public int Duration { get; private set; } = 8;
        public MarchOrder Course { get; private set; } = MarchOrder.Hold;
        public DuelAim Aim { get; private set; } = DuelAim.Gun;
        public int View { get; private set; }
        public int Speed { get; private set; } = 1;
        public float Progress => Playing ? (float)(_elapsed/PhaseSeconds) : 1;
        public int VisibleShells => _effects.InFlight;

        private void Awake()
        {
            if (!_camera || !_steelShader || !_skyShader || !_spriteShader || !_bedShader)
                throw new InvalidOperationException("The duel scene is missing rendering references.");
            Material Make(Shader shader) => new(shader) { hideFlags = HideFlags.DontSave };
            _steel = Make(_steelShader);
            _flat = Make(_steelShader);
            _flat.SetFloat("_Wear", 0);
            _sky = Make(_skyShader);
            _sprites = Make(_spriteShader);
            _bed = Make(_bedShader);
            _runtime = Node(transform, "Duel");
            if (EventSystem.current == null)
            {
                var events = Node(_runtime, "Duel input").gameObject;
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            var plain = new FirstMarchLandscape(_runtime, new FirstMarchRoad(_=>0), _sky, _bed, _flat);
            plain.Move(Origin, 0);
            _controls = new DuelControls(this, _runtime);
            Restart();
            GameSettingsPanel.Attach(this);
        }

        public bool Restart()
        {
            if (Playing) return false;
            Release();
            Range = new DuelRange(damageControl: true);
            _stage = Node(_runtime, "Firing line");
            _stage.localPosition = Vector3.right*Origin;
            _west = new Vehicle(this, Range.West, false);
            _east = new Vehicle(this, Range.East, true);
            _effects = new DuelEffects(_stage, _flat, _sprites);
            _elapsed = 0;
            Course = MarchOrder.Hold;
            Aim = DuelAim.Gun;
            Duration = 8;
            View = 0;
            _lens = default;
            Speed = 1;
            Sample(0);
            Refresh();
            return true;
        }

        public bool ToggleGunPriority()
        {
            if (!Planning || !Range.TrySetPriority(Range.Time, Range.West.Control.PriorityId.HasValue ?
                null : Range.West.Equipment.Gun.Id)) return false;
            Refresh();
            return true;
        }

        public bool Plan(int duration, MarchOrder course, DuelAim target)
        {
            if (!Planning || duration < 1 || duration > DuelRange.MaximumDuration ||
                course < MarchOrder.Hold || course > MarchOrder.Reverse ||
                target < DuelAim.Hold || target > DuelAim.Upper) return false;
            Duration = duration;
            Course = course;
            Aim = target;
            Refresh();
            return true;
        }

        public bool Issue()
        {
            if (!Planning || !Range.Issue(Range.Time, Duration, Course, Aim)) return false;
            Playing = true;
            BeginPhase();
            return true;
        }

        private void BeginPhase()
        {
            _elapsed = 0;
            _marked = false;
            _west.Remember();
            _east.Remember();
            if (!Range.Advance(Range.Time)) throw new InvalidOperationException("Missing phase on the firing line.");
            _west.UpdatePower();
            _east.UpdatePower();
            Sample(0);
            Refresh();
        }

        public bool Interrupt()
        {
            if (!CanInterrupt || !Range.Interrupt(Range.Time)) return false;
            Refresh();
            return true;
        }

        public void TogglePause()
        {
            if (!Playing) return;
            Paused = !Paused;
            Refresh();
        }

        public void ToggleHud()
        {
            HudVisible = !HudVisible;
            _controls.Visible = HudVisible;
        }

        public void SetView(int view)
        {
            View = Mathf.Clamp(view, 0, 3);
            _lens = default;
            Frame();
            Refresh();
        }

        public void ChangeSpeed()
        {
            Speed = Speed == 1 ? 2 : 1;
            Refresh();
        }

        public void AdvancePlayback(double seconds)
        {
            if (!Playing || Paused || seconds <= 0 || !double.IsFinite(seconds)) return;
            seconds *= Speed;
            while (Playing && seconds > 0)
            {
                double step = Math.Min(PhaseSeconds - _elapsed, seconds);
                seconds -= step;
                _elapsed += step;
                Sample((float)step);
                if (_elapsed < PhaseSeconds-1e-8) return;
                if (Range.Resolving) BeginPhase();
                else
                {
                    Playing = false;
                    Refresh();
                }
            }
        }

        private void Sample(float dt)
        {
            float t = Progress;
            float motion = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t/.34f));
            _west.Sample(motion, dt);
            _east.Sample(motion, dt);
            _bed.SetVector("_Vehicle", new Vector4(_west.Body.position.x, 1, 1, 1));
            _bed.SetVector("_Opponent", new Vector4(_east.Body.position.x, 1, 1, 1));
            Frame();
            if (Range.Last == null) return;
            int visible = VisibleShells;
            _effects.Sample(Range.Last, t);
            if (!_marked && t >= .72f)
            {
                _marked = true;
                foreach (var hit in Range.Last.Traces)
                    if (hit.Contact) (hit.FromWest ? _east : _west).Livery.Mark(hit);
                Refresh();
            }
            else if (visible != VisibleShells) Refresh();
        }

        private void Frame()
        {
            float a = _west.Body.position.x+24, b = _east.Body.position.x-24;
            _aspect = Mathf.Max(.1f, _camera.aspect);
            float x = View == 1 ? a : View == 2 ? b : (a+b)*.5f;
            float halfWidth = View == 0 ? (b-a)*.5f+30 : View == 3 ? (b-a)*.5f-9 : 32;
            float size = Mathf.Max(14, halfWidth/_aspect);
            _lens.Frame(_camera, new Vector3(x, 4.2f - .09f*size, -50), size);
        }

        private void Refresh()
        {
            if (!BastionTexts.IsReady) return;
            _locale = BastionTexts.CurrentLanguageCode;
            _controls.Show(this, _marked || !Playing);
        }

        private void Update()
        {
            if (BastionTexts.IsReady && (_controls.PreferencesChanged() || _locale != BastionTexts.CurrentLanguageCode)) Refresh();
            if (!Mathf.Approximately(_aspect, _camera.aspect)) Frame();
            var mouse = Mouse.current;
            if (_lens.Navigate(_camera, mouse != null && HudVisible && _controls.Contains(mouse.position.ReadValue()))) Frame();
            if (GameInput.Blocked) return;
            if (GameInput.Pressed(GameCommand.ToggleHud)) ToggleHud();
            if (GameInput.Pressed(GameCommand.Home)) SetView(0);
            if (GameInput.Pressed(GameCommand.NextLayer)) SetView((View+1)%4);
            if (GameInput.Pressed(GameCommand.Pause)) TogglePause();
            if (GameInput.Pressed(GameCommand.Interrupt)) Interrupt();
            else if (GameInput.Pressed(GameCommand.Issue)) Issue();
            AdvancePlayback(Time.deltaTime * GamePreferences.Speed);
        }

        private static Transform Node(Transform parent, string label)
        {
            var node = new GameObject(label).transform;
            node.SetParent(parent, false);
            return node;
        }

        private void OnDisable()
        {
            if (_runtime && gameObject.activeInHierarchy) _runtime.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_runtime) _runtime.gameObject.SetActive(true);
        }

        private void Release()
        {
            _west?.Exterior.Dispose();
            _east?.Exterior.Dispose();
            _effects?.Dispose();
            Clear(_stage);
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

        private void OnDestroy()
        {
            Release();
            Clear(_runtime);
            foreach (var mat in new[] { _steel, _flat, _sky, _sprites, _bed })
                if (mat) Destroy(mat);
        }

        private sealed class Vehicle
        {
            internal readonly Transform Body;
            internal readonly FirstMarchExterior Exterior;
            internal readonly DuelLivery Livery;
            private readonly DuelMachine _unit;
            private readonly int _facing;
            private readonly Func<float,float> _ground;
            private Vector2 _start;
            private float _odometer;
            private bool _power;

            internal Vehicle(BastionDuel view, DuelMachine unit, bool east)
            {
                _unit = unit;
                _facing = east ? -1 : 1;
                Body = Node(view._stage, east ? "East" : "West");
                Body.localScale = new Vector3(_facing, 1, 1);
                _ground = _ => -Body.localPosition.y;
                Exterior = new FirstMarchExterior(Body, unit.Equipment, view._steel, view._flat, view._sprites);
                Livery = new DuelLivery(Body, east, view._flat);
                UpdatePower();
                Remember();
            }

            internal void UpdatePower() => _power = _unit.Powered;
            private Vector2 Point => new((float)_unit.Position.X-24*_facing, (float)_unit.Position.Y);
            internal void Remember()
            {
                _start = Point;
                _odometer = (float)_unit.Moved;
            }

            internal void Sample(float progress, float dt)
            {
                Body.localPosition = Vector2.Lerp(_start, Point, progress);
                float travelled = Mathf.Lerp(_odometer, (float)_unit.Moved, progress);
                float speed = dt > .0001f ? (travelled - Exterior.Distance)/dt : 0;
                Exterior.Sample(travelled, _ground, _power, speed, dt);
            }
        }
    }
}
