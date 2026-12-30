using System;
using System.Linq;

namespace BastionMarch.Simulation.Bastions
{
    public enum ConvoyRoute { Road, Quarry, Scree, Rift }
    public enum RouteDenial { None, Stations, Terrain, Gap, InCombat, Fuel }

    /// <summary>Provisional service speeds in world units per time unit.
    /// No strategic clock is advanced by a route survey or a viewing session.</summary>
    public static class ConvoyMobility
    {
        public const decimal GapStart = 198;
        public const decimal GapWidth = 14;
        public const decimal FieldApproach = 10;

        public static decimal Cruise(MarchChassis chassis) => chassis switch
        {
            MarchChassis.Tracked => 7.5m,
            MarchChassis.Wheeled => 9.5m,
            MarchChassis.Walking => 8.53m,
            MarchChassis.Gravity => 3.75m,
            _ => throw new ArgumentOutOfRangeException(nameof(chassis))
        };

        public static decimal Clearance(MarchChassis chassis) => chassis switch
        {
            MarchChassis.Tracked => FirstMarchRoad.Clearance,
            MarchChassis.Wheeled => 2.75m,
            MarchChassis.Walking => 3.60m,
            MarchChassis.Gravity => 2.35m,
            _ => throw new ArgumentOutOfRangeException(nameof(chassis))
        };

        public static ConvoyRoute Limit(MarchChassis chassis) => chassis switch
        {
            MarchChassis.Wheeled => ConvoyRoute.Road,
            MarchChassis.Tracked => ConvoyRoute.Quarry,
            MarchChassis.Walking => ConvoyRoute.Scree,
            MarchChassis.Gravity => ConvoyRoute.Rift,
            _ => throw new ArgumentOutOfRangeException(nameof(chassis))
        };

        public static RouteDenial Check(MarchChassis chassis, ConvoyRoute route, bool inCombat,
            decimal gapWidth = GapWidth)
        {
            if (route < ConvoyRoute.Road || route > ConvoyRoute.Rift)
                throw new ArgumentOutOfRangeException(nameof(route));
            if (route == ConvoyRoute.Rift)
            {
                if (chassis != MarchChassis.Gravity || gapWidth <= 0 || gapWidth > GapWidth)
                    return RouteDenial.Gap;
                if (inCombat) return RouteDenial.InCombat;
            }
            return route > Limit(chassis) ? RouteDenial.Terrain : RouteDenial.None;
        }

        public static decimal Speed(MarchChassis chassis, ConvoyRoute route)
        {
            decimal factor = route switch
            {
                ConvoyRoute.Road => 1m,
                ConvoyRoute.Quarry => .91m,
                ConvoyRoute.Scree => .85m,
                ConvoyRoute.Rift => .90m,
                _ => throw new ArgumentOutOfRangeException(nameof(route))
            };
            return Cruise(chassis) * factor;
        }
    }

    /// <summary>One read-only transit estimate. Boost starts before the bow
    /// leaves solid ground and lasts until the trailing edge has cleared the gap.</summary>
    public sealed class ConvoySurvey
    {
        public MarchChassis Chassis { get; }
        public ConvoyRoute Route { get; }
        public RouteDenial Denial { get; }
        public bool Allowed => Denial == RouteDenial.None;
        public decimal Speed { get; }
        public int FuelRate { get; }
        public int RouteFuel { get; }
        public int RoadRange { get; }
        public int LoadLimitKg { get; }
        public int DriveCount { get; }
        public long Generation { get; }
        private readonly long _normalTraction, _normalServices;
        public const decimal BeginBoost = ConvoyMobility.GapStart - 2*FirstMarchRoad.HalfWidth - ConvoyMobility.FieldApproach;
        public const decimal EndBoost = ConvoyMobility.GapStart + ConvoyMobility.GapWidth + ConvoyMobility.FieldApproach;

        public ConvoySurvey(FirstMarchBattery battery, ConvoyRoute route, bool inCombat = false)
        {
            if (battery == null) throw new ArgumentNullException(nameof(battery));
            var state = battery.Assess();
            Chassis = battery.Chassis;
            Route = route;
            DriveCount = battery.Drives.Count;
            var power = state.Design.Power;
            Generation = state.HasPower ? power.GrossPowerGeneration : 0;
            if (Generation > 0)
            {
                _normalTraction = power.Allocations.Where(a => battery.Drives.Any(d => d.Id == a.ModuleId))
                    .Sum(a => a.GrantedDemand);
                _normalServices = power.TotalGrantedDemand - _normalTraction;
            }
            FuelRate = battery.FuelPerTurn;
            LoadLimitKg = (int)(state.AvailableHorsePower * FirstMarchBattery.KilogramsPerHorsePower);
            Speed = ConvoyMobility.Speed(Chassis, route);
            if (state.CanMarch && FuelRate > 0)
                RoadRange = (int)(battery.FuelUnits * ConvoyMobility.Cruise(Chassis) / FuelRate);
            Denial = ConvoyMobility.Check(Chassis, route, inCombat);
            if (Denial != RouteDenial.None) return;
            if (!state.CanMarch)
            {
                Denial = state.HasFuel ? RouteDenial.Stations : RouteDenial.Fuel;
                return;
            }
            // Field saturation draws fuel at an extra half of the traction rate.
            decimal extra = route == ConvoyRoute.Rift
                ? (EndBoost - BeginBoost) * battery.FuelPerDrive * DriveCount / 2m : 0;
            RouteFuel = (int)Math.Ceiling((FirstMarchRoad.End * FuelRate + extra) / Speed);
            if (RouteFuel > battery.FuelUnits) Denial = RouteDenial.Fuel;
        }

        public bool AllPowerToDrive(decimal rear) => Allowed && Route == ConvoyRoute.Rift &&
            rear >= BeginBoost && rear <= EndBoost;

        public long Traction(decimal rear) => AllPowerToDrive(rear) ? Generation : _normalTraction;
        public long Services(decimal rear) => AllPowerToDrive(rear) ? 0 : _normalServices;
        public long Reserve(decimal rear) => Generation - Traction(rear) - Services(rear);

        public decimal FieldStrength(decimal rear)
        {
            if (!AllPowerToDrive(rear)) return 0;
            decimal t = Math.Min(1, Math.Min(rear - BeginBoost, EndBoost - rear) / ConvoyMobility.FieldApproach);
            return t*t*(3-2*t);
        }
    }
}
