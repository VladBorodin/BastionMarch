using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Two independent observers on the flat, single-plane battery range.
    /// The caller owns the phase clock and supplies completed movement and loud launches.
    /// Orders and AI choices use the preceding RangeIntelView for their own side only.
    /// </summary>
    public sealed class RangeIntel
    {
        public const decimal PatrolSpeed = 95m;
        public const decimal Sight = 130m;
        public const decimal BlastRadius = 18m;
        public const int ReserveDelay = 4;
        internal const decimal HalfHull = 24m;
        private const decimal HullBase = 2.16m;
        private const decimal HullHeight = 8m;
        private const decimal Sector = 240m;
        private const decimal Growth = 10m;
        private const int RecentTicks = 6;
        private readonly decimal _min, _max;
        private readonly Guid _westId, _eastId;
        public RangeIntelView West { get; private set; }
        public RangeIntelView East { get; private set; }

        public RangeIntel(decimal minX, decimal maxX, decimal westX, decimal eastX,
            Guid? westId = null, Guid? eastId = null)
        {
            if (maxX <= minX || maxX - minX < 4m * HalfHull)
                throw new ArgumentOutOfRangeException(nameof(maxX));
            _min = minX;
            _max = maxX;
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
            IReadOnlyList<decimal> blasts = null, int turn = 1, int? phase = null)
        {
            int number = phase ?? tick;
            if (!Next(tick, turn, number) || !OnStrip(west.X, east.X) || !Valid(west) || !Valid(east))
                return false;

            // Both movements and losses precede either observation. Publish together.
            RangePatrol a = West.Squad.Advance(west, blasts);
            RangePatrol b = East.Squad.Advance(east, blasts);
            var westView = Observe(true, West, west, a, east, b, tick, turn, number);
            var eastView = Observe(false, East, east, b, west, a, tick, turn, number);
            West = westView;
            East = eastView;
            return true;
        }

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
            east >= _min + HalfHull && east <= _max - HalfHull && east - west >= 2m * HalfHull;

        private bool Valid(RangeIntelInput input) =>
            input.Order == ScoutOrder.Keep || input.Order == ScoutOrder.Recall ||
            input.Order == ScoutOrder.Send && input.Destination >= _min && input.Destination <= _max;

        private RangeIntelView Observe(bool west, RangeIntelView previous, RangeIntelInput home, RangePatrol own,
            RangeIntelInput enemy, RangePatrol other, int tick, int turn, int phase)
        {
            bool Visible(decimal x) => Math.Abs(home.X - x) <= Sight ||
                !home.RadioOffline && own.X.HasValue && Math.Abs(own.X.Value - x) <= Sight;

            decimal? enemyScout = other.X.HasValue && Visible(other.X.Value) ? other.X : null;
            var contacts = Array.Empty<BattleIntelContact>();
            var areas = Array.Empty<BattleIntelAreaObservation>();
            var events = Array.Empty<BattleIntelCombatEventObservation>();
            int age = 0;
            BattleBounds sound = default;
            if (enemy.Fired)
            {
                bool recent = previous.MinX.HasValue && previous.Age < RecentTicks;
                sound = Measure(west, enemy.X, recent ? Sector / 2m : Sector);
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
                var expanded = Bounds(Math.Max(_min, previous.MinX.Value - Growth),
                    Math.Min(_max, previous.MaxX.Value + Growth));
                var last = previous.Area;
                areas = new[] { new BattleIntelAreaObservation(ReportId(west, 2), expanded,
                    last?.ObservedTurnNumber ?? previous.Snapshot.TurnNumber,
                    last?.ObservedActionPhase ?? previous.Snapshot.ActionPhase,
                    last?.Source ?? BattleIntelAreaSource.Visual) };
                age = previous.Age + 1;
            }

            var snapshot = new BattleIntelSnapshot(previous.Snapshot.ObserverSideId, turn, phase,
                contacts, areas, Array.Empty<BattleIntelThreatObservation>(), events);
            return new RangeIntelView(snapshot, tick, age, own, enemyScout);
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
