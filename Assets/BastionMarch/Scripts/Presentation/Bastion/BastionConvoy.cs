using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    public sealed partial class BastionMarchDemo
    {
        [SerializeField] private bool _startConvoy = false;
        private ConvoyControls _panel;
        private Transform _terrain;
        private readonly Dictionary<(MarchChassis, bool), Session> _sessions = new();
        private Session _active;
        public bool InConvoy => _active?.Watch != null;
        public float TransitSpeed => _active.Velocity;
        public MarchChassis Chassis => Scenario.Battery.Chassis;
        public ConvoySurvey Survey => _active?.Survey;
        public bool Overdrive => InConvoy && Survey.AllPowerToDrive((decimal)_active.Position);
        public bool Alarm => InConvoy && (_active.Alarm || Overdrive || !Status.HasPower);
        public int Resting => _active.Watch?.Resting ?? 0;
        public int OnDuty => _active.Watch?.OnDuty ?? Status.Personnel;
        public int WatchIndex => _active.Watch?.WatchIndex ?? 0;
        public int AxleCount => _exterior.AxleCount;
        public int FootCount => _exterior.FootCount;
        public int EmitterCount => _exterior.EmitterCount;
        private FirstMarchRoad ActiveRoad => InConvoy ? _active.Road : Scenario.Road;

        // A vehicle retains its own orders, faults, progress and watch. Only
        // rendering objects are rebuilt when another vehicle comes into view.
        private sealed class Session
        {
            internal readonly FirstMarchScenario State;
            internal readonly ConvoyWatch Watch;
            internal FirstMarchRoad Road;
            internal ConvoySurvey Survey;
            internal GridPosition Selection;
            internal MarchOrder Order;
            internal int Duration, Remaining, Brigade = 1;
            internal double Clock;
            internal bool Paused, Playing, Alarm;
            internal float Position, Velocity;
            internal double Rate = 1;
            internal bool Park, Open, HatchRoom;
            internal float Settle, Ramp;

            internal Session(MarchChassis chassis, bool convoy)
            {
                State = new FirstMarchScenario(chassis, convoy: convoy);
                Selection = State.Battery.Helm.Position;
                if (!convoy) return;
                Watch = new ConvoyWatch();
                SetRoute(new ConvoySurvey(State.Battery, ConvoyMobility.Limit(chassis)));
            }

            internal void SetRoute(ConvoySurvey survey)
            {
                Survey = survey;
                Road = new FirstMarchRoad(survey.Chassis, survey.Route);
                Clock = Position = Velocity = 0;
                Rate = 1;
                Park = false;
                Settle = 0;
                Playing = true;
            }
        }

        public void ToggleMode() => Activate(Chassis, !InConvoy);
        public void NextChassis() => SelectChassis((MarchChassis)(((int)Chassis + 1) % 4));

        public void SelectChassis(MarchChassis chassis)
        {
            if (chassis != Chassis) Activate(chassis, InConvoy);
        }

        private void Activate(MarchChassis chassis, bool convoy, bool reset = false)
        {
            _active?.Watch?.Clear();
            var id = (chassis, convoy);
            if (reset || !_sessions.TryGetValue(id, out var slot))
            {
                slot = new Session(chassis, convoy);
                _sessions[id] = slot;
            }
            _active = slot;
            _drag = false;
            Notice = null;
            View = MarchView.Exterior;
            Panels();
            Landscape();
            Fit();
            Rebuild();
        }

        private void Landscape()
        {
            Clear(_terrain);
            _terrain = Node(_runtime, "Route");
            _land = new FirstMarchLandscape(_terrain, ActiveRoad, _sky, _bed, _flat);
        }

        private void Panels()
        {
            _panel.Visible = HudVisible && InConvoy;
            _controls.Visible = HudVisible && !InConvoy;
        }

        public bool SelectRoute(ConvoyRoute route)
        {
            if (!InConvoy || HatchLocked) return false;
            var survey = new ConvoySurvey(Scenario.Battery, route);
            if (!survey.Allowed)
            {
                Notice = "deny" + survey.Denial;
                Report();
                return false;
            }
            Notice = null;
            _active.SetRoute(survey);
            Landscape();
            _land.Refit(Scenario.Battery);
            Refresh(true);
            Pose(0, 0, 0);
            return true;
        }

        public void ChangeWatch()
        {
            if (!InConvoy || Alarm) return;
            _active.Watch.ChangeWatch();
            Refresh(true);
        }

        public void ToggleAlarm()
        {
            if (!InConvoy || Overdrive) return;
            _active.Alarm = !_active.Alarm;
            if (_active.Alarm && HatchRequested) ToggleHatch();
            Refresh(true);
        }

        public void Replay()
        {
            if (!InConvoy || HatchLocked) return;
            Paused = false;
            SelectRoute(Survey.Route);
        }

        // Integrate an eased cruise analytically, including both stops. Cut
        // the watch clock at the edges of the gap even on a long frame.
        private void AdvanceConvoy(double seconds)
        {
            const double ramp = 2;
            double v = (double)Survey.Speed;
            double stop = FirstMarchRoad.End / v + ramp;
            double before = _clock;
            bool wasStopped = Stopped;
            double braking = Parking ? _active.Rate * 1.6 : 0;
            double after = before + CruiseSeconds(seconds);
            double idle = seconds - (after-before);
            bool boost = Overdrive;
            bool changed = false;
            if (Survey.Route == ConvoyRoute.Rift)
            {
                double enter = (double)ConvoySurvey.BeginBoost / v + ramp/2;
                double exit = (double)ConvoySurvey.EndBoost / v + ramp/2;
                if (before < enter && after >= enter)
                {
                    _active.Watch.Tick((float)(enter-before));
                    _active.Watch.BeginLayout(Scenario, true);
                    before = enter;
                    changed = true;
                }
                if (before <= exit && after > exit)
                {
                    _active.Watch.Tick((float)(exit-before));
                    _active.Watch.BeginLayout(Scenario, _active.Alarm || !Status.HasPower);
                    before = exit;
                    changed = true;
                }
            }
            changed |= _active.Watch.Tick((float)Math.Max(0, after-before+idle));
            _clock = after;
            double t = Math.Min(after, stop);
            double remain = stop-t;
            float position = (float)(t < ramp ? v*t*t/(2*ramp) : remain < ramp ?
                FirstMarchRoad.End - v*remain*remain/(2*ramp) : v*(t-ramp/2));
            float speed = (float)(_active.Rate*v*Math.Min(1,Math.Min(t,remain)/ramp));
            bool arrived = Playing && after >= stop;
            Playing = after < stop;
            if (arrived) _active.Park = false;
            double standing = arrived ? after-stop : seconds-braking;
            Pose(position, speed, (float)seconds, (float)Math.Max(0, standing));
            if (changed || boost != Overdrive) Refresh(true);
            else if (arrived || wasStopped != Stopped) Report();
        }
    }
}
