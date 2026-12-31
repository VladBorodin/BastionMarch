using System;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using Object = UnityEngine.Object;

namespace BastionMarch.Presentation.Bastions
{
    public enum ShowcaseRoute { None, Crew, Feed }

    /// <summary>One isolated machine. Camera, locale and section changes leave the drill intact.</summary>
    [DisallowMultipleComponent]
    public sealed partial class BastionShowcase : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _steelShader;
        [SerializeField] private Shader _skyShader;
        [SerializeField] private Shader _spriteShader;

        private static readonly Vector2 Home = new(19.05f,2.1f);
        private readonly ShowcaseCrew _people = new();
        private readonly ShowcaseInterior _kit = new();
        private Material _steel, _flat, _sky, _sprites, _inside;
        private Transform _runtime, _body, _facade, _rooms, _guide, _skyline, _world;
        private ShowcaseControls _controls;
        private ShowcaseExterior.Lights _lights;
        private ShowcaseWalk _preview;
        private readonly ShowcaseRooms.ShaftDisplay _shaft = new(), _livingShaft = new();
        public bool ShaftCutaway => _shaft.Cutaway;
        private float _aspect;
        private Vector2 _dragStart, _dragCamera;
        private bool _drag;
        private string _locale;
        public Camera ViewCamera => _camera;
        public ShowcaseScenario Scenario { get; private set; }
        public BastionArmorContour Contour { get; private set; }
        public ArmorSlopeProfile Profile { get; private set; } = ArmorSlopeProfile.Balanced;
        public bool Cutaway { get; private set; }
        public bool HudVisible { get; private set; } = true;
        public float Magnification { get; private set; } = 1;
        public ShowcaseRoute Highlight { get; private set; }
        public GridPosition? Selected { get; private set; }
        public int PreviewPhase => _preview?.Phase ?? 0;
        public bool PreviewRunning => _preview != null && _preview.Running;
        public bool PreviewComplete => _preview != null && _preview.Complete;
        public bool Ready => Scenario != null && _controls != null && _locale != null;

        private void Awake()
        {
            if (_camera == null || _steelShader == null || _skyShader == null || _spriteShader == null)
                throw new InvalidOperationException("The saved BastionShowcase scene is missing rendering references.");
            _steel = MaterialFor(_steelShader);
            _inside = MaterialFor(_steelShader);
            _flat = MaterialFor(_steelShader);
            _flat.SetFloat("_Wear",0f);
            _sky = MaterialFor(_skyShader);
            _sprites = MaterialFor(_spriteShader);
            _runtime = Node(transform,"Showcase runtime");
            _world = Node(_runtime,"Training range");
            _skyline = ShowcaseLandscape.Build(_world,_sky,_flat);
            if (EventSystem.current == null)
            {
                var events = Node(_runtime,"Showcase input").gameObject;
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            _controls = new ShowcaseControls(this,_runtime);
            ResetDrill();
            GameSettingsPanel.Attach(this);
            _runtime.gameObject.SetActive(isActiveAndEnabled);
        }

        private static Material MaterialFor(Shader shader) =>
            new Material(shader) { hideFlags = HideFlags.DontSave };

        private static Transform Node(Transform parent,string label)
        {
            var node = new GameObject(label).transform;
            node.SetParent(parent,false);
            return node;
        }

        private static void Clear(Transform root)
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            ReleaseMeshes(root);
            Object.Destroy(root.gameObject);
        }

        private static void ReleaseMeshes(Transform root)
        {
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.name.StartsWith("Showcase",StringComparison.Ordinal)) continue;
                filter.sharedMesh = null;
                Object.Destroy(mesh);
            }
        }

        private void OnDisable()
        {
            _drag = false;
            if (_runtime != null && gameObject.activeInHierarchy)
                _runtime.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_runtime != null && !_runtime.gameObject.activeSelf)
                _runtime.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            if (_runtime != null)
            {
                ReleaseMeshes(_runtime);
                Destroy(_runtime.gameObject);
            }
            _kit.Dispose();
            _watch.Dispose();
            _people.Dispose();
            foreach (var m in new[] { _steel,_inside,_flat,_sky,_sprites })
                if (m != null) Destroy(m);
        }

        private void Update()
        {
            if (Scenario == null || _camera == null) return;
            float dt = GameInput.Blocked ? 0f : Time.deltaTime * GamePreferences.Speed;
            _kit.Tick(dt);
            if (Living) _watch.Tick(dt);
            if (Cutaway && _preview != null && _preview.Advance(dt))
                RefreshControls();
            if (!Mathf.Approximately(_aspect,_camera.aspect))
                SetCamera(_camera.transform.position,Magnification);
            if (BastionTexts.IsReady && (_controls.PreferencesChanged() || _locale != BastionTexts.CurrentLanguageCode))
            {
                _locale = BastionTexts.CurrentLanguageCode;
                RefreshControls();
            }
            if (GameInput.Blocked) { _drag = false; return; }
            if (GameInput.Pressed(GameCommand.NextLayer)) SetView(!Living && !Cutaway);
            if (GameInput.Pressed(GameCommand.Living)) ShowLiving();
            if (GameInput.Pressed(GameCommand.Lift)) ToggleShaft();
            if (GameInput.Pressed(GameCommand.Journal)) ToggleJournal();
            if (GameInput.Pressed(GameCommand.ToggleHud)) ToggleControls();
            if (GameInput.Pressed(GameCommand.Home)) Fit();
            if (!Living)
            {
                if (GameInput.Pressed(GameCommand.Pause)) TogglePreview();
                if (GameInput.Pressed(GameCommand.Phase1)) InspectPhase(1);
                if (GameInput.Pressed(GameCommand.Phase2)) InspectPhase(2);
                if (GameInput.Pressed(GameCommand.Phase3)) InspectPhase(3);
                if (GameInput.Pressed(GameCommand.Phase4)) InspectPhase(4);
                if (GameInput.Pressed(GameCommand.Phase5)) InspectPhase(5);
            }
            if (GameInput.Pressed(GameCommand.Cancel))
            {
                if (!HudVisible) ToggleControls();
                if (JournalOpen) ToggleJournal();
                else if (Living) SelectLiving(null);
                else Select(null);
            }

            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 pos = mouse.position.ReadValue();
            bool over = HudVisible && _controls.Contains(pos);
            if (GameInput.Pressed(GameCommand.Pan) && !over)
            {
                _dragStart = pos;
                _dragCamera = _camera.transform.position;
                _drag = true;
            }
            if (!GameInput.Held(GameCommand.Pan)) _drag = false;
            if (_drag)
            {
                float scale = 2*_camera.orthographicSize/Mathf.Max(1,_camera.pixelHeight);
                SetCamera(_dragCamera - GameCameraInput.Drag(pos-_dragStart)*scale,Magnification);
            }
            if (over || _drag) return;
            float scroll = GameCameraInput.Wheel;
            if (Mathf.Abs(scroll) > .001f)
            {
                var anchor = _camera.ScreenToWorldPoint(pos);
                SetCamera(_camera.transform.position,Magnification*GameCameraInput.ZoomMultiplier(scroll));
                SetCamera(_camera.transform.position + anchor - _camera.ScreenToWorldPoint(pos),Magnification);
            }
            if (GameInput.Pressed(GameCommand.Select) && (Cutaway || Living))
            {
                Vector3 p = _camera.ScreenToWorldPoint(pos);
                var cell = new GridPosition(Mathf.FloorToInt(p.x/3),Mathf.FloorToInt(p.y/2));
                if (Living) SelectLiving(cell);
                else Select(cell);
            }
        }

        public void Fit() => SetCamera(Home,1);

        public void InspectGun()
        {
            SetView(true);
            SetCamera(new Vector2(32f,1.58f),3.12f);
        }

        public void SetCamera(Vector2 center,float zoom)
        {
            bool wasZoomed = Magnification > 1.01f;
            Magnification = Mathf.Clamp(zoom,1,6);
            _aspect = Mathf.Max(.1f,_camera.aspect);
            _camera.orthographicSize = Mathf.Max(7.5f,22.35f/_aspect)/Magnification;
            float limit = 1-1/Magnification;
            float x = Mathf.Clamp(center.x,Home.x - 20*limit,Home.x+20*limit);
            float y = Mathf.Clamp(center.y,Home.y - 5f*limit,Home.y+7f*limit);
            _camera.transform.position = new Vector3(x,y,-50);
            _skyline.localPosition = new Vector3((x-Home.x)*.58f,0,0);
            if (wasZoomed != (Magnification > 1.01f)) RefreshControls();
        }

        public void SetView(bool cutaway) => SwitchView(cutaway, false);

        public void ToggleShaft()
        {
            if (!Cutaway && !Living) return;
            _shaft.Show(!ShaftCutaway);
            _livingShaft.Show(ShaftCutaway);
            _preview?.Draw();
            RefreshControls();
        }

        private void SwitchView(bool cutaway, bool living)
        {
            if (!cutaway && PreviewRunning) _preview.Toggle();
            Cutaway = cutaway;
            Living = living;
            if (living && _domestic == null) BuildLiving();
            if (_domestic != null) _domestic.gameObject.SetActive(living);
            _rooms.gameObject.SetActive(cutaway);
            _facade.gameObject.SetActive(!cutaway && !living);
            if (_guide != null) _guide.gameObject.SetActive(cutaway);
            RefreshControls();
        }

        public void SetProfile(ArmorSlopeProfile profile)
        {
            var contour = BastionArmorContour.Build(Scenario.Hull,profile);
            Clear(_body);
            _body = Node(_world,"Outer assembly");
            _facade = Node(_body,"Removable plates");
            var external = Node(_body,"Running gear and fittings");
            _lights = ShowcaseExterior.Build(_facade,external,Scenario.Hull,contour,_steel);
            _lights.SetPowered(Scenario.GeneratorOnline);
            _facade.gameObject.SetActive(!Cutaway && !Living);
            Contour = contour;
            Profile = profile;
            RefreshControls();
        }

        public void Select(GridPosition? cell)
        {
            Selected = cell.HasValue && Scenario.Hull.IsHullCell(cell.Value) ? cell : null;
            Highlight = Selected == Scenario.Gun.Position ? ShowcaseRoute.Crew : ShowcaseRoute.None;
            if (Selected.HasValue) SetView(true);
            RefreshGuide();
        }

        public void ShowRoute(ShowcaseRoute route)
        {
            Highlight = route;
            Selected = route == ShowcaseRoute.None ? (GridPosition?)null : Scenario.Gun.Position;
            if (route != ShowcaseRoute.None) SetView(true);
            RefreshGuide();
        }

        private bool OpenPreview()
        {
            if (!Scenario.HasCrewRoute) return false;
            if (Highlight != ShowcaseRoute.Crew) ShowRoute(ShowcaseRoute.Crew);
            else if (!Cutaway) SetView(true);
            _preview ??= new ShowcaseWalk(_guide,Scenario,_people,_flat,_sprites,_shaft);
            return true;
        }

        public void TogglePreview()
        {
            if (!OpenPreview()) return;
            _preview.Toggle();
            RefreshControls();
        }

        public void InspectPhase(int phase)
        {
            if (phase < 1 || phase > Scenario.PhaseEnds.Count || !OpenPreview()) return;
            _preview.Seek(phase);
            RefreshControls();
        }

        public void ToggleLadder()
        {
            Scenario.SetLadderBlocked(!Scenario.LadderBlocked);
            ShowRoute(ShowcaseRoute.Crew);
            RefreshRooms();
        }

        public void ToggleDoor()
        {
            Scenario.SetStoreDoorOpen(!Scenario.StoreDoorOpen);
            ShowRoute(ShowcaseRoute.Crew);
            RefreshRooms();
        }

        public void ToggleGenerator()
        {
            Scenario.SetGeneratorOnline(!Scenario.GeneratorOnline);
            if (!Living) SetView(true);
            InvalidateLiving();
            RefreshRooms();
        }

        public bool DeliverPackage()
        {
            if (!Scenario.TryFeed()) return false;
            ShowRoute(ShowcaseRoute.Feed);
            InvalidateLiving();
            RefreshRooms();
            return true;
        }

        public void ToggleControls()
        {
            HudVisible = !HudVisible;
            _controls.Visible = HudVisible;
            RefreshControls();
        }

        public void ResetDrill() => OpenDrill(ShowcaseScenario.Create());

        private void OpenDrill(ShowcaseScenario scenario)
        {
            Living = false;
            JournalOpen = false;
            LivingCell = null;
            _notice = null;
            InvalidateLiving();
            Scenario = scenario;
            Highlight = ShowcaseRoute.None;
            Selected = null;
            Cutaway = false;
            SetProfile(ArmorSlopeProfile.Balanced);
            RefreshRooms();
            RefreshGuide();
            Fit();
        }

        private void RefreshRooms()
        {
            Clear(_rooms);
            _rooms = Node(_world,"Decks and equipment");
            _inside.SetFloat("_LightLevel",Scenario.GeneratorOnline ? 1f : .63f);
            _lights.SetPowered(Scenario.GeneratorOnline);
            ShowcaseRooms.Build(_rooms,Scenario,_kit,_people,_inside,_sprites,_shaft);
            _rooms.gameObject.SetActive(Cutaway);
            RefreshControls();
        }

        private void RefreshGuide()
        {
            _preview = null;
            Clear(_guide);
            _guide = Node(_world,"Route overlay");
            ShowcaseGuides.Build(_guide,Scenario,Highlight,Selected,_flat);
            _guide.gameObject.SetActive(Cutaway);
            RefreshControls();
        }

        private void RefreshControls()
        {
            if (Ready && HudVisible) _controls.Refresh();
        }
    }
}
