using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    public enum MarchOrder { Hold, Forward, Reverse }
    public enum MarchRestriction { None, Boundary, Terrain, Occupied, Stations, Fuel, Withdrawal }

    public readonly struct MarchStep
    {
        public decimal Start { get; }
        public decimal End { get; }
        public decimal InitialSpeed { get; }
        public decimal FinalSpeed { get; }
        public int Fuel { get; }
        public MarchRestriction Restriction { get; }
        internal BattleSpace Space { get; }

        internal MarchStep(FirstMarchScenario scenario, decimal end, decimal speed, int fuel,
            MarchRestriction restriction, BattleSpace space)
        {
            Start = scenario.Distance;
            InitialSpeed = scenario.Speed;
            End = end;
            FinalSpeed = speed;
            Fuel = fuel;
            Restriction = restriction;
            Space = space;
        }
    }

    /// <summary>One mobile battery on a surveyed test route. There is no combat
    /// turn running concurrently. A phase commits movement, fuel and watch once.</summary>
    public sealed class FirstMarchScenario
    {
        public const decimal WithdrawalSpeed = 1.25m;
        public const decimal CruiseSpeed = 7.5m;
        private const decimal Braking = 2.4m;

        public FirstMarchBattery Battery { get; }
        public FirstMarchCrew Crew { get; }
        public FirstMarchRoad Road { get; private set; }
        public HabitationPlan Habitation { get; private set; }
        public BattleSpace Space { get; private set; }
        public int Phase { get; private set; }
        public decimal Distance { get; private set; }
        public decimal Speed { get; private set; }
        public MarchStep Last { get; private set; }
        public GridPosition? Removed { get; private set; }

        public FirstMarchScenario(FirstMarchRoad road = null)
            : this(MarchChassis.Tracked, road) { }

        public FirstMarchScenario(MarchChassis chassis, FirstMarchRoad road = null, bool convoy = false)
        {
            Battery = FirstMarchBattery.Create(chassis, convoy);
            Road = road?.WithTracks(Battery) ?? new FirstMarchRoad(chassis, chassis == MarchChassis.Wheeled
                ? ConvoyRoute.Road : ConvoyRoute.Quarry);
            Crew = new FirstMarchCrew(Battery);
            Habitation = HabitationPlan.Create(Battery.Hull, true);
            Guid side = Guid.NewGuid();
            var vehicle = BattleParticipant.FromBastion(Battery.Hull, side,
                new BattlePosition(FirstMarchRoad.HalfWidth, Road.At(0).DeckY),
                new BattleGeometry(48, 8, BattleFacing.Right)).WithMovementLimits(new BattleMovementLimits(12, 12, 2));
            var depot = BattleParticipant.FromStationaryBase(new Bastion("Depot", 8, 2), side,
                new BattlePosition(455, Road.Height(455)), new BattleGeometry(24, 4, BattleFacing.Left));
            Space = new BattleSpace(new[] { vehicle, depot });
        }

        // Test a single omission at rest. A damaged or jury-rigged vehicle
        // cannot use the demonstration rack to bypass emergency repairs.
        public bool TryRefit(GridPosition cell)
        {
            if (Battery.Convoy || Crew.InBattle || Speed != 0 ||
                Battery.Hull.Modules.Any(m => Crew.IsFailed(m) || Crew.IsPatched(m)))
                return false;
            var oldTracks = Battery.Drives.Count;
            if (Removed.HasValue)
            {
                if (!Battery.TryRestore(Removed.Value)) return false;
                Removed = null;
            }
            else
            {
                if (!Battery.TryRemove(cell)) return false;
                Removed = cell;
            }
            Crew.Refresh();
            if (Battery.Drives.Count != oldTracks)
            {
                decimal oldHeight = Road.At(Distance).DeckY;
                Road = Road.WithTracks(Battery);
                decimal dy = Road.At(Distance).DeckY - oldHeight;
                if (dy != 0)
                    Space = BattleMovementBatch.Prepare(Space,
                        new[] { new BattleMoveRequest(Battery.Hull.Id, 0, dy) }).Space;
            }
            Habitation = HabitationPlan.Create(Battery.Hull, true, Habitation.Capture());
            return true;
        }

        private MarchRestriction Check(MarchOrder order, FirstMarchReadiness status)
        {
            if (order == MarchOrder.Hold) return MarchRestriction.None;
            if (ConvoyMobility.Check(Battery.Chassis, Road.Route, true) != RouteDenial.None)
                return MarchRestriction.Terrain;
            if (order == MarchOrder.Forward && Distance >= FirstMarchRoad.End ||
                order == MarchOrder.Reverse && Distance <= 0) return MarchRestriction.Boundary;
            if (!status.HasFuel) return MarchRestriction.Fuel;
            if (!status.CanMarch) return MarchRestriction.Stations;
            return MarchRestriction.None;
        }

        public MarchStep Preview(MarchOrder order)
        {
            if (order != MarchOrder.Hold && order != MarchOrder.Forward && order != MarchOrder.Reverse)
                throw new ArgumentOutOfRangeException(nameof(order));

            var status = Crew.Assess();
            var restriction = Check(order, status);
            int direction = order == MarchOrder.Forward ? 1 : -1;
            decimal speed = Math.Abs(Speed);
            decimal remaining = direction > 0 ? FirstMarchRoad.End - Distance : Distance;
            // Do not reverse through zero in the same phase. Anticipate the
            // terminal brake using the distance needed after the present step.
            bool motor = order != MarchOrder.Hold && restriction == MarchRestriction.None &&
                Speed * direction >= 0;
            decimal next;
            if (motor)
            {
                decimal thrust = status.AvailableHorsePower * FirstMarchBattery.KilogramsPerHorsePower /
                    Battery.LoadedMassKg;
                decimal grade = Road.At(Distance).Grade * direction;
                decimal cruise = ConvoyMobility.Cruise(Battery.Chassis);
                decimal cap = Crew.SlowOnly ? WithdrawalSpeed :
                    cruise * (direction > 0 ? 1m : .56m) * Math.Min(1, thrust) * (1 - 1.8m * grade);
                decimal gain = Math.Max(.25m, 1.12m * thrust - 5m * grade);
                decimal target = Math.Max(speed - Braking, Math.Min(cap, speed + gain));
                // Exact discrete stopping envelope. After this phase and n full
                // brake phases, one last partial brake must still fit the route.
                for (int n = 0; n * Braking < target; n++)
                {
                    decimal limit = (remaining - speed / 2) / (n + 1) + Braking * n / 2;
                    target = Math.Min(target, Math.Max(0, limit));
                }
                if (target < speed && target < cap) motor = false;
                next = direction * target;
            }
            else
                next = Math.Sign(Speed) * Math.Max(0, speed - Braking);

            decimal end = Distance + (Speed + next) / 2;
            if (end <= .0000001m || end >= FirstMarchRoad.End - .0000001m)
            {
                end = end < 1 ? 0 : FirstMarchRoad.End;
                next = 0;
            }
            MarchStep Stop(MarchRestriction reason) => new(this, Distance, 0, 0, reason, Space);
            if (end == Distance) return Stop(restriction);
            if (!Road.Passable(Distance, end)) return Stop(MarchRestriction.Terrain);
            var delta = new BattleMoveRequest(Battery.Hull.Id, end - Distance,
                Road.At(end).DeckY - Road.At(Distance).DeckY);
            var move = BattleMovementBatch.Prepare(Space, new[] { delta });
            if (!move.IsSuccess || !FirstMarchRoad.KeepsSeparation(Space, move.Space, 2))
                return Stop(MarchRestriction.Occupied);
            return new MarchStep(this, end, next, motor ? status.FuelPerPhase : 0, restriction, move.Space);
        }

        public bool TryAdvance(int token, MarchOrder order)
        {
            if (Battery.Convoy || Crew.InBattle || token <= 0 || token != Phase + 1) return false;
            Battery.Hull.EnsureTurnSessionAvailable();
            MarchStep step = Preview(order);
            if (step.Fuel > 0 && !Battery.TryConsumeFuel(step.Fuel)) return false;
            Crew.AdvancePhase();
            Distance = step.End;
            Speed = step.FinalSpeed;
            Space = step.Space;
            Last = step;
            Phase = token;
            return true;
        }
    }
}
