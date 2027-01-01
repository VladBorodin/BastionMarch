using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    // Frozen at the observation step. A local gunner can see across a broken
    // radio link, but the battery cannot use that sighting to select a target.
    internal readonly struct PatrolOptics
    {
        private readonly decimal _home, _sight, _guard, _large, _small;
        private readonly decimal? _scout;
        private readonly bool _relay, _fieldOps;
        private readonly double _eye;
        private readonly OpSmoke _screen, _smoke;
        private readonly IReadOnlyList<decimal> _posts;

        internal PatrolOptics(RangeIntelInput home, RangePatrol patrol, OpSmoke smoke, OpSmoke screen)
        {
            _home = home.X;
            _sight = home.Sight;
            _fieldOps = home.FieldOps;
            _scout = patrol.Recovering ? null : patrol.X;
            _relay = !home.RadioOffline && patrol.Damage < 75;
            _posts = _fieldOps && !home.RadioOffline ? home.FieldObservers : null;
            _screen = screen;
            _smoke = smoke;
            var sensors = home.Sensors;
            _eye = sensors.Tactical ? OpSensors.Eye(patrol.Mission) : 2;
            _large = sensors.Tactical ? sensors.PatrolSight(patrol.Mission) : OpField.PatrolSight;
            _guard = home.FieldOps ? (sensors.Radar ? 235m : 180m) :
                sensors.Radar ? 315m : OpField.ScoutDetection;
            _small = home.FieldOps ? patrol.Mission switch
            {
                EngineerMission.Scout => sensors.Specialist ? 440m : 380m,
                EngineerMission.Carrier => 320m,
                EngineerMission.BridgeLayer => 290m,
                _ => 270m
            } : sensors.Specialist ? 360m : OpField.ScoutDetection;
        }

        private bool Clear(decimal from, double eye, decimal reach, decimal x, bool small, bool foot)
        {
            if (_fieldOps && foot) reach *= .70m;
            return _sight > 0 && Math.Abs(from - x) <= _sight * reach / RangeIntel.Sight &&
                   !_smoke.Obscures(from, x) && !_screen.Obscures(from, x) &&
                   OpField.ClearSight(from, eye, x, small ? 2 : 8);
        }

        internal bool Local(decimal x, bool small, bool foot) =>
            _scout.HasValue && Clear(_scout.Value, _eye, small ? _small : _large, x, small, foot);

        internal bool Sees(decimal x, bool small, bool foot)
        {
            if (Clear(_home, 8, small ? _guard : OpField.HullSight, x, small, foot) ||
                _relay && Local(x, small, foot)) return true;
            // A gun section can report nearby ground units even if the
            // vehicle relay is disabled. It cannot locate the parent hull.
            if (small && _posts != null)
                for (int i = 0; i < _posts.Count; i++)
                    if (Clear(_posts[i], 1.8, 145m, x, true, foot)) return true;
            return false;
        }
    }

    internal readonly partial struct RangePatrol
    {
        internal int Burst(RangeIntelInput orders, RangePatrol target, PatrolOptics sight,
            OpSmoke smoke, OpSmoke screen)
        {
            if (!orders.FieldOps || !orders.Defend || Reload > 0 || !X.HasValue || !target.X.HasValue ||
                Recovering || target.Recovering || Docking || target.Docking || Damage >= 75)
                return 0;
            decimal from = X.Value, to = target.X.Value;
            bool foot = target.Mission == EngineerMission.Foot;
            if (!sight.Local(to, true, foot) || smoke.Obscures(from, to) || screen.Obscures(from, to))
                return 0;

            var (range, damage) = Mission switch
            {
                EngineerMission.Carrier => (190, 10),
                EngineerMission.Scout => (150, 6),
                EngineerMission.BridgeLayer => (125, 5),
                _ => (100, 4)
            };
            if (Math.Abs(to - from) > range) return 0;
            if (target.Mission == EngineerMission.Carrier) return damage * 2 / 3;
            return foot ? damage * 3 / 2 : damage;
        }

        // The firing phase is included in the interval before the next burst.
        private int NextReload(bool fired) => fired ? Mission switch
        {
            EngineerMission.Carrier => 4,
            EngineerMission.Scout => 5,
            EngineerMission.BridgeLayer => 6,
            _ => 7
        } : Math.Max(0, Reload - 1);

        private decimal Drive(decimal from, decimal limit, EngineerMission mission, int damage, bool bridge)
        {
            decimal remaining = limit - from;
            decimal maximum = mission.Cruise() * (damage >= 25 ? .5m : 1m);
            if (mission == EngineerMission.Foot || remaining == 0)
                return from + Math.Clamp(remaining, -maximum, maximum);

            decimal acceleration = maximum / 5;
            decimal brake = maximum / 3;
            if (Math.Sign(remaining) != Math.Sign(Velocity) && Velocity != 0)
            {
                // A counter-order cannot turn a moving vehicle around in one
                // phase. Its remaining roll is still confined to its bank.
                decimal roll = Math.Max(0, Math.Min(maximum, Math.Abs(Velocity)) - brake);
                if (roll < .0001m) return from;
                decimal end = Math.Clamp(from + Math.Sign(Velocity) * roll, 0, OpField.Length);
                if (!bridge && from <= OpField.GapWest - 3) end = Math.Min(end, OpField.GapWest - 3);
                if (!bridge && from >= OpField.GapEast + 3) end = Math.Max(end, OpField.GapEast + 3);
                return end;
            }

            // Select the largest step that still allows a complete stop.
            // The stopping distance over n phases is n*v - b*n*(n-1)/2.
            decimal step = Math.Min(maximum, Math.Abs(Velocity) + acceleration);
            for (int n = 1; n <= 3; n++)
                step = Math.Min(step, (Math.Abs(remaining) + brake * n * (n - 1) / 2) / n);
            return from + Math.Sign(remaining) * step;
        }
    }
}
