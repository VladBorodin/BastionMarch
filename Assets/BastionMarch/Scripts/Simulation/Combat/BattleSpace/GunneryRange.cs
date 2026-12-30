using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A single active firing plane. Only the player's vehicle and
    /// observations leave the range. Training is a separate, disclosed exercise.</summary>
    public sealed class GunneryRange
    {
        public const int Length = 1600;
        private static readonly Guid Survey = new("09108272-58df-4022-a5cd-a8b904c47a6a");
        private readonly BattleRandomSource _random;
        private readonly RangeIntel _intel;
        private readonly GunneryBattery _opponent;
        private readonly List<GunneryRound> _rounds = new();
        private readonly List<GunneryReport> _journal = new();
        private TurnCycle _clock;
        private GunneryOrder _order;
        private bool _recall;
        private GunneryOrder? _mission;
        public GunneryBattery Own { get; }
        public bool Practice { get; }
        public int ProofRemaining { get; private set; }
        public bool CanOrderPair => Practice && ProofRemaining == 0 && _opponent.Operable;
        public bool EnemyEnabled { get; private set; }
        public BattleTimeSnapshot Time { get; private set; }
        public bool Resolving => Time?.Stage == TurnStage.ActionResolution;
        public bool Interrupting { get; private set; }
        public bool CanInterrupt => Resolving && !Interrupting && Time.CurrentActionPhase < Time.ActionPhaseCount;
        public int Tick => _intel.West.Tick;
        public RangeIntelView Intel => _intel.West;
        public decimal? IdentifiedX => Practice ? _opponent.Center : Intel.IdentifiedX;
        public int? EnemyAngle => IdentifiedX.HasValue ? _opponent.Angle : null;
        public IReadOnlyList<GunneryReport> Journal { get; }
        public GunneryReport Last => _journal.Count == 0 ? null : _journal[_journal.Count-1];

        public GunneryRange(bool practice, ulong seed)
        {
            _random = new BattleRandomSource(seed);
            Practice = practice;
            EnemyEnabled = !practice;
            decimal Coordinate(int start, int span, uint channel) =>
                start + (int)(_random.SampleUInt64(1, 1, Survey, channel) % (uint)span);
            Own = new GunneryBattery(practice ? 180 : Coordinate(110, 251, 71), false, practice);
            _opponent = new GunneryBattery(practice ? 1380 : Coordinate(1160, 341, 72), true, practice);
            _intel = new RangeIntel(0, Length, Own.Center, _opponent.Center, Own.Equipment.Hull.Id,
                _opponent.Equipment.Hull.Id);
            Journal = _journal.AsReadOnly();
        }

        public static decimal Spread(decimal center, decimal x) => 1m + Math.Abs(x-center)/500m;

        public bool TryForecast(GunneryOrder order, out GunneryArc arc)
        {
            arc = default;
            if (!order.CanReach(Own)) return false;
            arc = new GunneryArc(Own.Center, false, order.X, order.Angle);
            return true;
        }

        private bool Planning(BattleTimeSnapshot time) => !Resolving && ReferenceEquals(time, Time);

        public bool SetEnemy(BattleTimeSnapshot time, bool enabled)
        {
            if (Practice || !Planning(time)) return false;
            if (!enabled) _mission = null;
            _recall = !enabled && _intel.East.CanRecall;
            EnemyEnabled = enabled;
            return true;
        }

        public bool Prioritize(BattleTimeSnapshot time, Guid? id) => Planning(time) && Own.SetRepair(id);

        // Practice only. Both rounds still require loading, laying, a working
        // station and physical travel. The crew can interrupt the exercise.
        public bool OrderPair(BattleTimeSnapshot time)
        {
            if (!Planning(time) || !CanOrderPair) return false;
            ProofRemaining = 2;
            return true;
        }

        public bool Issue(BattleTimeSnapshot time, int length, GunneryOrder order)
        {
            if (!Planning(time) || length < 1 || length > DuelRange.MaximumDuration ||
                !order.Valid || order.Fire && !order.CanReach(Own) ||
                order.Scout != ScoutOrder.Keep && (!Own.Radio || Practice) ||
                order.Scout == ScoutOrder.Recall && !Intel.CanRecall ||
                order.Scout == ScoutOrder.Send && !Intel.CanSend) return false;

            if (_clock == null) _clock = new TurnCycle(1, length);
            else if (!_clock.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>(), null, length).IsSuccess)
                throw new InvalidOperationException("Artillery turn did not open.");
            if (!_clock.TryConfirmPlanning().IsSuccess)
                throw new InvalidOperationException("Artillery turn was not confirmed.");
            _order = order;
            Time = new BattleTimeSnapshot(_clock);
            return true;
        }

        public bool Interrupt(BattleTimeSnapshot time)
        {
            if (!ReferenceEquals(time, Time) || !CanInterrupt) return false;
            Interrupting = true;
            return true;
        }

        public bool Advance(BattleTimeSnapshot time)
        {
            if (!Resolving || !ReferenceEquals(time, Time)) return false;
            int tick = Tick+1, turn = time.TurnNumber, phase = time.CurrentActionPhase.Value;
            var east = ProofRemaining > 0
                ? new GunneryOrder(Own.Center+6.65m)
                : Decide(_opponent, _intel.East, EnemyEnabled, ref _mission);
            var westScout = phase == 1 ? _order.Scout : ScoutOrder.Keep;
            var eastScout = _recall ? ScoutOrder.Recall : east.Scout;
            _recall = false;
            // Each side acts on the previous observation. A flash cannot
            // redirect a shell already committed in this same phase.
            var outgoing = Own.Execute(_order, _random, turn, phase);
            var incoming = _opponent.Execute(east, _random, turn, phase, ProofRemaining > 0);
            if (incoming.HasValue)
            {
                if (ProofRemaining > 0) ProofRemaining--;
                _mission = null;
            }
            if (outgoing.HasValue) _rounds.Add(new GunneryRound(outgoing.Value, true, tick, _opponent));
            if (incoming.HasValue) _rounds.Add(new GunneryRound(incoming.Value, false, tick, Own));

            var blasts = new List<decimal>();
            var arrivals = new List<(GunneryRound round, GunneryStrike strike)>();
            foreach (var round in _rounds)
            {
                if (round.Applied || tick-round.Launch+1 < round.Contact) continue;
                var hit = round.Apply(round.Friendly ? _opponent : Own);
                blasts.Add(hit.Point.X);
                arrivals.Add((round, hit));
            }
            Own.Recover(tick);
            _opponent.Recover(tick);
            if (ProofRemaining > 0 && (!_opponent.Operable || _opponent.Work == GunneryWork.FeedBlocked))
                ProofRemaining = 0;
            if (!_intel.Advance(tick,
                new RangeIntelInput(Own.Center, outgoing.HasValue, westScout, _order.X, !Own.Radio),
                new RangeIntelInput(_opponent.Center, incoming.HasValue, eastScout, east.X, !_opponent.Radio),
                blasts, turn, phase))
                throw new InvalidOperationException("Observation tick out of order.");

            bool fix = IdentifiedX.HasValue;
            var hits = new List<GunneryEvent>();
            foreach (var (round, strike) in arrivals)
            {
                bool near = Math.Abs(strike.Point.X-Own.Center) <= RangeIntel.Sight;
                bool seen = near || Practice ||
                    Own.Radio && Intel.PatrolX is decimal x && Math.Abs(strike.Point.X-x) <= RangeIntel.Sight;
                // Confirm distant misses and hits under the same conditions.
                // Otherwise a missing splash at the edge would disclose a hit.
                if (!seen || round.Friendly && !fix && !near) continue;
                // Even an optical fix on the silhouette is not an internal scan.
                var disclosed = round.Friendly
                    ? new GunneryStrike(strike.Point, strike.Hit, 0, null, 0) : strike;
                hits.Add(new GunneryEvent(disclosed, round.Friendly, round.Contact-(tick-round.Launch)));
            }

            // An unobserved shot is plotted to its predicted ground fall for
            // its whole nominal duration, even if it struck a hidden vehicle.
            var traces = new List<GunneryFlight>();
            foreach (var round in _rounds)
            {
                int age = tick-round.Launch;
                if (!round.Friendly && !fix) continue;
                decimal limit = fix ? round.Contact : round.Arc.Duration;
                if (age >= limit) continue;
                traces.Add(new GunneryFlight(round.Arc, round.Friendly, age, Math.Min(1, limit-age)));
            }
            _rounds.RemoveAll(r => tick-r.Launch+1 >= r.Arc.Duration || fix && r.Applied);
            var report = new GunneryReport(time, Interrupting, this, hits, traces);
            if (_journal.Count == 64) _journal.RemoveAt(0);
            _journal.Add(report);
            if (!_clock.TryAdvanceActionPhase(null, Interrupting).IsSuccess)
                throw new InvalidOperationException("Artillery phase was not committed.");
            Interrupting = false;
            Time = new BattleTimeSnapshot(_clock);
            return true;
        }

        // The officer receives no opponent object or truth coordinate. A
        // sampled world order is kept during preparation; new intelligence
        // can only inform the next shot, never steer one in flight.
        private static GunneryOrder Decide(GunneryBattery self, RangeIntelView observations, bool enabled,
            ref GunneryOrder? mission)
        {
            var hold = new GunneryOrder(0, fire: false);
            if (!enabled) return hold;
            if (mission.HasValue) return mission.Value;
            // Stale areas remain in the log, but cannot sustain an unlimited
            // counter-battery mission once the sound has faded.
            bool area = observations.MinX.HasValue && observations.MaxX - observations.MinX <= 480;
            decimal x;
            decimal spread = 0;
            ScoutOrder scout = ScoutOrder.Keep;
            if (observations.IdentifiedX is decimal confirmed)
            {
                // Alternate the visible emplacement with the centre of the roof.
                x = confirmed + (self.Shots%3 == 2 ? 0 : 7.5m);
            }
            else if (area)
            {
                decimal from = observations.MinX.Value, to = observations.MaxX.Value;
                x = (from+to)/2;
                spread = Math.Min(180, (to-from)/2);
                if (self.Radio && observations.CanSend &&
                    (observations.Patrol == ScoutStatus.Ready || observations.Patrol == ScoutStatus.Watching))
                    scout = ScoutOrder.Send;
            }
            else if (observations.EnemyPatrolX is decimal scoutX) x = scoutX;
            else return hold;

            var point = new GunneryOrder(x, spread);
            if (!point.CanReach(self)) return hold;
            mission = point;
            return new GunneryOrder(x, spread, scout: scout);
        }
    }

    public readonly struct GunneryFlight
    {
        public GunneryArc Arc { get; }
        public bool Friendly { get; }
        public int Age { get; }
        public decimal Until { get; }

        internal GunneryFlight(GunneryArc arc, bool friendly, int age, decimal until)
        {
            Arc = arc;
            Friendly = friendly;
            Age = age;
            Until = until;
        }
    }

    public readonly struct GunneryEvent
    {
        public GunneryStrike Strike { get; }
        public bool Friendly { get; }
        public decimal Time { get; }

        internal GunneryEvent(GunneryStrike strike, bool friendly, decimal time)
        {
            Strike = strike;
            Friendly = friendly;
            Time = time;
        }
    }

    public sealed class GunneryReport
    {
        public int Tick { get; }
        public int Turn { get; }
        public int Phase { get; }
        public int Duration { get; }
        public bool Interrupted { get; }
        public GunneryWork Work { get; }
        public int Rounds { get; }
        public int Packs { get; }
        public DamageControlReport Repair { get; }
        public RangeIntelView Intel { get; }
        public IReadOnlyList<GunneryEvent> Events { get; }
        public IReadOnlyList<GunneryFlight> Flights { get; }

        internal GunneryReport(BattleTimeSnapshot time, bool reaction, GunneryRange range,
            List<GunneryEvent> events, List<GunneryFlight> flights)
        {
            Tick = range.Tick;
            Turn = time.TurnNumber;
            Phase = time.CurrentActionPhase.Value;
            Duration = time.ActionPhaseCount;
            Interrupted = reaction;
            Work = range.Own.Work;
            Rounds = range.Own.Rounds;
            Packs = range.Own.Magazines;
            Repair = range.Own.Repair;
            Intel = range.Intel;
            Events = events.AsReadOnly();
            Flights = flights.AsReadOnly();
        }
    }
}
