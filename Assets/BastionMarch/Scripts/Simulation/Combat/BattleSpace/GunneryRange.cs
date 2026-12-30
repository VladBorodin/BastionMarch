using System;
using System.Collections.Generic;
using System.Linq;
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
        public bool ShortStart { get; }
        public bool BattleStations { get; }
        private RangeWeapon _proof;
        private int _proofDeck;
        public int Extent => Mobile ? MobileLength : Length;
        public RangeWeather Weather { get; private set; }
        public decimal Sight => GunneryWeather.Sight(Weather);
        private static readonly Guid Survey = new("09108272-58df-4022-a5cd-a8b904c47a6a");
        private readonly BattleRandomSource _random;
        private readonly RangeIntel _intel;
        private readonly GunneryBattery _opponent;
        private readonly List<DirectShot> _direct = new();
        private readonly List<GunneryRound> _rounds = new();
        private readonly HashSet<GunneryRound> _observedLaunches = new();
        private readonly List<GunneryReport> _journal = new();
        private TurnCycle _clock;
        private GunneryOrder _order;
        private GunneryOrder? _second;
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

        public GunneryRange(bool practice, ulong seed, bool mobile=false, bool shortStart=false, bool battleStations=false)
        {
            _random = new BattleRandomSource(seed);
            Practice = practice;
            Mobile = mobile;
            if (shortStart && !mobile) throw new ArgumentException("Close start requires the maneuver field.");
            ShortStart=shortStart;
            if (battleStations && !mobile) throw new ArgumentException("Battle stations require the maneuver field.");
            BattleStations=battleStations;
            EnemyEnabled = !practice;
            decimal Coordinate(int start, int span, uint channel) =>
                start + (int)(_random.SampleUInt64(1, 1, Survey, channel) % (uint)span);
            decimal west = shortStart ? 1500 : mobile ? practice ? 360 : Coordinate(180, 421, 71)
                : practice ? 180 : Coordinate(110, 251, 71);
            decimal east = shortStart ? 2100 : mobile ? practice ? 3240 : Coordinate(3000, 421, 72)
                : practice ? 1380 : Coordinate(1160, 341, 72);
            Own = new GunneryBattery(west, false, practice, mobile,battleStations);
            _opponent = new GunneryBattery(east, true, practice, mobile,battleStations);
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
            if (order.Direct || !order.CanReach(Own)) return false;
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
        public bool CanDemonstrate(RangeWeapon weapon) => Practice && ProofRemaining==0 &&
            _opponent.CanMan(weapon) &&
            weapon>=RangeWeapon.Standard && weapon<=RangeWeapon.MachineGun &&
            (Mobile || weapon==RangeWeapon.Standard) &&
            (RangeArmament.Cost(weapon)==0 || _opponent.BankOnline) &&
            (!RangeArmament.Direct(weapon) || _opponent.Center-Own.Center<=RangeArmament.Reach(weapon));

        public bool OrderPair(BattleTimeSnapshot time, RangeWeapon weapon=RangeWeapon.Standard, int deck=0)
        {
            if (!Planning(time) || !CanDemonstrate(weapon) || deck<0 || deck>3) return false;
            _proof=weapon;
            _proofDeck=deck;
            _mission = null;
            ProofRemaining = weapon switch
            {
                RangeWeapon.ContinuousLaser=>5, RangeWeapon.MachineGun=>6, _=>2
            };
            return true;
        }

        public bool DrillQueued { get; private set; }

        public bool DrillMagazine(BattleTimeSnapshot time)
        {
            if (!Practice || !Planning(time) || !Own.TryDrillMagazine()) return false;
            DrillQueued=true;
            return true;
        }

        public bool SetEmergency(BattleTimeSnapshot time,RangeEmergency order) =>
            Planning(time) && Own.TrySetEmergency(order);

        public bool Issue(BattleTimeSnapshot time, int length, GunneryOrder order, GunneryOrder? second=null)
        {
            if (!Planning(time) || length < 1 || length > DuelRange.MaximumDuration ||
                !Own.CanEngage(order,second) ||
                order.Scout != ScoutOrder.Keep && (!Own.Radio || Practice && !Mobile) ||
                order.Scout == ScoutOrder.Recall && !Intel.CanRecall ||
                order.Scout == ScoutOrder.Send && !Intel.CanSend) return false;

            if (_clock == null) _clock = new TurnCycle(1, length);
            else if (!_clock.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>(), null, length).IsSuccess)
                throw new InvalidOperationException("Artillery turn did not open.");
            if (!_clock.TryConfirmPlanning().IsSuccess)
                throw new InvalidOperationException("Artillery turn was not confirmed.");
            _order = order;
            _second = second;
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
            if (ProofRemaining > 0) _mission ??= new GunneryOrder(Own.Center+6.65m,weapon:_proof,deck:_proofDeck);
            var east = ProofRemaining > 0
                ? _mission.Value
                : Decide(_opponent, _intel.East, EnemyEnabled, ref _mission, Weather, _eastObservation);
            GunneryOrder? assistant=null;
            if (Mobile && EnemyEnabled && previousEast.HasValue && _opponent.Center-previousEast<=800)
            {
                // Both officers require a real fix on each step of the beam.
                var beamOrder=new GunneryOrder(previousEast.Value,weapon:RangeWeapon.ContinuousLaser);
                if (BattleStations) assistant=beamOrder;
                else
                {
                    east=beamOrder;
                    _mission=null;
                }
            }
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
            Own.Cycle(turn,phase);
            _opponent.Cycle(turn,phase);
            var (outgoing,beam)=Own.Engage(_order,_second,_random,turn,phase,tick,westMove,
                Weather,previousFix,Intel.EnemyPatrolX,true);
            var (incoming,counter)=_opponent.Engage(east,assistant,_random,turn,phase,tick,eastMove,
                Weather,Practice ? Own.Center : previousEast,_intel.East.EnemyPatrolX,previousFix.HasValue,ProofRemaining>0);
            if (beam!=null) _direct.Add(beam);
            if (counter!=null) _direct.Add(counter);
            Own.Move(westMove);
            _opponent.Move(eastMove);
            if (incoming.HasValue || counter!=null)
            {
                if (ProofRemaining > 0) ProofRemaining--;
                if (Mobile && EnemyEnabled) _relocate=4;
                if (incoming.HasValue || east.Direct) _mission = null;
            }
            if (outgoing.HasValue) _rounds.Add(new GunneryRound(outgoing.Value, true, tick, _opponent,Own.Roof.Weapon));
            if (incoming.HasValue)
            {
                var hostile = new GunneryRound(incoming.Value, false, tick, Own,_opponent.Roof.Weapon);
                _rounds.Add(hostile);
                if (Mobile && previousFix.HasValue) _observedLaunches.Add(hostile);
            }

            // Freeze intersections before changing the first plate. OrderBy is stable:
            // simultaneous contacts keep the original shell / direct launch order.
            var timeline=new List<(decimal time,GunneryRound shell,DirectShot ray,
                BattlePosition? point,BastionHullFace? face)>();
            foreach (var round in _rounds)
            {
                var target=round.Friendly ? _opponent : Own;
                if (round.Arrives(tick,target,target.Motion.From,target.Center))
                    timeline.Add((round.Contact-(tick-round.Launch),round,null,null,null));
            }
            foreach (var shot in _direct)
            {
                var point=shot.Trace(shot.Friendly ? _opponent : Own,tick,out var t,out var face);
                timeline.Add((t,null,shot,point,face));
            }

            var blasts = new List<decimal>();
            var arrivals = new List<(GunneryRound round, GunneryStrike strike)>();
            var effects=new List<(DirectShot shot, GunneryStrike? hit, decimal time)>();
            foreach (var (instant,round,shot,point,face) in timeline.OrderBy(item=>item.time))
            {
                if (round!=null)
                {
                    var strike=round.Apply(round.Friendly ? _opponent : Own);
                    blasts.Add(strike.Point.X);
                    arrivals.Add((round,strike));
                    continue;
                }

                GunneryStrike? hit=null;
                if (point.HasValue)
                {
                    var target=shot.Friendly ? _opponent : Own;
                    hit=face.HasValue ? new GunneryStrike(target.Impact(face.Value,point.Value,shot.Weapon))
                        : new GunneryStrike(point.Value,shot.Intercept,0,null,0);
                    shot.Ended=true;
                    if (shot.Plasma) blasts.Add(point.Value.X);
                }
                effects.Add((shot,hit,instant));
            }

            Own.Recover(tick);
            DrillQueued=false;
            _opponent.Recover(tick);
            if (ProofRemaining > 0 && (!_opponent.CanMan(_proof) ||
                _opponent.Work is GunneryWork.NoPower or GunneryWork.FeedBlocked or GunneryWork.OutOfArc or GunneryWork.Empty))
                ProofRemaining = 0;
            if (!_intel.Advance(tick,
                new RangeIntelInput(Own.Center, outgoing.HasValue || beam?.Weapon==RangeWeapon.MachineGun, westScout, westGoal, !Own.Radio,
                    _order.Engineers,westMove.From,Sight,_order.Mission,counter?.Intercept==true),
                new RangeIntelInput(_opponent.Center, incoming.HasValue || counter?.Weapon==RangeWeapon.MachineGun, eastScout, eastGoal, !_opponent.Radio,
                    Mobile,eastMove.From,Sight,patrolHit:beam?.Intercept==true),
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
                hits.Add(new GunneryEvent(disclosed, round.Friendly, round.Contact-(tick-round.Launch),
                    round.Weapon,round.Friendly || _observedLaunches.Contains(round) || Practice ? round.Launch : 0));
            }

            var rays=new List<RangeRay>();
            foreach (var (shot,hit,instant) in effects)
            {
                int age=tick-shot.Launch;
                if (age+1>=shot.Lifetime || shot.Ended && fix) _direct.Remove(shot);
                if (shot.Ended && !hit.HasValue && fix) continue;
                bool trace=shot.Friendly || shot.Observed && fix;
                bool known=shot.Intercept || fix && (shot.Friendly || shot.Observed);
                if (trace)
                {
                    decimal limit=known ? instant : Math.Min(1,shot.Lifetime-age);
                    BattlePosition end=known && hit.HasValue ? hit.Value.Point : shot.At(age+limit);
                    rays.Add(new RangeRay(shot,tick,end,limit));
                }
                if (!hit.HasValue || shot.Friendly && !known) continue;
                var s=hit.Value;
                var visible=shot.Friendly ? new GunneryStrike(s.Point,s.Hit,0,null,0) : s;
                hits.Add(new GunneryEvent(visible,shot.Friendly,instant,shot.Weapon,trace ? shot.Launch : 0,shot.Intercept));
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
                traces.Add(new GunneryFlight(round.Arc, round.Friendly, age, Math.Min(1, limit-age),round.Weapon));
            }
            _rounds.RemoveAll(r => tick-r.Launch+1 >= r.Arc.Duration || fix && r.Applied);
            _observedLaunches.RemoveWhere(r=>!_rounds.Contains(r));
            var report = new GunneryReport(time, Interrupting, this, hits.OrderBy(h=>h.Time).ToList(), traces,rays,_order);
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
        public RangeWeapon Weapon { get; }

        internal GunneryFlight(GunneryArc arc, bool friendly, int age, decimal until,RangeWeapon weapon)
        {
            Weapon=weapon;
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
        public RangeWeapon Weapon { get; }
        public int Launch { get; }
        public bool Intercept { get; }

        internal GunneryEvent(GunneryStrike strike, bool friendly, decimal time,
            RangeWeapon weapon,int launch,bool intercept=false)
        {
            Weapon=weapon;
            Launch=launch;
            Intercept=intercept;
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
        public IReadOnlyList<RangeRay> Rays { get; }
        public RangeWeapon Weapon { get; }
        public RangeFireReport Fires { get; }
        public RangeMountReport Roof { get; }
        public RangeMountReport Bow { get; }
        public RangeHazardReport Hazards { get; }
        public IReadOnlyList<RangeFact> Facts { get; }

        internal GunneryReport(BattleTimeSnapshot time, bool reaction, GunneryRange range,
            List<GunneryEvent> events, List<GunneryFlight> flights,List<RangeRay> rays,GunneryOrder order)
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
            Weapon=order.Weapon;
            Fires=range.Own.Fires;
            Roof=range.Own.Roof;
            Bow=range.Own.Bow;
            Hazards=range.Own.Hazards;
            Rays=rays.AsReadOnly();
            Facts=RangeFact.Collect(this,range.Last,range.Own);
        }
    }
}
