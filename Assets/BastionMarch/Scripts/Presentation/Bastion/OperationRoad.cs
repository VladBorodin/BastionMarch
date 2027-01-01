using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // One survey for the mesh, suspension datum and individual contacts.
    // Time here is only the optional presentation of an already paid trip.
    internal sealed class OperationRoad
    {
        private const float Period = FirstMarchRoad.End + 192;
        private const int Density = FirstMarchRoad.SamplesPerUnit;
        private readonly float[] _profile = new float[(int)Period * Density + 1];
        private readonly OperationHull _hull;
        private readonly float _half, _pace, _stroke, _minimum;
        private readonly int _samples;
        private readonly float _slopeGain, _lever;
        private float _time, _speed, _settle, _deck, _sin, _cos, _sampleX;
        private bool _exitClear;
        private double _distance;
        internal FirstMarchRoad Survey { get; }
        internal float Distance => (float)_distance;
        internal float X => 68 + Mathf.Repeat(Distance, Period);
        internal float Rise { get; private set; }
        internal bool Parking { get; private set; }
        internal bool Parked => Parking && _settle >= 1;
        internal bool Boost { get; private set; }
        internal OpLift Hatch { get; }
        internal float HatchAxis { get; }
        internal bool HatchRequested { get; private set; }
        internal float HatchExtension { get; private set; }
        internal bool HatchLocked => HatchRequested || HatchExtension > 0;
        internal bool CanDeploy => Parked && !Boost && !HatchLocked && _exitClear && Hatch?.Operable == true;
        internal System.Func<float, float> Ground { get; }

        internal OperationRoad(OperationHull hull, ConvoyRoute route)
        {
            _hull = hull;
            _half = (float)hull.Width * .5f;
            Ground = LocalGround;
            // A single exit for the inspection. Prefer a working shaft near
            // the centreline. A legacy one-deck hoist has no lower hatch.
            foreach (var lift in hull.Lifts)
            {
                if (!lift.Operable || lift.Deck != 0 || lift.Stage != OpLiftStage.Idle) continue;
                float x = (float)hull.Rooms[lift.Stops[0]].Center.X;
                if (Hatch != null && Mathf.Abs(x - _half) >= Mathf.Abs(HatchAxis - _half)) continue;
                Hatch = lift;
                HatchAxis = x;
            }
            Survey = new FirstMarchRoad(hull.Chassis, route);
            for (int i = 0; i < _profile.Length; i++)
                _profile[i] = (float)Survey.Height((decimal)i / Density - 96);
            _pace = (float)(hull.Tactical ? hull.TravelSpeed(route) / 3.6 :
                .45 * (double)ConvoyMobility.Speed(hull.Chassis, route));
            float scale = 2 / (float)ConvoyMobility.Clearance(hull.Chassis);
            _stroke = (float)MarchSuspension.Stroke(hull.Chassis) * scale;
            _minimum = (float)MarchSuspension.Minimum(hull.Chassis) * scale;
            _slopeGain = hull.Frame switch
            {
                OpFrame.Walker => .70f,
                OpFrame.Gravity => .52f,
                _ => 1
            };
            // Uniform spacing over the full support footprint. A short bump
            // mainly deflects one axle, a grade loads the entire carriage.
            _samples = Mathf.CeilToInt(2 * _half);
            for (int i = 0; i < _samples; i++)
            {
                float dx = Offset(i);
                _lever += dx * dx;
            }
            _speed = 1;
        }

        private float Offset(int i) => (i + .5f - .5f * _samples) * (2 * _half / _samples);

        internal float Height(float x)
        {
            float s = Mathf.Repeat(x + 96, Period) * Density;
            int k = Mathf.Min((int)s, _profile.Length - 2);
            return Mathf.LerpUnclamped(_profile[k], _profile[k + 1], s - k);
        }

        private bool OverGap(float margin)
        {
            if (Survey.Route != ConvoyRoute.Rift) return false;
            float centre = Mathf.Repeat(X + 96, Period) - 96;
            return centre + _half + margin >= (float)ConvoyMobility.GapStart &&
                centre - _half - margin <= (float)(ConvoyMobility.GapStart + ConvoyMobility.GapWidth);
        }

        internal bool ToggleParking()
        {
            if (HatchLocked) return false;
            if (!Parking && OverGap((float)ConvoyMobility.FieldApproach + _pace)) return false;
            Parking = !Parking;
            return true;
        }

        internal bool ToggleHatch()
        {
            if (!HatchRequested && !CanDeploy) return false;
            HatchRequested = !HatchRequested;
            return true;
        }

        internal OpPose Sample(float elapsed)
        {
            float dt = Mathf.Max(0, elapsed - _time);
            _time = elapsed;
            HatchExtension = ConvoyHatch.Advance(HatchExtension, HatchRequested, dt);
            // Integrate the linear brake/launch ramp analytically. A skipped
            // render frame cannot extend braking distance or lower a moving hull.
            if (!Parking && _settle > 0)
            {
                float lift = Mathf.Min(dt, _settle * .72f);
                _settle = Mathf.Max(0, _settle - lift / .72f);
                dt -= lift;
            }
            float target = Parking ? 0 : 1;
            float ramp = Mathf.Min(dt, Mathf.Abs(_speed - target));
            float start = _speed;
            _speed = Mathf.MoveTowards(start, target, ramp);
            _distance += _pace * ((start + _speed) * ramp * .5 + _speed * (dt - ramp));
            if (Parking && _speed == 0) _settle = Mathf.Min(1, _settle + (dt - ramp) / 1.24f);
            return Fit();
        }

        private OpPose Fit()
        {
            float x = _sampleX = X, sum = 0, slope = 0;
            for (int i = 0; i < _samples; i++)
            {
                float dx = Offset(i);
                float y = Height(x + dx);
                sum += y;
                slope += y * dx;
            }
            slope *= _slopeGain / _lever;
            float rise = sum / _samples;
            float top = 0;
            for (int i = 0; i < _samples; i++)
            {
                float dx = Offset(i);
                top = Mathf.Max(top, Height(x + dx) - rise - dx * slope);
            }
            Rise = rise;
            Boost = OverGap((float)ConvoyMobility.FieldApproach);
            float angle = Mathf.Atan(slope);
            _sin = Mathf.Sin(angle);
            _cos = Mathf.Cos(angle);
            _deck = Rise + 2;
            float travel = Hatch != null && _settle > 0
                ? ConvoyHatch.LimitStroke(_stroke, ConvoyHatch.Opening(HatchAxis, Ground)) : _stroke;
            float nominal = 2 - Mathf.SmoothStep(0, travel, _settle);
            _deck = Rise + Mathf.Max(nominal, _minimum + top + .02f);
            _exitClear = Hatch != null && Parked && !Boost &&
                ConvoyHatch.Opening(HatchAxis, Ground) >= (float)MarchSuspension.HatchClearance;
            return new OpPose(_hull, x, false, _deck, angle * Mathf.Rad2Deg);
        }

        // Invert the hull's rigid transform once in hull metres for every
        // contact, including the ramp pads. Train scaling belongs to the bogie.
        private float LocalGround(float at)
        {
            float dx = at - _half;
            float y = (-_deck - dx * _sin) / _cos;
            float x = _sampleX + dx * _cos;
            for (int i = 0; i < 3; i++)
                y = (Height(x - y * _sin) - _deck - dx * _sin) / _cos;
            return y;
        }
    }
}
