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
        private float _time, _speed, _settle;
        private double _distance;
        internal FirstMarchRoad Survey { get; }
        internal float Distance => (float)_distance;
        internal float X => 68 + Mathf.Repeat(Distance, Period);
        internal float Rise { get; private set; }
        internal bool Parking { get; private set; }
        internal bool Parked => Parking && _settle >= 1;
        internal bool Boost { get; private set; }

        internal OperationRoad(OperationHull hull, ConvoyRoute route)
        {
            _hull = hull;
            _half = (float)hull.Width * .5f;
            Survey = new FirstMarchRoad(hull.Chassis, route);
            for (int i = 0; i < _profile.Length; i++)
                _profile[i] = (float)Survey.Height((decimal)i / Density - 96);
            _pace = .45f * (float)ConvoyMobility.Speed(hull.Chassis, route);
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
            if (!Parking && OverGap((float)ConvoyMobility.FieldApproach + _pace)) return false;
            Parking = !Parking;
            return true;
        }

        internal OpPose Sample(float elapsed)
        {
            float dt = Mathf.Max(0, elapsed - _time);
            _time = elapsed;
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
            float x = X, sum = 0, slope = 0;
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
            float nominal = 2 - Mathf.SmoothStep(0, _stroke, _settle);
            float clearance = Mathf.Max(nominal, _minimum + top + .02f);
            return new OpPose(_hull, x, false, Rise + clearance, Mathf.Atan(slope) * Mathf.Rad2Deg);
        }
    }
}
