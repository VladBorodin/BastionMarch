using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    public enum ScoutOrder { Keep, Send, Recall }
    public enum ScoutStatus { Ready, Outbound, Watching, Returning, Lost }

    /// <summary>
    /// Trusted inputs from a completed phase. LaunchX is the battery centre
    /// before movement, X after movement. Fired means an actual loud launch.
    /// </summary>
    public readonly struct RangeIntelInput
    {
        public decimal X { get; }
        public bool Fired { get; }
        public ScoutOrder Order { get; }
        public decimal Destination { get; }
        public bool RadioOffline { get; }
        public bool Engineers => Mission != EngineerMission.Scout;
        public decimal? LaunchX { get; }
        public decimal Sight { get; }
        public EngineerMission Mission { get; }
        public bool PatrolHit { get; }

        public RangeIntelInput(decimal x, bool fired, ScoutOrder order = ScoutOrder.Keep, decimal destination = 0,
            bool radioOffline = false, bool engineers = false, decimal? launchX = null, decimal sight = RangeIntel.Sight,
            EngineerMission mission = EngineerMission.Scout, bool patrolHit = false)
        {
            X = x;
            Fired = fired;
            Order = order;
            Destination = destination;
            RadioOffline = radioOffline;
            Mission = engineers && mission == EngineerMission.Scout ? EngineerMission.BridgeLayer : mission;
            LaunchX = launchX;
            Sight = sight;
            PatrolHit = patrolHit;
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
        public EngineerMission? EnemyMission { get; }
        public bool EnemyDismounted { get; }
        public ScoutStatus Patrol => Squad.Status;
        public decimal? PatrolX => Squad.X;
        public decimal? Destination => Squad.Destination;
        public int ReserveIn => Squad.ReserveIn;
        public bool CanSend => Patrol != ScoutStatus.Lost;
        public bool CanRecall => Patrol == ScoutStatus.Outbound || Patrol == ScoutStatus.Watching;
        public EngineerMission Mission => Squad.Mission;
        public bool Engineers => Mission != EngineerMission.Scout;
        public bool Dismounted => Squad.Dismounted;
        public int BuildWork { get; }
        public int BuildPhases => Mission.RequiredWork();
        public bool BridgeKnown => BridgeWork == RangeIntel.BridgePhases;
        public int BridgeWork { get; }
        public bool WaitingAtGap => Squad.AtBarrier && !BridgeKnown;
        public decimal SightRadius { get; }

        // A report-constrained choice of world X. Free map orders are independent.
        public bool CanAim(decimal x) => x >= MinX && x <= MaxX;

        internal BattleIntelAreaObservation Area => Snapshot.Areas.Count == 0 ? null : Snapshot.Areas[0];
        internal RangePatrol Squad { get; }

        internal RangeIntelView(BattleIntelSnapshot snapshot, int tick, int age,
            RangePatrol squad, RangePatrol? enemy, int bridgeWork = 0, decimal sight = RangeIntel.Sight,
            int buildWork = 0)
        {
            Snapshot = snapshot;
            Tick = tick;
            Age = age;
            Squad = squad;
            EnemyPatrolX = enemy?.X;
            EnemyMission = enemy?.Mission;
            EnemyDismounted = enemy?.Dismounted ?? false;
            BridgeWork = bridgeWork;
            BuildWork = buildWork;
            SightRadius = sight;
        }
    }

    /// <summary>Only a deployed patrol has a point on the strip. Ready is the default value.</summary>
    internal readonly struct RangePatrol
    {
        internal ScoutStatus Status { get; }
        internal decimal? X { get; }
        internal decimal? Destination { get; }
        internal int ReserveIn { get; }
        internal EngineerMission Mission { get; }
        internal bool Dismounted { get; }
        internal bool AtBarrier { get; }
        internal int Work { get; }
        internal int Sections => Mission.RequiredWork() == 0 ? 0 : Work * RangeIntel.BridgePhases / Mission.RequiredWork();
        internal bool UsedBridge { get; }

        private RangePatrol(ScoutStatus status, decimal? x = null, decimal? destination = null, int reserveIn = 0,
            EngineerMission mission = EngineerMission.Scout, bool atBarrier = false, int work = 0,
            bool usedBridge = false, bool dismounted = false)
        {
            Status = status;
            X = x;
            Destination = destination;
            ReserveIn = reserveIn;
            Mission = mission;
            Dismounted = dismounted;
            AtBarrier = atBarrier;
            Work = work;
            UsedBridge = usedBridge;
        }

        internal RangePatrol Advance(RangeIntelInput own, IReadOnlyList<decimal> blasts, bool crossing, bool bridge)
        {
            if (Status == ScoutStatus.Lost)
                return ReserveIn > 1 ? new RangePatrol(ScoutStatus.Lost, reserveIn: ReserveIn - 1) : default;
            if (Status == ScoutStatus.Ready && own.Order != ScoutOrder.Send)
                return default;

            // Direct fire was resolved against this deployed patrol's starting
            // point. It cannot strike a new sortie or the unit standing beside it.
            if (own.PatrolHit && X.HasValue)
                return new RangePatrol(ScoutStatus.Lost, reserveIn: RangeIntel.ReserveDelay);

            bool returning = own.Order == ScoutOrder.Recall ||
                             own.Order == ScoutOrder.Keep && Status == ScoutStatus.Returning;
            decimal goal = returning ? own.X : own.Order == ScoutOrder.Send ? own.Destination : Destination.Value;
            // Equipment is chosen at departure only. The home position can change
            // during a sortie, so returning always tracks the end-of-phase battery.
            var mission = X.HasValue ? Mission : crossing ? own.Mission : EngineerMission.Scout;
            decimal from = X ?? own.LaunchX ?? own.X;
            decimal limit = goal;
            if (crossing && !bridge)
            {
                if (from <= RangeIntel.StopWest) limit = Math.Min(goal, RangeIntel.StopWest);
                if (from >= RangeIntel.StopEast) limit = Math.Max(goal, RangeIntel.StopEast);
            }
            // A carrier dismounts only after reaching a blocked bank. Returning
            // to the vehicle consumes a whole stationary phase, even on recall.
            bool dismounted = mission == EngineerMission.Carrier && from == limit && goal != limit;
            bool boarding = Dismounted && !dismounted;
            decimal speed = boarding ? 0 : mission.Speed();
            decimal x = from + Math.Clamp(limit - from, -speed, speed);

            // Both sides use the same end-of-movement blasts, including friendly fire.
            if (blasts != null)
                for (int i = 0; i < blasts.Count; i++)
                    if (blasts[i] >= x - RangeIntel.BlastRadius && blasts[i] <= x + RangeIntel.BlastRadius)
                        return new RangePatrol(ScoutStatus.Lost, reserveIn: RangeIntel.ReserveDelay);

            if (returning && x == goal) return default;

            // Arrival is a movement phase. Only a surviving, stationary team
            // can extend its own span. Abandoning the bank retracts it.
            bool blocked = x == limit && goal != limit;
            bool ready = mission == EngineerMission.Carrier ? Dismounted : mission != EngineerMission.Scout;
            int work = blocked && ready && from == x ? Work + 1 : 0;
            bool used = UsedBridge || bridge &&
                Math.Min(from, x) <= RangeIntel.StopEast && Math.Max(from, x) >= RangeIntel.StopWest;
            var status = returning ? ScoutStatus.Returning :
                x == limit ? ScoutStatus.Watching : ScoutStatus.Outbound;
            return new RangePatrol(status, x, goal, mission: mission, atBarrier: blocked,
                work: work, usedBridge: used, dismounted: dismounted);
        }
    }
}
