using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A discrete encounter on a level, fully observed firing range.
    /// No camera, playback duration or input state enters the phase resolution.</summary>
    public sealed class DuelRange
    {
        public const int MaximumDuration = 12;
        public const decimal MinimumGap = 12;
        private BattleTurnCoordinator _battle;
        private readonly List<DuelReport> _reports = new();
        public DuelMachine West { get; }
        public DuelMachine East { get; }
        public BattleTimeSnapshot Time => _battle?.CurrentTime;
        public bool Resolving => Time?.Stage == TurnStage.ActionResolution;
        public bool Interrupting => _battle?.InterruptionRequested == true;
        public bool CanInterrupt => Resolving && !Interrupting && Time.CurrentActionPhase < Time.ActionPhaseCount;
        public int InFlight => _battle?.ActiveDirectFlights.Count ?? 0;
        public decimal Gap => East.Position.X - West.Position.X - 48;
        public IReadOnlyList<DuelReport> Reports { get; }
        public DuelReport Last => _reports.Count == 0 ? null : _reports[_reports.Count-1];

        public DuelRange(MarchChassis west = MarchChassis.Tracked, MarchChassis east = MarchChassis.Wheeled,
            decimal initialGap = 80, bool damageControl = false)
        {
            if (initialGap < MinimumGap || initialGap > 116)
                throw new ArgumentOutOfRangeException(nameof(initialGap));
            decimal half = (initialGap + 48) / 2;
            West = new DuelMachine(west, false, -half, damageControl);
            East = new DuelMachine(east, true, half, damageControl);
            Reports = _reports.AsReadOnly();
        }

        public bool Issue(BattleTimeSnapshot boundary, int length, MarchOrder course, DuelAim target)
        {
            if (!ReferenceEquals(boundary, Time) || (Time != null && Time.Stage != TurnStage.TurnEnd) ||
                length < 1 || length > MaximumDuration ||
                course < MarchOrder.Hold || course > MarchOrder.Reverse ||
                target < DuelAim.Hold || target > DuelAim.Upper) return false;

            if (_battle == null)
                _battle = new BattleTurnCoordinator(new BattleSpace(new[] { West.Initial, East.Initial }),
                    InitialBrigadeWorkProfiles.CreateCatalog(), length, randomSeed: 24UL);
            else _battle.BeginNextTurn(boundary, length);
            var shots = new List<BattleFirePlanEntry>();
            West.Schedule(_battle, East, course, target, shots);
            // The opposing plan sees only the common starting positions.
            var enemyCourse = Gap > 46 ? MarchOrder.Forward : Gap < 25 ? MarchOrder.Reverse : MarchOrder.Hold;
            East.Schedule(_battle, West, enemyCourse, DuelAim.Gun, shots);
            if (!_battle.TryConfirmPlanningWithFire(_battle.CurrentTime, shots, out var failure, out _))
                throw new InvalidOperationException("Range fire reservations failed: " + failure);
            return true;
        }

        public bool TrySetPriority(BattleTimeSnapshot boundary, Guid? moduleId) =>
            boundary != null && ReferenceEquals(boundary, Time) && boundary.Stage == TurnStage.TurnEnd &&
            West.Control != null && West.Control.SetPriority(moduleId);

        public bool Interrupt(BattleTimeSnapshot phase) =>
            ReferenceEquals(phase, Time) && CanInterrupt && _battle.TryRequestInterruption(phase);

        public bool Advance(BattleTimeSnapshot phase)
        {
            if (!ReferenceEquals(phase, Time) || !Resolving) return false;
            bool interrupted = Interrupting;
            var moves = Movement();
            var budgets = new Dictionary<Guid, PhaseGridEnergyBudget>();
            var shooters = _battle.ConfirmedFirePlan.Where(p=>p.Order.ActionPhase == phase.CurrentActionPhase)
                .Select(p=>p.Order.SourceParticipantId).Distinct();
            foreach (var id in shooters)
            {
                if (!_battle.TryOpenPhaseGridEnergyBudget(phase, id, out var budget))
                    throw new InvalidOperationException("Range phase could not open the shot budget.");
                budgets.Add(id, budget);
            }
            var sources = _battle.CreateConfirmedFireSources(phase, budgets);
            var result = _battle.TryResolveSpatialPhaseWithFire(phase, moves, Array.Empty<BattleParticipant>(),
                Array.Empty<Guid>(), Array.Empty<BattleBrigadeTransferRequest>(),
                Array.Empty<BattleExternalEncounterRequest>(), sources);
            if (!result.IsSuccess)
                throw new InvalidOperationException("Range step failed: " + result.PreparedMovement?.FailureReason +
                    " / " + result.FireAssessment?.FailureReason);
            int number = phase.CurrentActionPhase.Value;
            West.Publish(result, number, interrupted);
            East.Publish(result, number, interrupted);
            _reports.Add(new DuelReport(phase, interrupted, West, East, result));
            return true;
        }

        private BattleMoveRequest[] Movement()
        {
            decimal a = West.Intent(), b = East.Intent();
            // The ends of the training strip and the minimum separation are
            // checked simultaneously. Opposing fronts never exchange places.
            a = Math.Max(a, -82-West.Position.X);
            b = Math.Max(b, East.Position.X-82);
            decimal spare = Gap-MinimumGap;
            if (a+b > spare)
            {
                decimal advances = Math.Max(0,a) + Math.Max(0,b);
                decimal fraction = (spare - Math.Min(a,0) - Math.Min(b,0)) / advances;
                if (a > 0) a = Math.Floor(a*fraction*1000)/1000;
                if (b > 0) b = Math.Floor(b*fraction*1000)/1000;
            }
            return new[] { West.Movement(a), East.Movement(b) }.Where(x=>x!=null).ToArray();
        }
    }

    /// <summary>Facts for one completed range phase. Animation can be paused or
    /// skipped without consulting live module state or calculating a new hit.</summary>
    public sealed class DuelReport
    {
        public int Turn { get; }
        public int Phase { get; }
        public int Planned { get; }
        public bool Interrupted { get; }
        public DuelTask WestTask { get; }
        public DuelTask EastTask { get; }
        public int WestGun { get; }
        public int EastGun { get; }
        public long WestArmor { get; }
        public long EastArmor { get; }
        public DamageControlReport WestControl { get; }
        public DamageControlReport EastControl { get; }
        public IReadOnlyList<DuelTrace> Traces { get; }

        internal DuelReport(BattleTimeSnapshot time, bool reaction, DuelMachine west, DuelMachine east,
            BattleSpatialPhaseResult result)
        {
            Turn = time.TurnNumber;
            Phase = time.CurrentActionPhase.Value;
            Planned = time.ActionPhaseCount;
            Interrupted = reaction;
            WestTask = west.Task(Phase);
            EastTask = east.Task(Phase);
            WestGun = west.GunCondition;
            EastGun = east.GunCondition;
            WestArmor = west.BowArmor;
            EastArmor = east.BowArmor;
            WestControl = west.Control?.Last;
            EastControl = east.Control?.Last;
            Traces = Array.AsReadOnly(result.DirectFlightSteps.Where(s => s.Segment != null)
                .Select(s=>new DuelTrace(s, west.Id)).ToArray());
        }
    }

    public readonly struct DuelTrace
    {
        public Guid Shot { get; }
        public int Index { get; }
        public bool FromWest { get; }
        public bool Launched { get; }
        public BattlePosition Start { get; }
        public BattlePosition End { get; }
        public bool Penetrated { get; }
        public bool Contact { get; }
        public bool Resolved { get; }
        public bool Continues { get; }

        internal DuelTrace(BattleDirectFlightStep step, Guid own)
        {
            Shot = step.Launch.OrderId;
            Index = step.Segment.ImpactBefore.IndividualIndex ?? 0;
            FromWest = step.Launch.SourceParticipantId == own;
            Launched = step.Segment.IsLaunchSegment;
            Start = step.Segment.Start;
            // A hull can move over a projectile between samples. If the
            // resolver cannot identify an entry, the proposed end is not a
            // committed trajectory. Retain the last known point only.
            Resolved = step.After.HasResolvedPosition;
            End = Resolved ? step.After.Position : Start;
            Penetrated = step.ImpactResolution?.InteriorPayloadRelease != null;
            Contact = Resolved && (Penetrated ||
                step.ImpactResolution?.DirectedComponents?.Status == BattleDirectedPathStatus.Stopped);
            Continues = step.IsActive;
        }
    }
}
