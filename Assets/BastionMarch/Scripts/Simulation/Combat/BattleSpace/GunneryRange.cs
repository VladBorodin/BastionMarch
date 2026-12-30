using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A single active firing plane. Only the player's vehicle and
    /// observations leave the range. Training is a separate, disclosed exercise.</summary>
    public sealed class GunneryRange
    {
        public const int Length = 1600;
        public const int MobileLength = 3600;
        public bool Mobile { get; }
        public int Extent => Mobile ? MobileLength : Length;
        public RangeWeather Weather { get; private set; }
        public decimal Sight => GunneryWeather.Sight(Weather);
        private static readonly Guid Survey = new("09108272-58df-4022-a5cd-a8b904c47a6a");
        private readonly BattleRandomSource _random;
        private readonly RangeIntel _intel;
        private readonly GunneryBattery _opponent;
        private readonly List<GunneryRound> _rounds = new();
        private readonly HashSet<GunneryRound> _observedLaunches = new();
        private readonly List<GunneryReport> _journal = new();
        private TurnCycle _clock;
        private GunneryOrder _order;
        private bool _recall;
        private GunneryOrder? _mission;
        private MarchOrder _enemyCourse = MarchOrder.Forward;
        private int _relocate;
        private decimal? _eastObservation;
        public GunneryBattery Own { get; }
        public bool Practice { get; }
        public int ProofRemaining { get; private set; }
        public bool CanOrderPair => Practice && ProofRemaining == 0 && _opponent.Operable;
        public bool EnemyEnabled { get; private set; }
        public bool MovingTarget { get; private set; }
        public bool Searching { get; private set; }
        public decimal? ObservedTravel { get; private set; }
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

        public GunneryRange(bool practice, ulong seed, bool mobile=false)
        {
            _random = new BattleRandomSource(seed);
            Practice = practice;
            Mobile = mobile;
            EnemyEnabled = !practice;
            decimal Coordinate(int start, int span, uint channel) =>
                start + (int)(_random.SampleUInt64(1, 1, Survey, channel) % (uint)span);
            decimal west = mobile ? practice ? 360 : Coordinate(180, 421, 71)
                : practice ? 180 : Coordinate(110, 251, 71);
            decimal east = mobile ? practice ? 3240 : Coordinate(3000, 421, 72)
                : practice ? 1380 : Coordinate(1160, 341, 72);
            Own = new GunneryBattery(west, false, practice, mobile);
            _opponent = new GunneryBattery(east, true, practice, mobile);
            _intel = new RangeIntel(0, Extent, Own.Center, _opponent.Center, Own.Equipment.Hull.Id,
                _opponent.Equipment.Hull.Id, mobile);
            Journal = _journal.AsReadOnly();
        }

        public static decimal Spread(decimal center, decimal x) => 1m + Math.Abs(x-center)/500m;

        public decimal ForecastSpread(GunneryOrder order) =>
            Own.Dispersion(order.X, Own.PreviewMove(order.Course), Weather);

        // A lead is a new fixed map point. The gunner sees only the last
        // two fixes, never the other driver's order or intended endpoint.
        public decimal? LeadPoint(int angle)
        {
            if (!Mobile || IdentifiedX is not decimal x || angle!=38 && angle!=50 && angle!=65) return null;
            return Lead(Own,x,ObservedTravel ?? 0,angle,Weather);
        }

        private static decimal Lead(GunneryBattery side, decimal x, decimal drift, int angle, RangeWeather weather)
        {
            decimal aim=x;
            for (int i=0;i<4;i++)
            {
                var arc=new GunneryArc(side.Center,side.East,aim,angle,weather);
                decimal t=(aim-arc.Muzzle.X)/arc.SpeedX;
                decimal future=x + drift*(side.DelayToFire+ t);
                decimal point=future-arc.Wind*t*t/2;
                aim=side.East ? Math.Clamp(point,0,side.Center-70) : Math.Clamp(point,side.Center+70,side.Extent);
            }
            return aim;
        }

        public bool TryForecast(GunneryOrder order, out GunneryArc arc)
        {
            arc = default;
            if (!order.CanReach(Own)) return false;
            arc = new GunneryArc(Own.Center, false, order.X, order.Angle, Weather);
            return true;
        }

        private bool Planning(BattleTimeSnapshot time) => !Resolving && ReferenceEquals(time, Time);

        public bool SetWeather(BattleTimeSnapshot time, RangeWeather weather)
        {
            if (!Mobile || !Planning(time) || weather < RangeWeather.Calm || weather > RangeWeather.Rain)
                return false;
            Weather = weather;
            return true;
        }

        public bool SetEnemy(BattleTimeSnapshot time, bool enabled)
        {
            if (Practice || !Planning(time)) return false;
            if (!enabled)
            {
                _mission = null;
                _relocate = 0;
            }
            _recall = !enabled && _intel.East.CanRecall;
            EnemyEnabled = enabled;
            return true;
        }

        public bool SetMovingTarget(BattleTimeSnapshot time,bool moving)
        {
            if (!Practice || !Mobile || !Planning(time)) return false;
            MovingTarget=moving;
            return true;
        }

        public bool Prioritize(BattleTimeSnapshot time, Guid? id) => Planning(time) && Own.SetRepair(id);

        // Practice only. Both rounds still require loading, laying, a working
        // station and physical travel. The crew can interrupt the exercise.
        public bool OrderPair(BattleTimeSnapshot time)
        {
            if (!Planning(time) || !CanOrderPair) return false;
            _mission = null;
            ProofRemaining = 2;
            return true;
        }

        public bool Issue(BattleTimeSnapshot time, int length, GunneryOrder order)
        {
            if (!Planning(time) || length < 1 || length > DuelRange.MaximumDuration ||
                !order.ValidFor(Own) || order.Fire && !order.CanReach(Own) ||
                order.Scout != ScoutOrder.Keep && (!Own.Radio || Practice && !Mobile) ||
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
            decimal? previousFix=IdentifiedX;
            decimal? previousEast=_intel.East.IdentifiedX;
            // A proof salvo also needs one fixed laying point per shot.
            if (ProofRemaining > 0) _mission ??= new GunneryOrder(Own.Center+6.65m);
            var east = ProofRemaining > 0
                ? _mission.Value
                : Decide(_opponent, _intel.East, EnemyEnabled, ref _mission, Weather, _eastObservation);
            _eastObservation=previousEast;
            var westScout = phase == 1 ? _order.Scout : ScoutOrder.Keep;
            var eastScout = _recall ? ScoutOrder.Recall : east.Scout;
            _recall = false;
            if (westScout!=ScoutOrder.Keep) Searching=_order.Search;
            decimal westGoal=_order.X, eastGoal=east.X;
            if (Searching && Own.Radio)
                Search(Intel, false, ref westScout, ref westGoal);
            if (Mobile && EnemyEnabled && _opponent.Radio)
                Search(_intel.East, true, ref eastScout, ref eastGoal);
            // Each side acts on the previous observation. A flash cannot
            // redirect a shell already committed in this same phase.
            var westMove=Own.PreviewMove(_order.Course);
            var eastMove=_opponent.PreviewMove(Mobile && (MovingTarget || EnemyEnabled && _relocate>0)
                ? _enemyCourse : MarchOrder.Hold);
            if (_relocate>0) _relocate--;
            if (eastMove.Restriction==MarchRestriction.Terrain) _enemyCourse=MarchOrder.Reverse;
            if (eastMove.Restriction==MarchRestriction.Boundary) _enemyCourse=MarchOrder.Forward;
            var outgoing = Own.Execute(_order, _random, turn, phase, westMove, Weather);
            var incoming = _opponent.Execute(east, _random, turn, phase, eastMove, Weather, ProofRemaining > 0);
            Own.Move(westMove);
            _opponent.Move(eastMove);
            if (incoming.HasValue)
            {
                if (ProofRemaining > 0) ProofRemaining--;
                if (Mobile && EnemyEnabled) _relocate=4;
                _mission = null;
            }
            if (outgoing.HasValue) _rounds.Add(new GunneryRound(outgoing.Value, true, tick, _opponent));
            if (incoming.HasValue)
            {
                var hostile = new GunneryRound(incoming.Value, false, tick, Own);
                _rounds.Add(hostile);
                if (Mobile && previousFix.HasValue) _observedLaunches.Add(hostile);
            }

            var blasts = new List<decimal>();
            var arrivals = new List<(GunneryRound round, GunneryStrike strike)>();
            foreach (var round in _rounds)
            {
                var target=round.Friendly ? _opponent : Own;
                if (round.Applied || !round.Arrives(tick,target,target.Motion.From,target.Center)) continue;
                var hit = round.Apply(target);
                blasts.Add(hit.Point.X);
                arrivals.Add((round, hit));
            }
            Own.Recover(tick);
            _opponent.Recover(tick);
            if (ProofRemaining > 0 && (!_opponent.Operable || _opponent.Work == GunneryWork.FeedBlocked))
                ProofRemaining = 0;
            if (!_intel.Advance(tick,
                new RangeIntelInput(Own.Center, outgoing.HasValue, westScout, westGoal, !Own.Radio,
                    _order.Engineers,westMove.From,Sight),
                new RangeIntelInput(_opponent.Center, incoming.HasValue, eastScout, eastGoal, !_opponent.Radio,
                    Mobile,eastMove.From,Sight),
                blasts, turn, phase))
                throw new InvalidOperationException("Observation tick out of order.");
            if (!Intel.PatrolX.HasValue) Searching=false;

            bool fix = IdentifiedX.HasValue;
            ObservedTravel = IdentifiedX-previousFix;
            var hits = new List<GunneryEvent>();
            foreach (var (round, strike) in arrivals)
            {
                bool near = Math.Abs(strike.Point.X-Own.Center) <= Sight;
                bool seen = near || Practice ||
                    Own.Radio && Intel.PatrolX is decimal x && Math.Abs(strike.Point.X-x) <= Sight;
                // Confirm distant misses and hits under the same conditions.
                // Otherwise a missing splash at the edge would disclose a hit.
                if (!seen || round.Friendly && !fix && (Mobile || !near)) continue;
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
                // Acquiring optics must not retroactively reveal the origin
                // of a projectile launched while the other battery was dark.
                if (!round.Friendly && (!fix || Mobile && !Practice && !_observedLaunches.Contains(round))) continue;
                decimal limit = fix ? round.Contact : round.Arc.Duration;
                if (age >= limit) continue;
                traces.Add(new GunneryFlight(round.Arc, round.Friendly, age, Math.Min(1, limit-age)));
            }
            _rounds.RemoveAll(r => tick-r.Launch+1 >= r.Arc.Duration || fix && r.Applied);
            _observedLaunches.RemoveWhere(r=>!_rounds.Contains(r));
            var report = new GunneryReport(time, Interrupting, this, hits, traces);
            if (_journal.Count == 64) _journal.RemoveAt(0);
            _journal.Add(report);
            if (!_clock.TryAdvanceActionPhase(null, Interrupting).IsSuccess)
                throw new InvalidOperationException("Artillery phase was not committed.");
            Interrupting = false;
            Time = new BattleTimeSnapshot(_clock);
            return true;
        }

        // Sweep across the battlefield. Once a patrol actually finds the
        // battery, keep an observation post clear of the expected bursts.
        // Lost sight leaves a last order, not a homing signal.
        private static void Search(RangeIntelView view, bool east, ref ScoutOrder scout, ref decimal destination)
        {
            if (scout==ScoutOrder.Recall) return;
            if (scout==ScoutOrder.Send) destination = east ? 36 : MobileLength-36;
            if (view.IdentifiedX is not decimal x || !view.PatrolX.HasValue) return;
            decimal goal=x+(east ? 64 : -64);
            if (view.Destination.HasValue && Math.Abs(view.Destination.Value-goal)<12)
            {
                destination=view.Destination.Value;
                return;
            }
            scout=ScoutOrder.Send;
            destination=goal;
        }

        // The officer receives no opponent object or truth coordinate. A
        // sampled world order is kept during preparation; new intelligence
        // can only inform the next shot, never steer one in flight.
        private static GunneryOrder Decide(GunneryBattery self, RangeIntelView observations, bool enabled,
            ref GunneryOrder? mission, RangeWeather weather, decimal? previousFix)
        {
            var hold = new GunneryOrder(0, fire: false);
            if (!enabled) return hold;
            if (mission.HasValue && mission.Value.CanReach(self)) return mission.Value;
            mission=null;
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
                if (self.Mobile) x=Lead(self,x,confirmed-(previousFix ?? confirmed),50,weather);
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
        public BatteryMove Movement { get; }
        public RangeWeather Weather { get; }
        public decimal? ObservedTravel { get; }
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
            Movement = range.Own.Motion;
            Weather = range.Weather;
            ObservedTravel = range.ObservedTravel;
            Rounds = range.Own.Rounds;
            Packs = range.Own.Magazines;
            Repair = range.Own.Repair;
            Intel = range.Intel;
            Events = events.AsReadOnly();
            Flights = flights.AsReadOnly();
        }
    }
}
