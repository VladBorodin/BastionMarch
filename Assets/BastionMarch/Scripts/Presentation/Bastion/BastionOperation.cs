using System;
using System.IO;
using System.Linq;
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
    public sealed partial class BastionOperation : MonoBehaviour
    {
        public const double PhaseSeconds=.84;
        public double PhaseDuration=>Run?.Player.Tactical==true ? OperationEngagement.TacticalSeconds : PhaseSeconds;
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
        private RangeIntelView _previousIntel;
        private double _reportAt;
        internal RangeIntelView Bulletin => Playing && !_revealed ? _previousIntel : Run.Battle.Intel;
        public Camera ViewCamera => _camera;
        public OperationRun Run { get; private set; }
        public OperationHull Hull => _fitting ?? Run?.Player ?? _preview;
        public bool Ready => _locale!=null;
        public bool Playing { get; private set; }
        public bool Paused { get; private set; }
        public bool Loop { get; private set; }
        private int _approachLimit;
        public bool UntilContact=>_approachLimit>0 && Loop;
        private float _speed=1;
        public float Speed { get=>UntilContact ? 8 : _speed; private set=>_speed=value; }
        public bool FollowingScout => _desk!=null && _desk.ScoutSelected;
        internal bool WatchHostile;
        public bool WatchingEnemyPatrol=>FollowingScout && !Personnel && Front && Combat && WatchHostile &&
            Bulletin.EnemyPatrolX.HasValue && Run.Battle.Intel.EnemyPatrolX.HasValue;
        public bool OnPatrol=>FollowingScout && !Personnel && Front && Combat &&
            (WatchingEnemyPatrol || WatchingPosition || Run.Battle.Intel.PatrolX.HasValue);

        // Gunners traverse before firing. The rest of the world keeps moving.
        internal float ShotProgress=>Mathf.Clamp01((Progress-.15f)/.85f);
        // Use the same hand-off for the gate, camera and both map markers.
        // On return the vehicle must reach the platform before the hoist rises.
        internal float PatrolLift(out float travel)
        {
            travel=Progress;
            var ramp=Hull.Landing;
            if(!Hull.FieldOps || !ramp.Open || ramp.Room<0) return 0;
            var view=Run.Battle.Intel;
            bool boarding=view.Docking;
            if(!boarding && _previousIntel?.Patrol!=ScoutStatus.Ready) return 0;
            float t=boarding ? 1-Progress : Progress;
            if(Hull.Rooms[ramp.Room].Role==OpRole.Shaft)
                return ConvoyHatch.FlatDeckHeight*Mathf.SmoothStep(1,0,t*4);
            const float handoff=.52f;
            float fraction=Mathf.Clamp01((t-handoff)/(1-handoff));
            travel=boarding ? 1-fraction : fraction;
            return (float)ramp.Height*Mathf.SmoothStep(1,0,t/handoff);
        }

        internal float? PatrolPosition(bool enemy)
        {
            var now=Run.Battle.Intel;
            decimal? current=enemy ? now.EnemyPatrolX : now.PatrolX;
            if(!current.HasValue || enemy && !Bulletin.EnemyPatrolX.HasValue) return null;
            decimal? prior=enemy ? _previousIntel?.EnemyPatrolX : _previousIntel?.PatrolX;
            if(!enemy && _previousIntel?.Patrol==ScoutStatus.Ready)
                prior=Hull.FieldOps ? current.Value-now.PatrolVelocity : (decimal)Run.Battle.WestPose.X;
            float travel=Progress;
            if(!enemy) PatrolLift(out travel);
            return Mathf.Lerp((float)(prior ?? current.Value),(float)current.Value,travel);
        }
        public bool Personnel { get; private set; }
        public bool Cutaway { get; private set; }
        public bool ShaftCutaway { get; private set; }
        internal bool CanInspectLift => Cutaway && Hull.Lifts.Count>0 && !OnPatrol &&
            (Inspecting || Designing && _fitting!=null);
        internal GameSettingsPanel Settings { get; private set; }
        private int _profileRevision=-1, _inputRevision=-1;
        private float _baseSpeed;
        private bool _basePause, _baseEffects;
        public bool Effects { get; private set; }=true;
        public bool Planning => Run?.Stage==OpStage.Battle && !Playing;
        public bool Combat => Playing || Run?.Stage==OpStage.Battle;
        public bool Contact => Combat && Run.Battle.Intel.Visual && (!Playing || _revealed || _known);
        public float Progress => Playing ? Mathf.Clamp01((float)(_clock/PhaseDuration)) : 1;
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
        public bool Domestic { get; private set; }
        public int Inspected { get; private set; }=-1;
        public float Magnification => Zoom;
        internal OperationTheatre View => _field;
        internal bool Front => Run?.IsFront==true;
        internal bool Inspecting => !Designing && !Personnel && (Run==null || Combat || Run.Stage==OpStage.March);
        internal bool AutoPause=true;
        internal bool Hidden;
        private bool _pauseAtReport;
        private bool _drag;
        private Vector2 _lastMouse;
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
            Settings=GameSettingsPanel.Attach(this);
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
            if(Trial) { ReturnFromTrial(); return; }
            Run=null;
            _preview=OpBlueprint.Flagship(frame).BuildTactical();
            ResetView();
        }

        private void ResetView()
        {
            _approachLimit=0;
            _previousIntel=null;
            _lastPosts=null;
            Loop=Paused=Playing=Personnel=Cutaway=Confirm=Domestic=Hidden=_drag=_pauseAtReport=false;
            Inspected=-1;
            _desk.ResetStation();
            Speed=GamePreferences.Speed;
            Zoom=1;
            Transit=0;
            Notice=null;
            _clock=0;
            Plan=OpCommand.Initial;
            if(Run!=null)
            {
                if(Front && Run.Battle!=null) Plan=Run.Battle.InitialOrder;
                else if(Run.Place==OpPlace.Redoubt) Plan.X=2500;
                if(Run.Battle!=null && Run.Battle.Tick>0)
                {
                    Plan=Run.Battle.LastOrder;
                    Plan.Withdraw=false;
                    Plan.Scout=ScoutOrder.Keep;
                    if(!Front) Plan.X=Mathf.Clamp((int)Run.Battle.Marker,0,3600);
                    Plan.Smoke=Plan.Scan=false;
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

        internal void StartFront()
        {
            Run=OperationRun.Front(Hull.Frame);
            ResetView();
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
            if(!HatchLocked && Run.Arrive()) ResetView();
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

        internal int Layer => Domestic ? 2 : Cutaway ? 1 : 0;
        internal void SelectLayer(int layer)
        {
            Domestic=layer==2;
            Cutaway=layer!=0;
            Refresh();
        }
        internal void Section() => SelectLayer(Cutaway ? 0 : 1);
        public void ToggleLiftView()
        {
            if(!CanInspectLift) return;
            ShaftCutaway=!ShaftCutaway;
            if(Designing) _field.Display(this,_time);
            Refresh();
        }
        internal void StartLiftPreview()
        {
            DemonstrateLift=!DemonstrateLift;
            if(DemonstrateLift) ShaftCutaway=true;
        }

        // The same layer actions apply to the model on the drawing desk and on a sortie.
        internal void ViewInput(Action<int> layer,Action home)
        {
            if(GameInput.Pressed(GameCommand.Home)) { home(); Refresh(); }
            if(GameInput.Pressed(GameCommand.NextLayer)) layer((Layer+1)%3);
            if(GameInput.Pressed(GameCommand.Armor)) layer(0);
            if(GameInput.Pressed(GameCommand.Posts)) layer(1);
            if(GameInput.Pressed(GameCommand.LivingLayer) || GameInput.Pressed(GameCommand.Living)) layer(2);
            if(GameInput.Pressed(GameCommand.Lift)) ToggleLiftView();
        }
        internal void Inspect(int room) { Inspected=room; Refresh(); }
        public bool HatchLocked=>_field.HatchLocked;
        public float HatchExtension=>_field.HatchExtension;
        public bool CanDeploy=>Run?.Stage==OpStage.March && !Paused && _field.CanDeploy;
        public bool ToggleHatch()
        {
            if(Run?.Stage!=OpStage.March || (!_field.HatchRequested && !CanDeploy) || !_field.ToggleHatch())
                return false;
            Paused=false;
            Notice=null;
            if(_field.HatchRequested) _field.FocusExit(this);
            else _field.Home(this);
            Refresh();
            return true;
        }

        internal void Park()
        {
            if(HatchLocked) return;
            Notice=_field.ToggleParking() ? null : "noPark";
            Refresh();
        }
        internal void Shift() { _field.ChangeWatch(); Refresh(); }
        internal void ToggleFx() { Effects=!Effects; Refresh(); }
        internal void Magnify()
        {
            if(Zoom>1) _field.Home(this);
            else if(Inspected>=0) _field.Focus(this,Inspected);
            else Zoom=1.51f;
            Refresh();
        }
        internal void Faster()
        {
            // Changing pace cancels the temporary repeat, never leaves an
            // unlimited repeat behind when the contact watchdog is gone.
            if(UntilContact) Loop=false;
            _approachLimit=0;
            Speed=Speed>=4 ? Front ? .25f : 1 : Speed*2;
            Refresh();
        }
        internal void Repeat() { _approachLimit=0; Loop=!Loop; Refresh(); }

        internal void ApproachContact()
        {
            if(!Planning || Personnel || !Hull.Tactical || Run.Battle.Stopped || Contact) return;
            _approachLimit=Run.Battle.Tick+240;
            Loop=true;
            Execute();
        }

        internal void SaveGame()
        {
            if(Trial || Designing || Run==null || !Run.ReadyToSave || Playing) return;
            try
            {
                string temp=SavePath+".new";
                if(!Run.TrySave(out var data))
                {
                    Notice="logFull";
                    Refresh();
                    return;
                }
                File.WriteAllText(temp,data);
                if(Saved) File.Replace(temp,SavePath,SavePath+".prev");
                else File.Move(temp,SavePath);
                Notice="saved";
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { Notice="io"; }
            Refresh();
        }

        public bool RestoreOperation(string data)
        {
            if(Run!=null || Designing || !OperationRun.TryRestore(data,out var restored)) return false;
            Run=restored;
            EnemyAi=Run.Ai;
            Weather=Run.Weather;
            ResetView();
            return true;
        }

        internal void LoadGame()
        {
            if(Run!=null) return;
            try
            {
                if(Saved && RestoreOperation(File.ReadAllText(SavePath))) return;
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
                cmd.Scan=false;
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
            Plan.Smoke=Plan.Scan=false;
            Paused=Confirm=false;
            Notice=null;
            BeginPhase();
        }

        private void BeginPhase()
        {
            var b=Run.Battle;
            _previousIntel=b.Intel;
            _lastPosts=b.VisiblePosts;
            _known=_previousIntel.Visual;
            var patrol=b.Intel.Patrol;
            var fuse=Hull.Fuse;
            var severe=Hull.Crew.Severe;
            var taken=Hull.Openings;
            bool clear=Hull.Tactical && !Hull.Rooms.Any(r=>r.Fire>0);
            var conduct=b.VisibleBearing;
            _field.Before(b);
            if(!Run.Step(b.Time)) throw new InvalidOperationException("Stale operation phase");
            if(!b.Intel.EnemyPatrolX.HasValue) WatchHostile=false;
            if(WatchPost>=0 && !b.VisiblePosts.Any(p=>p.Id==WatchPost)) WatchPost=-1;
            _clock=0;
            Playing=true;
            _revealed=false;
            // Keep the old intelligence bulletin on screen until the last
            // observable impact, including misses and estimated end of flight.
            double end=Math.Max(b.Reveal,b.EnemyReveal);
            if(Front)
                foreach(var f in b.Flights)
                    if(f.Friendly && !f.Path.Instant && (f.Hit || f.Until>=f.Path.Duration-1e-8 || f.Until<f.Age+1-1e-8))
                        end=Math.Max(end,Math.Min(1,f.Until-f.Age));
            _reportAt=.15+.85*end;
            _pauseAtReport=Front && AutoPause && !b.Stopped && (
                !_known && b.Intel.Visual || patrol!=ScoutStatus.Lost && b.Intel.Patrol==ScoutStatus.Lost ||
                fuse<=0 && Hull.Fuse>0 || severe<Hull.Crew.Severe || taken<Hull.Openings ||
                clear && Hull.Rooms.Any(r=>r.Fire>0) ||
                conduct!=b.VisibleBearing && b.VisibleBearing is OpBearing.Panic or OpBearing.Leaving);
            if(Hull.Tactical && AutoPause && !b.Stopped && _known && !b.Intel.Visual &&
                b.LastOrder.Fire==OpFire.Ready && Hull.PatrolReady==0) _pauseAtReport=true;
            if(UntilContact && (b.Intel.Visual || b.Intel.Heard || b.Intel.EnemyPatrolX.HasValue ||
                b.Intel.Age==0 && b.Intel.MinX.HasValue || Hull.Fuse>0 || Hull.Crew.Severe>0 ||
                Hull.Openings>taken || Hull.Rooms.Any(r=>r.Fire>0) || b.Tick>=_approachLimit ||
                patrol!=ScoutStatus.Lost && b.Intel.Patrol==ScoutStatus.Lost))
                _pauseAtReport=true;
            if(b.Stopped || Front && (!Hull.RadioOnline || (Hull.Design?.Modern==true ?
                Hull.Posts.Count>0 && Hull.Posts.All(p=>p.Status=="empty") : Hull.Roof.Status=="empty")) ||
                b.Intel.Patrol==ScoutStatus.Lost && (!Front || !b.Searching) || !Front &&
                Hull.Roof.Status=="empty" && (!b.Intel.Visual || !Plan.Bow ||
                Hull.Bow.Status is "op.range" or "op.mount" or "empty")) Loop=false;
            Refresh();
        }

        internal void Pause()
        {
            if(Playing || Run?.Stage==OpStage.March) Paused=!Paused;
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
            if(GameInput.MenuOpen || !Ready || Paused || Personnel || seconds<=0 || !double.IsFinite(seconds)) return;
            if(Designing)
            {
                if(_fitting!=null)
                {
                    _time+=(float)seconds;
                    _field.Display(this,_time);
                }
                return;
            }
            seconds*=Speed;
            if(!Playing)
            {
                bool march=Run?.Stage==OpStage.March;
                int watch=march ? _field.Watch : 0;
                bool parked=march && _field.Parked;
                bool locked=march && HatchLocked;
                if(march) Transit+=(float)seconds;
                _time+=(float)seconds;
                Draw();
                if(march && (watch!=_field.Watch || parked!=_field.Parked || locked!=HatchLocked)) Refresh();
                return;
            }
            while(seconds>1e-8 && Playing)
            {
                double dt=Math.Min(PhaseDuration-_clock,seconds);
                seconds-=dt;
                _clock+=dt;
                _time+=(float)dt;
                var b=Run.Battle;
                if(!_revealed && Progress>=_reportAt-1e-6)
                {
                    _revealed=true;
                    if(_pauseAtReport && b.Active && !b.Interrupting)
                    {
                        Paused=true;
                        Hidden=false;
                        Loop=false;
                    }
                    if(_pauseAtReport) Loop=false;
                    Refresh();
                    if(Paused) return;
                }
                Draw();
                if(_clock<PhaseDuration-1e-8) return;
                Playing=false;
                if(!Front && Plan.Track) Plan.X=Mathf.Clamp((int)Math.Round(b.Marker),0,3600);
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
            if(Designing) { _dock.Refresh(); return; }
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
            if(!Ready || !Inspecting || Hidden) return;
            if(Combat && !Front)
            {
                if(Planning) _desk.Pick(screen,_field);
            }
            else _desk.SelectAt(screen,_field);
        }

        public void Navigate(Vector2 screen,float wheel,Vector2 pan)
        {
            if(!Ready || !Inspecting) return;
            if(!_desk.CameraAt(screen,wheel,pan))
            {
                if(!Hidden && !_desk.OnHull(screen)) return;
                if(wheel!=0) _field.ZoomAt(this,screen,GameCameraInput.ZoomMultiplier(wheel,1.19f));
                if(pan!=Vector2.zero) _field.Pan(pan);
            }
            Refresh();
        }

        private void Update()
        {
            if(!BastionTexts.IsReady) return;
            if(_profileRevision!=GamePreferences.Revision || _inputRevision!=GameInput.Revision ||
                _locale!=BastionTexts.CurrentLanguageCode)
            {
                if(_profileRevision<0 || _baseSpeed!=GamePreferences.Speed) Speed=_baseSpeed=GamePreferences.Speed;
                if(_profileRevision<0 || _basePause!=GamePreferences.AutoPause) AutoPause=_basePause=GamePreferences.AutoPause;
                if(_profileRevision<0 || _baseEffects!=GamePreferences.Effects) Effects=_baseEffects=GamePreferences.Effects;
                _profileRevision=GamePreferences.Revision;
                _inputRevision=GameInput.Revision;
                Refresh();
            }
            if(GameInput.Blocked)
            {
                _drag=false;
                if(Designing) _dock.SuspendInput();
                return;
            }
            if(Designing)
            {
                _dock.UpdateInput();
                AdvancePlayback(Time.deltaTime);
                return;
            }
            _desk.RefreshTextScale();
            if(GameInput.Pressed(GameCommand.Cancel))
            {
                if(Personnel) ClosePanel();
                else if(Hidden) { Hidden=false; Refresh(); }
                else if(!_desk.Back() && Playing) Pause();
            }
            if(Planning && Hull.Tactical && GameInput.Pressed(GameCommand.DamageAlarm)) _desk.ToggleAlarm();
            if(Inspecting)
            {
                if(GameInput.Pressed(GameCommand.ToggleHud)) { Hidden=!Hidden; Refresh(); }
                ViewInput(SelectLayer,_desk.Home);
                if(GameInput.Pressed(GameCommand.Effects)) ToggleFx();
                if(GameInput.Pressed(GameCommand.Park) && Run?.Stage==OpStage.March) Park();
                if(GameInput.Pressed(GameCommand.Hatch)) ToggleHatch();
                if(GameInput.Pressed(GameCommand.Interrupt) && Playing) Interrupt();
                if(GameInput.Pressed(GameCommand.Pause))
                {
                    if(Playing || Run?.Stage==OpStage.March) Pause();
                    else if(Planning) Execute();
                }
                else if(GameInput.Pressed(GameCommand.Issue) && Planning) Execute();
            }
            var mouse=Mouse.current;
            if(Inspecting && mouse!=null)
            {
                var point=mouse.position.ReadValue();
                if(GameInput.Pressed(GameCommand.Select)) PointAt(point);
                float wheel=GameCameraInput.Wheel;
                bool pan=GameInput.Held(GameCommand.Pan);
                var delta=_drag && pan ? GameCameraInput.Drag(point-_lastMouse) : Vector2.zero;
                if(delta!=Vector2.zero || wheel!=0) Navigate(point,wheel,delta);
                if(GameCameraInput.KeyboardPan!=Vector2.zero)
                    Navigate(new Vector2(Screen.width*.38f,Screen.height*.6f),0,GameCameraInput.KeyboardPan);
                _drag=pan;
                _lastMouse=point;
            }
            else _drag=false;
            AdvancePlayback(Time.deltaTime);
        }

        private void OnDisable()
        {
            _dock?.CancelMark();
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
