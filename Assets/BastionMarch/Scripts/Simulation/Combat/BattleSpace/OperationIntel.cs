using System;

namespace BastionMarch.Simulation.Combat
{
    public sealed partial class RangeIntel
    {
        private const decimal Growth = 12m;

        private RangeIntelView ObserveField(bool west, RangeIntelView previous, RangeIntelInput home,
            RangePatrol own, RangeIntelInput enemy, RangePatrol? enemyScout, int tick, int turn, int phase,
            int bridgeWork, OpSmoke smoke, bool online, bool ownReport, bool visual, bool destroyed)
        {
            var contacts = Array.Empty<BattleIntelContact>();
            var areas = Array.Empty<BattleIntelAreaObservation>();
            var events = Array.Empty<BattleIntelCombatEventObservation>();
            decimal origin = enemy.LaunchX ?? enemy.X;
            decimal distance = Math.Abs(home.X - origin);
            if (online && own.X.HasValue && !own.Recovering)
                distance = Math.Min(distance, Math.Abs(own.X.Value - origin));
            OpSignal signal = Detect(home, enemy, distance);
            int age = 0;
            BattleBounds estimate = default;
            if (signal != OpSignal.None)
            {
                estimate = Locate(west, previous, origin, signal);
                // Only an observed emission is a launch. A passing observer or
                // the sound of movement must never be shown as a weapon firing.
                if (signal != OpSignal.Motion && signal != OpSignal.Flyover)
                {
                    var source = signal == OpSignal.Energy ? BattleIntelCombatSource.Reconnaissance :
                        BattleIntelCombatSource.Acoustic;
                    events = new[] { new BattleIntelCombatEventObservation(ReportId(west, 3, tick),
                        BattleIntelCombatEventKind.LaunchObserved, BattleIntelCombatLocation.InArea(estimate),
                        turn, phase, source, turn, phase) };
                }
            }

            // Radar is resolved at the end of movement. A reflected pulse or
            // a bearing to a transmitting station is not a weapon launch.
            if (home.Sensors.Echo)
            {
                signal = OpSignal.Radar;
                estimate = Locate(west, previous, enemy.X, signal);
            }
            else if (home.Sensors.Radar && enemy.Sensors.Pulse &&
                Math.Abs(home.X - enemy.X) <= OperationHull.InterceptRange &&
                signal is not (OpSignal.Energy or OpSignal.Flyover))
            {
                signal = OpSignal.Emission;
                estimate = Locate(west, previous, enemy.X, signal);
            }
            if (visual)
            {
                var outline = new BattleGeometry(enemy.HullWidth, enemy.HullHeight,
                    west ? BattleFacing.Left : BattleFacing.Right);
                contacts = new[] { new BattleIntelContact(west ? _eastId : _westId,
                    new BattlePosition(enemy.X, HullBase), turn, phase, outline) };
                signal = OpSignal.Optical;
            }
            else if (signal != OpSignal.None)
            {
                bool scan = signal is OpSignal.Flyover or OpSignal.Energy or OpSignal.Radar or OpSignal.Emission;
                areas = new[] { new BattleIntelAreaObservation(ReportId(west, 2), estimate, turn, phase,
                    scan ? BattleIntelAreaSource.Reconnaissance : BattleIntelAreaSource.Acoustic) };
            }
            else if (previous.MinX.HasValue && previous.Age < OpField.ContactMemory)
            {
                // Memory advances from a disclosed centre even if the hidden
                // battery has subsequently reversed or stopped behind smoke.
                var expanded = Bounds(Math.Max(_min, previous.MinX.Value - Growth),
                    Math.Min(_max, previous.MaxX.Value + Growth));
                var last = previous.Area;
                areas = new[] { new BattleIntelAreaObservation(ReportId(west, 2), expanded,
                    last?.ObservedTurnNumber ?? previous.Snapshot.TurnNumber,
                    last?.ObservedActionPhase ?? previous.Snapshot.ActionPhase,
                    last?.Source ?? BattleIntelAreaSource.Visual) };
                age = previous.Age + 1;
                signal = previous.Signal;
            }

            var survey = home.Sensors.Survey ?? previous.Survey;
            var structures = previous.Snapshot.Structures;
            if (home.Sensors.Survey != null)
                structures = new[] { BattleIntelStructureObservation.FromBattle(west ? _eastId : _westId,
                    survey.Plan, BattleIntelStructureSource.TacticalScanner, turn, phase) };
            decimal radius = home.Sensors.Tactical ? home.Sensors.PatrolSight(own.Mission) : OpField.PatrolSight;
            var snapshot = new BattleIntelSnapshot(previous.Snapshot.ObserverSideId, turn, phase,
                contacts, areas, Array.Empty<BattleIntelThreatObservation>(), events, structures);
            return new RangeIntelView(snapshot, tick, age, own, enemyScout, bridgeWork, home.Sight * OpField.HullSight / Sight,
                ownReport ? own.Work : 0, signal, smoke, online, ownReport, destroyed, survey,
                own.Recovering ? 0 : home.Sight * radius / Sight,
                home.FieldOps && previous.EnemyPatrolX.HasValue && previous.EnemyMission == enemyScout?.Mission);
        }

        // Simultaneous discharges generate one observation per side and phase.
        // Energy requires a working receiver. A light gun has limited acoustic reach.
        private static OpSignal Detect(RangeIntelInput home, RangeIntelInput enemy, decimal distance)
        {
            var signals = enemy.Signal;
            if ((signals & OpSignal.Flyover) != 0) return OpSignal.Flyover;
            if ((signals & OpSignal.Energy) != 0 && home.Scanner && distance <= OpField.ThermalRadius)
                return OpSignal.Energy;
            if (enemy.Fired || (signals & OpSignal.Artillery) != 0) return OpSignal.Artillery;
            if ((signals & OpSignal.Light) != 0 && distance <= OpField.LightRadius) return OpSignal.Light;
            if ((signals & OpSignal.Motion) != 0 && (distance <= OpField.MovementRadius ||
                home.Sensors.Radar && Math.Abs(home.X - (enemy.LaunchX ?? enemy.X)) <= 900m))
                return OpSignal.Motion;
            return OpSignal.None;
        }

        private BattleBounds Locate(bool west, RangeIntelView previous, decimal x, OpSignal signal)
        {
            (decimal first, decimal floor) = signal switch
            {
                OpSignal.Flyover => (110m, 100m),
                OpSignal.Radar => (200m, 100m),
                OpSignal.Emission => (380m, 160m),
                OpSignal.Energy => (230m, 130m),
                OpSignal.Artillery => (640m, 160m),
                OpSignal.Light => (840m, 520m),
                _ => (1000m, 820m)
            };

            // Use a quantised bearing. A precise point plus a public offset
            // would disclose the true centre to a viewer subtracting that offset.
            decimal width = first;
            if (previous.MinX.HasValue && previous.Age < RecentTicks)
            {
                decimal span = previous.MaxX.Value - previous.MinX.Value;
                decimal factor = previous.Signal == signal ? .60m : .80m;
                width = Math.Clamp(decimal.Ceiling(span * factor / 10m) * 10m, floor, first);
            }
            var bin = Measure(west, x, width * .75m);
            decimal centre = (bin.Min.X + bin.Max.X) / 2m;
            decimal lo = Math.Clamp(centre - width / 2m, _min, _max - width);
            // A weak noise cue must not erase a better, still compatible fix.
            if (previous.MinX.HasValue && previous.Age < RecentTicks)
            {
                decimal a = Math.Max(_min, previous.MinX.Value - Growth);
                decimal b = Math.Min(_max, previous.MaxX.Value + Growth);
                if (b - a < width && a >= lo && b <= lo + width)
                    return Bounds(a, b);
            }
            return Bounds(lo, lo + width);
        }
    }
}
