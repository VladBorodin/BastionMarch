using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Nominal geometry only. Null checks mean unavailable, not passed.
    /// A target area uses the nearest point, not its center or its entire coverage.</summary>
    public sealed class BattleNominalAimAssessment
    {
        public BattlePosition AimPoint { get; }
        public double Distance { get; }
        public decimal? MaximumRange { get; }
        public bool? IsWithinRange { get; }
        public bool? IsWithinSector { get; }

        private BattleNominalAimAssessment(BattlePosition launch, BattlePosition point,
            BattleFacing facing, WeaponDeliveryProfile delivery, WeaponAimSector sector)
        {
            AimPoint = point;
            Distance = launch.DistanceTo(point);
            MaximumRange = delivery?.MaximumRange;
            if (delivery != null)
                IsWithinRange = Distance <= (double)delivery.MaximumRange;
            if (sector != null)
                IsWithinSector = sector.ContainsDirection(launch, point, facing);
        }

        public static BattleNominalAimAssessment Assess(BattlePosition launch,
            BattlePosition? point, BattleBounds? area, BattleFacing facing,
            WeaponDeliveryProfile delivery, WeaponAimSector sector)
        {
            if (point.HasValue == area.HasValue)
                throw new ArgumentException("Supply exactly one nominal point or area.");
            if (facing != BattleFacing.Left && facing != BattleFacing.Right)
                throw new ArgumentOutOfRangeException(nameof(facing));

            return new BattleNominalAimAssessment(launch,
                BattleAimGeometry.SelectNominalPoint(launch, point, area), facing, delivery, sector);
        }
    }

    /// <summary>Shared nominal geometry policy for assessment and disclosed forecasts.</summary>
    internal static class BattleAimGeometry
    {
        internal static BattlePosition SelectNominalPoint(BattlePosition launch,
            BattlePosition? point, BattleBounds? area)
        {
            if (point.HasValue)
                return point.Value;

            // The nearest point is a conservative prototype policy, not coverage.
            var bounds = area.Value;
            return new BattlePosition(
                Math.Max(bounds.Min.X, Math.Min(bounds.Max.X, launch.X)),
                Math.Max(bounds.Min.Y, Math.Min(bounds.Max.Y, launch.Y)));
        }
    }
}
