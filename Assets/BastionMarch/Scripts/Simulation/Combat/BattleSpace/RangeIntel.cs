using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Two independent observers on the flat, single-plane battery range.
    /// The caller owns the phase clock and supplies completed movement and loud launches.
    /// Orders and AI choices use the preceding RangeIntelView for their own side only.
    /// </summary>
    public sealed partial class RangeIntel
    {
        public const decimal PatrolSpeed = 95m;
        public const decimal Sight = 130m;
        public const decimal BlastRadius = 18m;
        public const int ReserveDelay = 4;
        public const decimal GapWest = 1786m;
        public const decimal GapEast = 1814m;
        public const decimal StopWest = GapWest - 3m;
        public const decimal StopEast = GapEast + 3m;
        public const int BridgePhases = 3;
        internal const decimal HalfHull = 24m;
        private const decimal HullBase = 2.16m;
        private const decimal HullHeight = 8m;
        private const int RecentTicks = 6;
        private readonly decimal _min, _max;
        private readonly Guid _westId, _eastId;
        private readonly bool _crossing;
        private readonly bool _field;
        private decimal WestBank => _field ? OpField.GapWest : GapWest;
        private decimal EastBank => _field ? OpField.GapEast : GapEast;
        private bool _bridge;
        private PatrolOptics _westSight, _eastSight;
        public RangeIntelView West { get; private set; }
        public RangeIntelView East { get; private set; }

        public RangeIntel(decimal minX, decimal maxX, decimal westX, decimal eastX,
            Guid? westId = null, Guid? eastId = null, bool crossing = false)
        {
            if (maxX <= minX || maxX - minX < 4m * HalfHull)
                throw new ArgumentOutOfRangeException(nameof(maxX));
            _min = minX;
            _max = maxX;
            _crossing = crossing;
            _field = crossing && minX == 0 && maxX == OpField.Length;
            if (!OnStrip(westX, eastX))
                throw new ArgumentException("Both batteries must fit without overlapping on the strip.");
            _westId = westId ?? ReportId(true, 1);
            _eastId = eastId ?? ReportId(false, 1);
            if (_westId == Guid.Empty || _eastId == Guid.Empty || _westId == _eastId)
                throw new ArgumentException("Two distinct participant ids are required.");

            West = Empty(true);
            East = Empty(false);
        }

        public bool Advance(int tick, RangeIntelInput west, RangeIntelInput east,
            IReadOnlyList<decimal> blasts = null, int turn = 1, int? phase = null,
            Func<bool, decimal, decimal, int> incomingDamage = null)
        {
            int number = phase ?? tick;
            if (!Next(tick, turn, number) || west.FieldOps != east.FieldOps || !OnStrip(west.X, east.X) ||
                !OnStrip(west.LaunchX ?? west.X, east.LaunchX ?? east.X) || !Valid(west) || !Valid(east))
                return false;

            var westSmoke = _field ? new OpSmoke(West, west) : default;
            var eastSmoke = _field ? new OpSmoke(East, east) : default;
            // Both parties react to their own preceding line of sight. A new
            // smoke curtain can block the shot before either side moves.
            int westBurst = West.Squad.Burst(west, East.Squad, _westSight, westSmoke, eastSmoke);
            int eastBurst = East.Squad.Burst(east, West.Squad, _eastSight, eastSmoke, westSmoke);
            // Both advance on the same road. A surviving team finishing the bridge
            // changes the next movement phase for both sides, never this one.
            RangePatrol a = West.Squad.Advance(west, blasts, _crossing, _bridge, _field,
                true, westBurst > 0, eastBurst, incomingDamage, out var westLoss);
            RangePatrol b = East.Squad.Advance(east, blasts, _crossing, _bridge, _field,
                false, eastBurst > 0, westBurst, incomingDamage, out var eastLoss);
            bool bridge = _bridge || a.Sections == BridgePhases || b.Sections == BridgePhases;
            _westSight = new PatrolOptics(west, a, westSmoke, eastSmoke);
            _eastSight = new PatrolOptics(east, b, eastSmoke, westSmoke);
            var westView = Observe(true, West, west, a, east, b, tick, turn, number, bridge, westSmoke, _westSight, eastLoss);
            var eastView = Observe(false, East, east, b, west, a, tick, turn, number, bridge, eastSmoke, _eastSight, westLoss);
            _bridge = bridge;
            West = westView;
            East = eastView;
            return true;
        }

        internal bool SeesSmall(bool west, decimal x) =>
            (west ? _westSight : _eastSight).Sees(x, true, false);

        private bool Next(int tick, int turn, int phase)
        {
            if (tick < 1 || turn < 1 || phase < 1 || tick - 1 != West.Tick)
                return false;
            if (tick == 1)
                return turn == 1 && phase == 1;
            var previous = West.Snapshot;
            return (turn == previous.TurnNumber && phase - 1 == previous.ActionPhase) ||
                   (turn - 1 == previous.TurnNumber && phase == 1);
        }

        private bool OnStrip(decimal west, decimal east) =>
            west >= _min + HalfHull && west <= _max - HalfHull &&
            east >= _min + HalfHull && east <= _max - HalfHull && east - west >= 2m * HalfHull &&
            (!_crossing || west <= WestBank - HalfHull && east >= EastBank + HalfHull);

        private bool Valid(RangeIntelInput input) =>
            (!input.FieldOps || _field && FieldPositions(input)) &&
            (!_field || input.Sight <= OpField.Length && input.PatrolDamage >= 0 && input.PatrolDamage <= 100 &&
             input.HullWidth > 0 && input.HullWidth <= 250 && input.HullHeight > 0 && input.HullHeight <= 100 &&
             (input.Signal & ~(OpSignal.Motion | OpSignal.Light | OpSignal.Artillery | OpSignal.Energy | OpSignal.Flyover)) == 0) &&
            input.Mission >= EngineerMission.Scout && input.Mission <= EngineerMission.Carrier &&
            (_crossing || input.Mission <= EngineerMission.BridgeLayer) &&
            input.Sight >= 0 && (input.Order == ScoutOrder.Keep || input.Order == ScoutOrder.Recall ||
            input.Order == ScoutOrder.Send && input.Destination >= _min && input.Destination <= _max);

        private bool FieldPositions(RangeIntelInput input)
        {
            if (input.Gate < _min || input.Gate > _max) return false;
            for (int i = 0; i < input.FieldObservers.Count; i++)
                if (input.FieldObservers[i] < _min || input.FieldObservers[i] > _max) return false;
            return true;
        }

        private RangeIntelView Observe(bool west, RangeIntelView previous, RangeIntelInput home, RangePatrol own,
            RangeIntelInput enemy, RangePatrol other, int tick, int turn, int phase, bool bridge,
            OpSmoke smoke, PatrolOptics optics, decimal? loss)
        {
            bool online = !home.RadioOffline && own.Damage < 75;
            bool Visible(decimal x, bool scout = false, bool foot = false)
            {
                if (!_field) return home.Sight > 0 && (Math.Abs(home.X - x) <= home.Sight ||
                    !home.RadioOffline && own.X.HasValue && Math.Abs(own.X.Value - x) <= home.Sight);
                return optics.Sees(x, scout, foot);
            }

            bool enemyScout = other.X.HasValue && Visible(other.X.Value, true, other.Mission == EngineerMission.Foot);
            bool ownReport = (_field ? online : !home.RadioOffline) ||
                own.X.HasValue && Visible(own.X.Value, true, own.Mission == EngineerMission.Foot);
            int bridgeWork = 0;
            if (bridge)
            {
                bool report = (_field ? online : !home.RadioOffline) && (own.UsedBridge || own.AtBarrier);
                bool debrief = own.Status == ScoutStatus.Ready &&
                    (previous.Squad.UsedBridge || previous.Squad.Sections == BridgePhases);
                if (previous.BridgeKnown || report || debrief || Visible((WestBank + EastBank) / 2m))
                    bridgeWork = BridgePhases;
            }
            else if (_crossing)
            {
                // Incomplete spans belong to their teams. Concurrent work
                // never stacks or discloses an unobserved builder.
                if (ownReport) bridgeWork = own.Sections;
                if (enemyScout) bridgeWork = Math.Max(bridgeWork, other.Sections);
            }
            if (_field)
                return ObserveField(west, previous, home, own, enemy, enemyScout ? other : null,
                    tick, turn, phase, bridgeWork, smoke, online, ownReport, Visible(enemy.X),
                    loss.HasValue && Visible(loss.Value, true,
                        (west ? East : West).Squad.Mission == EngineerMission.Foot));

            var contacts = Array.Empty<BattleIntelContact>();
            var areas = Array.Empty<BattleIntelAreaObservation>();
            var events = Array.Empty<BattleIntelCombatEventObservation>();
            int age = 0;
            BattleBounds sound = default;
            if (enemy.Fired)
            {
                bool recent = previous.MinX.HasValue && previous.Age < RecentTicks;
                decimal sector = _crossing ? 360m : 240m;
                sound = Measure(west, enemy.LaunchX ?? enemy.X, recent ? sector / 2m : sector);
                events = new[] { new BattleIntelCombatEventObservation(ReportId(west, 3, tick),
                    BattleIntelCombatEventKind.LaunchObserved, BattleIntelCombatLocation.InArea(sound),
                    turn, phase, BattleIntelCombatSource.Acoustic, turn, phase) };
            }

            if (Visible(enemy.X))
            {
                var outline = new BattleGeometry(2m * HalfHull, HullHeight, west ? BattleFacing.Left : BattleFacing.Right);
                contacts = new[] { new BattleIntelContact(west ? _eastId : _westId,
                    new BattlePosition(enemy.X, HullBase), turn, phase, outline) };
            }
            else if (enemy.Fired)
            {
                areas = new[] { new BattleIntelAreaObservation(ReportId(west, 2), sound,
                    turn, phase, BattleIntelAreaSource.Acoustic) };
            }
            else if (previous.MinX.HasValue)
            {
                // Memory grows from the old report only. Never recenter on the hidden battery.
                decimal growth = _crossing ? 12m : 10m;
                var expanded = Bounds(Math.Max(_min, previous.MinX.Value - growth),
                    Math.Min(_max, previous.MaxX.Value + growth));
                var last = previous.Area;
                areas = new[] { new BattleIntelAreaObservation(ReportId(west, 2), expanded,
                    last?.ObservedTurnNumber ?? previous.Snapshot.TurnNumber,
                    last?.ObservedActionPhase ?? previous.Snapshot.ActionPhase,
                    last?.Source ?? BattleIntelAreaSource.Visual) };
                age = previous.Age + 1;
            }

            var snapshot = new BattleIntelSnapshot(previous.Snapshot.ObserverSideId, turn, phase,
                contacts, areas, Array.Empty<BattleIntelThreatObservation>(), events);
            return new RangeIntelView(snapshot, tick, age, own, enemyScout ? other : null,
                bridgeWork, home.Sight, ownReport ? own.Work : 0);
        }

        // Align bins to the far edge, mirrored for each observer. Even at an edge
        // disclose a whole bin, never a clipped interval centered on the true X.
        private BattleBounds Measure(bool west, decimal x, decimal width)
        {
            width = Math.Min(width, _max - _min);
            decimal distance = west ? _max - x : x - _min;
            decimal start = Math.Min(Math.Floor(distance / width) * width, _max - _min - width);
            return west ? Bounds(_max - start - width, _max - start) : Bounds(_min + start, _min + start + width);
        }

        private static BattleBounds Bounds(decimal min, decimal max) =>
            new BattleBounds(new BattlePosition(min, 0), new BattlePosition(max, 12));

        private static RangeIntelView Empty(bool west) =>
            new RangeIntelView(new BattleIntelSnapshot(ReportId(west, 0), 1, 1,
                Array.Empty<BattleIntelContact>()), 0, 0, default, null);

        // Session-local namespaces for observers, default participants, area tracks and events.
        private static Guid ReportId(bool west, short kind, int tick = 0) =>
            new Guid(tick, kind, west ? (short)1 : (short)2, 0x42, 0x4d, 0x52, 0x41, 0x4e, 0x47, 0x45, 0x01);
    }
}
