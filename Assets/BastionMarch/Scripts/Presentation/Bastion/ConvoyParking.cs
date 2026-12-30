using System;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    public sealed partial class BastionMarchDemo
    {
        private ConvoyHatch _hatch;
        private FirstMarchRoad _surveyedRoad;
        private float _surveyedAt, _opening, _stroke;
        public float LoweredBy { get; private set; }
        public bool Stopped => InConvoy ? !Playing || Parking && _active.Rate == 0 :
            !Playing && Scenario.Speed == 0;
        public bool Parking => InConvoy && _active.Park;
        public bool Parked => Stopped && _active.Settle >= 1 && !Overdrive;
        public bool HatchRequested => _active.Open;
        public float HatchExtension => _active.Ramp;
        public bool HatchLocked => HatchRequested || HatchExtension > 0;
        public bool CanDeploy =>
            _hatch != null && Parked && !_active.Open && !Paused && !Alarm && Status.HasPower &&
            !Scenario.Crew.Alert && !Scenario.Crew.IsFailed(Scenario.Battery.Shaft) && _active.HatchRoom;
        public bool CanPark => InConvoy && Playing && !Overdrive && !HatchLocked &&
            (Parking || Survey.Route != ConvoyRoute.Rift || Travel < (float)ConvoySurvey.BeginBoost - 4f ||
                Travel > (float)ConvoySurvey.EndBoost);

        public bool ToggleParking()
        {
            if (!CanPark) return false;
            _active.Park = !_active.Park;
            Notice = null;
            Paused = false;
            Report();
            return true;
        }

        public bool ToggleHatch()
        {
            if (!HatchRequested && !CanDeploy) return false;
            _active.Open = !_active.Open;
            Paused = false;
            if (_active.Open)
            {
                SetView(MarchView.Exterior);
                float clearance = Mathf.Max(-LocalHeight(20.6f), -LocalHeight(23.14f));
                float framing = Mathf.Max(11.9f, 31.4f / Mathf.Max(.1f, _camera.aspect));
                SetCamera(new Vector2(22, .12f-clearance*.5f), Mathf.Min(6.25f, framing / (.5f*clearance+1)));
            }
            else Fit();
            Report();
            return true;
        }

        private void UpdateSuspension(MarchPose pose, float dt)
        {
            bool eligible = Stopped && !Overdrive;
            float target = eligible ? 1 : 0;
            float settle = _active.Settle = Mathf.MoveTowards(_active.Settle, target, dt / (eligible ? 1.24f : .72f));
            if (settle == 0)
            {
                LoweredBy = 0;
                _active.HatchRoom = false;
                return;
            }

            // Survey at nominal ride height. Check between contact points as
            // well (especially the outer edges of the gravity emitters).
            if (_surveyedRoad != ActiveRoad || _surveyedAt != _active.Position)
            {
                _surveyedRoad = ActiveRoad;
                _surveyedAt = _active.Position;
                float free = float.MaxValue;
                _opening = float.MaxValue;
                for (int i=0;i<=48*FirstMarchRoad.SamplesPerUnit;i++)
                {
                    float x = i / (float)FirstMarchRoad.SamplesPerUnit;
                    float gap = -LocalHeight(x);
                    free = Mathf.Min(free, gap);
                    if (x >= 20.25f && x <= 24) _opening = Mathf.Min(_opening, gap);
                }
                float stroke = (float)MarchSuspension.Drop(Chassis, pose, (decimal)_surveyedAt, ActiveRoad.Route);
                stroke = Mathf.Min(stroke, free - (float)MarchSuspension.Minimum(Chassis) - .02f);
                _stroke = Mathf.Max(0, Mathf.Min(stroke, _opening - (float)MarchSuspension.HatchClearance - .02f));
            }
            LoweredBy = _stroke*Mathf.SmoothStep(0, 1, settle);
            _deck -= LoweredBy;
            _active.HatchRoom = _opening - LoweredBy >= (float)MarchSuspension.HatchClearance;
        }

        // Integrate an independent playback rate. Stopping for inspection
        // does not change the route budget, schedule a turn or freeze the watch.
        private double CruiseSeconds(double seconds)
        {
            double from = _active.Rate;
            double target = Parking ? 0 : 1;
            double ramp = Math.Min(seconds, Math.Abs(target-from)*1.6);
            _active.Rate = ramp >= Math.Abs(target-from)*1.6 ? target :
                from + Math.Sign(target-from)*ramp/1.6;
            return (from+_active.Rate)*ramp/2 + target*(seconds-ramp);
        }
    }
}
