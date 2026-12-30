using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    public enum ScoutOrder { Keep, Send, Recall }
    public enum ScoutStatus { Ready, Outbound, Watching, Returning, Lost }

    /// <summary>Trusted inputs from a completed phase. Fired means an actual loud launch.</summary>
    public readonly struct RangeIntelInput
    {
        public decimal X { get; }
        public bool Fired { get; }
        public ScoutOrder Order { get; }
        public decimal Destination { get; }
        public bool RadioOffline { get; }

        public RangeIntelInput(decimal x, bool fired, ScoutOrder order = ScoutOrder.Keep, decimal destination = 0,
            bool radioOffline = false)
        {
            X = x;
            Fired = fired;
            Order = order;
            Destination = destination;
            RadioOffline = radioOffline;
        }
    }

    /// <summary>
    /// The complete disclosure for one observer on the battery range.
    /// No link to the other view, sensor inputs or authoritative battle state.
    /// </summary>
    public sealed class RangeIntelView
    {
        public BattleIntelSnapshot Snapshot { get; }
        public int Tick { get; }
        public int Age { get; }
        public bool Visual => Snapshot.Contacts.Count != 0;
        public bool Heard => Snapshot.CombatEvents.Count != 0;
        public decimal? IdentifiedX => Visual ? Snapshot.Contacts[0].ObservedPosition.X : (decimal?)null;
        public decimal? MinX => Visual ? IdentifiedX - RangeIntel.HalfHull : Area?.Bounds.Min.X;
        public decimal? MaxX => Visual ? IdentifiedX + RangeIntel.HalfHull : Area?.Bounds.Max.X;
        public decimal? EnemyPatrolX { get; }
        public ScoutStatus Patrol => Squad.Status;
        public decimal? PatrolX => Squad.X;
        public decimal? Destination => Squad.Destination;
        public int ReserveIn => Squad.ReserveIn;
        public bool CanSend => Patrol != ScoutStatus.Lost;
        public bool CanRecall => Patrol == ScoutStatus.Outbound || Patrol == ScoutStatus.Watching;

        // A report-constrained choice of world X. Free map orders are independent.
        public bool CanAim(decimal x) => x >= MinX && x <= MaxX;

        internal BattleIntelAreaObservation Area => Snapshot.Areas.Count == 0 ? null : Snapshot.Areas[0];
        internal RangePatrol Squad { get; }

        internal RangeIntelView(BattleIntelSnapshot snapshot, int tick, int age,
            RangePatrol squad, decimal? enemyPatrolX)
        {
            Snapshot = snapshot;
            Tick = tick;
            Age = age;
            Squad = squad;
            EnemyPatrolX = enemyPatrolX;
        }
    }

    /// <summary>Only a deployed patrol has a point on the strip. Ready is the default value.</summary>
    internal readonly struct RangePatrol
    {
        internal ScoutStatus Status { get; }
        internal decimal? X { get; }
        internal decimal? Destination { get; }
        internal int ReserveIn { get; }

        private RangePatrol(ScoutStatus status, decimal? x = null, decimal? destination = null, int reserveIn = 0)
        {
            Status = status;
            X = x;
            Destination = destination;
            ReserveIn = reserveIn;
        }

        internal RangePatrol Advance(RangeIntelInput own, IReadOnlyList<decimal> blasts)
        {
            if (Status == ScoutStatus.Lost)
                return ReserveIn > 1 ? new RangePatrol(ScoutStatus.Lost, reserveIn: ReserveIn - 1) : default;
            if (Status == ScoutStatus.Ready && own.Order != ScoutOrder.Send)
                return default;

            bool returning = own.Order == ScoutOrder.Recall ||
                             own.Order == ScoutOrder.Keep && Status == ScoutStatus.Returning;
            decimal goal = returning ? own.X : own.Order == ScoutOrder.Send ? own.Destination : Destination.Value;
            decimal x = X ?? own.X;
            x += Math.Max(-RangeIntel.PatrolSpeed, Math.Min(RangeIntel.PatrolSpeed, goal - x));

            // Both sides use the same end-of-movement blasts, including friendly fire.
            if (blasts != null)
                for (int i = 0; i < blasts.Count; i++)
                    if (blasts[i] >= x - RangeIntel.BlastRadius && blasts[i] <= x + RangeIntel.BlastRadius)
                        return new RangePatrol(ScoutStatus.Lost, reserveIn: RangeIntel.ReserveDelay);

            if (returning)
                return x == goal ? default : new RangePatrol(ScoutStatus.Returning, x, goal);
            return new RangePatrol(x == goal ? ScoutStatus.Watching : ScoutStatus.Outbound, x, goal);
        }
    }
}
