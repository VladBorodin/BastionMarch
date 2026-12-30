using System;
using System.IO;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace BastionMarch.Presentation.Bastions
{
    [DisallowMultipleComponent]
    public sealed class BastionOperation : MonoBehaviour
    {
        public const double PhaseSeconds=.84;
        [SerializeField] private Camera _camera;
        [SerializeField] private Shader _steelShader, _skyShader, _spriteShader, _bedShader;
        private Transform _runtime;
        private OperationTheatre _field;
        private OperationDesk _desk;
        private string _locale;
        private double _clock;
        private float _time;
        private OperationHull _preview;
        private bool _revealed;
        public Camera ViewCamera => _camera;
        public OperationRun Run { get; private set; }
        public OperationHull Hull => Run?.Player ?? _preview;
        public bool Ready => _locale!=null;
        public bool Playing { get; private set; }
        public bool Paused { get; private set; }
        public bool Loop { get; private set; }
        public int Speed { get; private set; }=1;
        public bool Personnel { get; private set; }
        public bool Cutaway { get; private set; }
        public bool Effects { get; private set; }=true;
        public bool Planning => Run?.Stage==OpStage.Battle && !Playing;
        public bool Combat => Playing || Run?.Stage==OpStage.Battle;
        public bool Contact => Combat && Run.Battle.Intel.Visual && (!Playing || _revealed || _known);
        public float Progress => Playing ? Mathf.Clamp01((float)(_clock/PhaseSeconds)) : 1;
        public float Transit { get; private set; }
        public OpCommand Order => Plan;
        internal OpCommand Plan;
        internal bool EnemyAi=true;
        internal RangeWeather Weather;
        internal ConvoyRoute Road;
        internal OpPlace Destination;
        internal string Notice;
        internal float Zoom=1;
        internal bool Confirm;
        private bool _known;
        // Editor tests have a private slot inside their Library. They never
        // read or replace a player's last sortie, even on an assertion failure.
        private string _slot;
        private string SavePath => _slot ?? Path.Combine(Application.persistentDataPath,"BastionMarch-Operation-v1.sav");
        #if UNITY_EDITOR
        public void UseTestSlot()
        {
            if(Run!=null) throw new InvalidOperationException();
            _slot=Path.Combine(Application.dataPath,"..","Library","BastionMarch",Guid.NewGuid()+".sav");
            Directory.CreateDirectory(Path.GetDirectoryName(_slot));
            Refresh();
        }
        #endif
        internal bool Saved => File.Exists(SavePath);

        private void Awake()
        {
            _runtime=ArtilleryField.Node(transform,"Operation");
            if (EventSystem.current==null)
            {
                var events=ArtilleryField.Node(_runtime,"Operation input").gameObject;
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            _field=new OperationTheatre(_runtime,_camera,_steelShader,_skyShader,_spriteShader,_bedShader);
            _desk=new OperationDesk(this,_runtime,_field.Screen);
            Hangar(OpFrame.Tracked);
        }

        internal void Hangar(OpFrame frame)
        {
            Run=null;
            _preview=new OperationHull(frame);
            ResetView();
        }

        private void ResetView()
        {
            Loop=Paused=Playing=Personnel=Cutaway=Confirm=false;
            Speed=1;
            Zoom=1;
            Transit=0;
            Notice=null;
            _clock=0;
            Plan=OpCommand.Initial;
            if(Run!=null)
            {
                if(Run.Place==OpPlace.Redoubt) Plan.X=2500;
                if(Run.Battle!=null && Run.Battle.Tick>0)
                {
                    Plan=Run.Battle.LastOrder;
                    Plan.Withdraw=false;
                    Plan.Scout=ScoutOrder.Keep;
                    Plan.X=Mathf.Clamp((int)Run.Battle.Marker,0,3600);
                    Plan.Emergency=Hull.Emergency;
                    Plan.Priority=Hull.Priority;
                }
                Destination=Run.Place==OpPlace.Home ?
                    Run.PatrolGone ? OpPlace.Redoubt : OpPlace.Patrol : OpPlace.Home;
                Road=ConvoyRoute.Road;
                if(Run.Place==OpPlace.Redoubt && !Run.PatrolGone)
                    Road=ConvoyMobility.Limit(Hull.Chassis);
            }
            _field.Reset(_time);
            Refresh();
        }

        internal void StartRun()
        {
            Run=new OperationRun(Hull.Frame);
            ResetView();
        }

        internal void Depart()
        {
            if(Run.Depart(Destination,Road,EnemyAi,Weather)) ResetView();
        }

        internal void Arrive()
        {
            if(Run.Arrive()) ResetView();
        }

        internal void Debrief()
        {
            if(Run.AcceptReport()) ResetView();
        }

        internal void Abandon()
        {
            if(Confirm && (Run.Concede() || Run.Recover())) ResetView();
            else { Confirm=!Confirm; Refresh(); }
        }

        internal void Files()
        {
            if(Run==null || Playing || Run.Stage==OpStage.March) return;
            Personnel=true;
            Refresh(true);
        }

        internal void ClosePanel()
        {
            Personnel=false;
            Refresh();
        }

        internal void Section() { Cutaway=!Cutaway; Refresh(); }
        internal void ToggleFx() { Effects=!Effects; Refresh(); }
        internal void Magnify() { Zoom=Zoom>1 ? 1 : 1.51f; Refresh(); }
        internal void Faster() { Speed=Speed==4 ? 1 : Speed*2; Refresh(); }
        internal void Repeat() { Loop=!Loop; Refresh(); }

        internal void SaveGame()
        {
            if(Run==null || !Run.ReadyToSave || Playing) return;
            try
            {
                string temp=SavePath+".new";
                File.WriteAllText(temp,Run.Save());
                if(Saved) File.Replace(temp,SavePath,SavePath+".prev");
                else File.Move(temp,SavePath);
                Notice="saved";
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { Notice="io"; }
            Refresh();
        }

        internal void LoadGame()
        {
            if(Run!=null) return;
            try
            {
                if(Saved && OperationRun.TryRestore(File.ReadAllText(SavePath),out var restored))
                {
                    Run=restored;
                    EnemyAi=Run.Ai;
                    Weather=Run.Weather;
                    ResetView();
                    return;
                }
                Notice="invalid";
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { Notice="io"; }
            Refresh();
        }

        internal void Execute(bool withdraw=false)
        {
            if(!Planning || Personnel) return;
            var cmd=Plan;
            cmd.Withdraw=withdraw;
            if(withdraw)
            {
                cmd.Phases=Math.Max(3,cmd.Phases);
                cmd.Scout=ScoutOrder.Keep;
                Loop=false;
            }
            if(!Run.Issue(Run.Battle.Time,cmd))
            {
                Notice="denied";
                Loop=false;
                Refresh();
                return;
            }
            Plan.Scout=ScoutOrder.Keep;
            Paused=Confirm=false;
            Notice=null;
            BeginPhase();
        }

        private void BeginPhase()
        {
            var b=Run.Battle;
            _known=b.Intel.Visual;
            _field.Before(b);
            if(!Run.Step(b.Time)) throw new InvalidOperationException("Stale operation phase");
            _clock=0;
            Playing=true;
            _revealed=false;
            if(b.Stopped || b.Intel.Patrol==ScoutStatus.Lost ||
                Hull.Roof.Status=="empty" && (!b.Intel.Visual || !Plan.Bow ||
                Hull.Bow.Status is "op.range" or "op.mount" or "empty")) Loop=false;
            Refresh();
        }

        internal void Pause()
        {
            if(Playing) Paused=!Paused;
            Refresh();
        }

        internal void Interrupt()
        {
            if(!Playing) return;
            Loop=false;
            var b=Run.Battle;
            if(b.CanInterrupt) Run.Interrupt(b.Time);
            Paused=false;
            Refresh();
        }

        // Consume elapsed presentation time. One accepted command can launch
        // multiple phases, but each phase must finish its visible flight first.
        public void AdvancePlayback(double seconds)
        {
            if(!Ready || Paused || Personnel || seconds<=0 || !double.IsFinite(seconds)) return;
            seconds*=Speed;
            if(!Playing)
            {
                if(Run?.Stage==OpStage.March) Transit+=(float)seconds;
                _time+=(float)seconds;
                Draw();
                return;
            }
            while(seconds>1e-8 && Playing)
            {
                double dt=Math.Min(PhaseSeconds-_clock,seconds);
                seconds-=dt;
                _clock+=dt;
                _time+=(float)dt;
                var b=Run.Battle;
                if(!_revealed && Progress>=.15+.85*Math.Max(b.Reveal,b.EnemyReveal)-1e-6)
                {
                    _revealed=true;
                    Refresh();
                }
                Draw();
                if(_clock<PhaseSeconds-1e-8) return;
                Playing=false;
                if(Plan.Track) Plan.X=Mathf.Clamp((int)Math.Round(b.Marker),0,3600);
                if(b.Active) BeginPhase();
                else if(b.Stopped && !b.Settled || Loop && !b.Stopped) Execute();
                else { Loop=Paused=false; Refresh(); }
            }
        }

        internal void Refresh(bool reset=false)
        {
            if(!BastionTexts.IsReady)
            {
                Draw();
                return;
            }
            _locale=BastionTexts.CurrentLanguageCode;
            Draw();
            _desk.Refresh(reset,Playing && !_revealed);
        }

        private void Draw()
        {
            _field.Display(this,_time);
            _desk.Motion(_field);
        }

        public void PointAt(Vector2 screen)
        {
            if(Ready && Planning && !Personnel) _desk.Pick(screen,_field);
        }

        private void Update()
        {
            if(BastionTexts.IsReady && _locale!=BastionTexts.CurrentLanguageCode) Refresh();
            if(!Ready) return;
            var keys=Keyboard.current;
            if(keys!=null && keys.escapeKey.wasPressedThisFrame)
            {
                if(Personnel) ClosePanel();
                else if(Playing) Pause();
            }
            if(!Personnel)
            {
                if(keys!=null && keys.spaceKey.wasPressedThisFrame)
                {
                    if(Playing) Pause();
                    else if(Planning) Execute();
                }
                if(Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame && Planning)
                    PointAt(Mouse.current.position.ReadValue());
            }
            AdvancePlayback(Time.deltaTime);
        }

        private void OnDisable()
        {
            if(_runtime && gameObject.activeInHierarchy) _runtime.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if(_runtime) _runtime.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            _desk?.Dispose();
            _field?.Dispose();
            if(_runtime) Destroy(_runtime.gameObject);
        }
    }
}
