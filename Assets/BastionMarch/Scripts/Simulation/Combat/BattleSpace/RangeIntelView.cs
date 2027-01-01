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
        public OpSignal Signal { get; }
        public bool Scanner { get; }
        public bool Smoke { get; }
        public decimal HullWidth { get; }
        public int PatrolDamage { get; }
        public decimal HullHeight { get; }
        internal OpSensors Sensors { get; }
        internal bool FieldOps { get; }
        internal bool Defend { get; }
        internal decimal? Gate { get; }
        internal bool Open { get; }
        internal IReadOnlyList<decimal> FieldObservers { get; }

        private static decimal[] CopyObservers(decimal[] observers) =>
            observers == null || observers.Length == 0 ? Array.Empty<decimal>() : (decimal[])observers.Clone();

        internal RangeIntelInput(RangeIntelInput movement, OpSensors sensors, bool fieldOps = false,
            bool defend = false, decimal? gate = null, bool open = false, decimal[] observers = null)
        {
            this = movement;
            Sensors = sensors;
            FieldOps = fieldOps;
            Defend = defend;
            Gate = gate;
            Open = open;
            FieldObservers = CopyObservers(observers);
        }

        public RangeIntelInput(decimal x, bool fired, ScoutOrder order = ScoutOrder.Keep, decimal destination = 0,
            bool radioOffline = false, bool engineers = false, decimal? launchX = null, decimal sight = RangeIntel.Sight,
            EngineerMission mission = EngineerMission.Scout, bool patrolHit = false,
            OpSignal signal = OpSignal.None, bool scanner = false, bool smoke = false,
            decimal hullWidth = 48m, int patrolDamage = 0, decimal hullHeight = 8m,
            bool fieldOps = false, bool defend = false, decimal? gate = null, bool open = false,
            decimal[] observers = null)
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
            Signal = signal;
            Scanner = scanner;
            Smoke = smoke;
            HullWidth = hullWidth;
            HullHeight = hullHeight;
            PatrolDamage = patrolDamage;
            Sensors = fieldOps ? new OpSensors(scanner, false, false, false, null) : default;
            FieldOps = fieldOps;
            Defend = defend;
            Gate = gate;
            Open = open;
            FieldObservers = CopyObservers(observers);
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
        public decimal? MinX => Visual ? IdentifiedX - Snapshot.Contacts[0].ObservedGeometry.Width / 2m : Area?.Bounds.Min.X;
        public decimal? MaxX => Visual ? IdentifiedX + Snapshot.Contacts[0].ObservedGeometry.Width / 2m : Area?.Bounds.Max.X;
        public decimal? EnemyPatrolX { get; }
        public EngineerMission? EnemyMission { get; }
        public bool EnemyDismounted { get; }
        public bool EnemyEvacuating { get; }
        public bool EnemyPatrolFired { get; }
        public decimal? EnemyPatrolVelocity { get; }
        public bool EnemyPatrolDestroyed { get; }
        public OpSignal Signal { get; }
        public int SmokeLeft { get; }
        public decimal? SmokeX { get; }
        public bool PatrolLinked { get; }
        public OpSurvey Survey { get; }
        public decimal PatrolSightRadius { get; }
        public bool Evacuating => Squad.Recovering;
        public bool Docking => Squad.Docking;
        public bool PatrolFired { get; }
        public decimal PatrolVelocity { get; }
        public int PatrolDamage => Squad.Damage;
        public ScoutStatus Patrol => Squad.Status;
        public decimal? PatrolX { get; }
        public decimal? Destination => Squad.Destination;
        public int ReserveIn => Squad.ReserveIn;
        public bool CanSend => PatrolLinked && Patrol != ScoutStatus.Lost && !Evacuating && !Docking;
        public bool CanRecall => PatrolLinked && (Patrol == ScoutStatus.Outbound || Patrol == ScoutStatus.Watching);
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

        // The issuing gun owns the random draw. Repeated previews only
        // project the same disclosed interval and cannot affect the shot.
        public double? AreaAim(double sample)
        {
            if (!double.IsFinite(sample) || sample < 0 || sample > 1)
                throw new ArgumentOutOfRangeException(nameof(sample));
            if (!MinX.HasValue || Visual || Age > OpField.FireMemory) return null;
            return (double)MinX.Value + sample * (double)(MaxX.Value - MinX.Value);
        }

        internal BattleIntelAreaObservation Area => Snapshot.Areas.Count == 0 ? null : Snapshot.Areas[0];
        internal RangePatrol Squad { get; }

        internal RangeIntelView(BattleIntelSnapshot snapshot, int tick, int age,
            RangePatrol squad, RangePatrol? enemy, int bridgeWork = 0, decimal sight = RangeIntel.Sight,
            int buildWork = 0, OpSignal signal = OpSignal.None, OpSmoke smoke = default,
            bool linked = true, bool report = true, bool enemyDestroyed = false,
            OpSurvey survey = null, decimal patrolSight = 0, bool trackedPatrol = false)
        {
            Snapshot = snapshot;
            Tick = tick;
            Age = age;
            Squad = squad;
            Signal = signal;
            SmokeLeft = smoke.Remaining;
            SmokeX = smoke.X;
            PatrolLinked = linked;
            PatrolX = report ? squad.X : null;
            PatrolVelocity = report ? squad.Velocity : 0;
            PatrolFired = report && squad.Fired;
            EnemyPatrolX = enemy?.X;
            EnemyPatrolDestroyed = enemyDestroyed;
            EnemyMission = enemy?.Mission;
            EnemyDismounted = enemy?.Dismounted ?? false;
            EnemyEvacuating = enemy?.Recovering ?? false;
            EnemyPatrolFired = trackedPatrol && enemy?.Fired == true;
            EnemyPatrolVelocity = trackedPatrol ? enemy?.Velocity : null;
            BridgeWork = bridgeWork;
            BuildWork = buildWork;
            SightRadius = sight;
            PatrolSightRadius = patrolSight;
            Survey = survey;
        }
    }

    /// <summary>Only a deployed patrol has a point on the strip. Ready is the default value.</summary>
    internal readonly partial struct RangePatrol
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
        internal int Damage { get; }
        internal bool Recovering { get; }
        internal int DockedDamage { get; }
        internal decimal Velocity { get; }
        internal bool Docking { get; }
        internal bool Fired { get; }
        private int Reload { get; }

        private RangePatrol(ScoutStatus status, decimal? x = null, decimal? destination = null, int reserveIn = 0,
            EngineerMission mission = EngineerMission.Scout, bool atBarrier = false, int work = 0,
            bool usedBridge = false, bool dismounted = false, int damage = 0,
            bool recovering = false, int dockedDamage = 0, decimal velocity = 0, bool docking = false,
            bool fired = false, int reload = 0)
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
            Damage = damage;
            Recovering = recovering;
            DockedDamage = dockedDamage;
            Velocity = velocity;
            Docking = docking;
            Fired = fired;
            Reload = reload;
        }

        internal RangePatrol Advance(RangeIntelInput own, IReadOnlyList<decimal> blasts, bool crossing, bool bridge,
            bool field, bool west, bool fired, int burst, Func<bool, decimal, decimal, int> incomingDamage,
            out decimal? destruction)
        {
            destruction = null;
            bool tactical = field && own.Sensors.Tactical;
            if (Status == ScoutStatus.Lost)
                return ReserveIn > 1 ? new RangePatrol(ScoutStatus.Lost, reserveIn: ReserveIn - 1, damage: Damage) : default;
            if (Status == ScoutStatus.Ready && own.Order != ScoutOrder.Send)
                return default;

            // Direct fire was resolved against this deployed patrol's starting
            // point. It cannot strike a new sortie or the unit standing beside it.
            int damage = field && X.HasValue ? Damage + own.PatrolDamage + burst : 0;
            var mission = X.HasValue ? Mission : crossing ? own.Mission : EngineerMission.Scout;
            decimal home = own.FieldOps ? own.Gate ?? own.X : own.X;
            if ((own.PatrolHit || damage >= 100) && X.HasValue)
            {
                destruction = X;
                return Loss(tactical, mission, X.Value, home);
            }

            bool returning = Recovering || Docking || damage >= (tactical ? 25 : 75) || own.Order == ScoutOrder.Recall ||
                             own.Order == ScoutOrder.Keep && Status == ScoutStatus.Returning;
            decimal goal = returning ? home : own.Order == ScoutOrder.Send ? own.Destination : Destination.Value;
            // Equipment is chosen at departure only. The home position can change
            // during a sortie, so returning always tracks the end-of-phase battery.
            decimal from = X ?? (own.FieldOps ? home : own.LaunchX ?? own.X);
            decimal limit = goal;
            decimal stopWest = field ? OpField.GapWest - 3 : RangeIntel.StopWest;
            decimal stopEast = field ? OpField.GapEast + 3 : RangeIntel.StopEast;
            if (crossing && !bridge)
            {
                if (from <= stopWest) limit = Math.Min(goal, stopWest);
                if (from >= stopEast) limit = Math.Max(goal, stopEast);
            }
            // A carrier dismounts only after reaching a blocked bank. Returning
            // to the vehicle consumes a whole stationary phase, even on recall.
            bool dismounted = mission == EngineerMission.Carrier && from == limit && goal != limit;
            bool boarding = Dismounted && !dismounted;
            decimal speed = boarding ? 0 : mission.Speed(tactical);
            if (damage >= 25) speed /= 2m;
            decimal x = own.FieldOps && !boarding ? Drive(from, limit, mission, damage, bridge) :
                from + Math.Clamp(limit - from, -speed, speed);

            // Delayed impacts intersect the real step, never a forecast and
            // never a different vehicle which just left the garage.
            if (own.FieldOps && X.HasValue && incomingDamage != null)
            {
                damage += Math.Clamp(incomingDamage(west, from, x), 0, 100);
                if (damage >= 100)
                {
                    destruction = x;
                    return Loss(tactical, mission, x, home);
                }
            }
            // Both sides use the same end-of-movement blasts, including friendly fire.
            if (blasts != null)
            {
                for (int i = 0; i < blasts.Count; i++)
                {
                    decimal radius = field ? OpField.FragmentRadius : RangeIntel.BlastRadius;
                    if (blasts[i] < x - radius || blasts[i] > x + radius ||
                        field && !OpField.ClearSight(blasts[i], 1, x, 1)) continue;
                    damage += Math.Abs(blasts[i] - x) <= RangeIntel.BlastRadius ? 100 : 25;
                    if (damage >= 100)
                    {
                        destruction = x;
                        return Loss(tactical, mission, x, home);
                    }
                }
            }
            if ((own.FieldOps || blasts != null) && damage >= (tactical ? 25 : 75))
            {
                // This damage was suffered after movement. The first
                // step back happens on the next phase.
                returning = true;
                goal = home;
                limit = goal;
            }

            // A party arriving this phase waits at the opening. Only a
            // subsequent stationary phase with an open gate completes entry.
            // With a destroyed hatch the hull accepts survivors directly.
            bool docking = own.FieldOps && returning && x == goal;
            if (returning && x == goal && (!own.FieldOps || Docking && from == x && (own.Open || !own.Gate.HasValue)))
                return tactical ? new RangePatrol(ScoutStatus.Ready, dockedDamage: damage) : default;

            // Arrival is a movement phase. Only a surviving, stationary team
            // can extend its own span. Abandoning the bank retracts it.
            bool blocked = x == limit && goal != limit;
            bool ready = mission == EngineerMission.Carrier ? Dismounted : mission != EngineerMission.Scout;
            int work = blocked && ready && from == x ? Work + 1 : 0;
            bool used = UsedBridge || bridge &&
                Math.Min(from, x) <= stopEast && Math.Max(from, x) >= stopWest;
            var status = returning ? ScoutStatus.Returning :
                x == limit ? ScoutStatus.Watching : ScoutStatus.Outbound;
            return new RangePatrol(status, x, goal, mission: mission, atBarrier: blocked,
                work: work, usedBridge: used, dismounted: dismounted, damage: damage, recovering: Recovering,
                velocity: own.FieldOps ? x - from : 0, docking: docking, fired: fired, reload: NextReload(fired));
        }

        private static RangePatrol Loss(bool tactical, EngineerMission mission, decimal at, decimal home)
        {
            if (!tactical) return new RangePatrol(ScoutStatus.Lost, reserveIn: RangeIntel.ReserveDelay, damage: 100);
            // A wreck and its surviving crew are different facts. A survivor
            // returns on foot on the same road, can be hit and cannot spot.
            if (mission != EngineerMission.Foot)
                return new RangePatrol(ScoutStatus.Returning, at, home, mission: EngineerMission.Foot, recovering: true);
            return new RangePatrol(ScoutStatus.Lost, damage: 100);
        }
    }
}
