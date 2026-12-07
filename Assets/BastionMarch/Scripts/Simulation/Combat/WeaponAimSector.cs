using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable nominal aiming sector in the longitudinal/vertical battle plane.
    /// Zero degrees points towards the bow; positive angles point upwards.
    /// This does not determine the ballistic launch tangent or hull occlusion.
    /// </summary>
    public sealed class WeaponAimSector
    {
        public decimal CenterDegrees { get; }
        public decimal HalfWidthDegrees { get; }

        public WeaponAimSector(decimal centerDegrees, decimal halfWidthDegrees)
        {
            if (centerDegrees < -180m || centerDegrees > 180m)
                throw new ArgumentOutOfRangeException(nameof(centerDegrees));
            if (halfWidthDegrees < 0m || halfWidthDegrees > 180m)
                throw new ArgumentOutOfRangeException(nameof(halfWidthDegrees));

            CenterDegrees = centerDegrees;
            HalfWidthDegrees = halfWidthDegrees;
        }

        public bool ContainsDirection(BattlePosition launch, BattlePosition point, BattleFacing facing)
        {
            if (facing != BattleFacing.Left && facing != BattleFacing.Right)
                throw new ArgumentOutOfRangeException(nameof(facing));

            double dx = Difference(point.X, launch.X);
            double dy = Difference(point.Y, launch.Y);
            if (dx == 0d && dy == 0d)
                return false;

            if (facing == BattleFacing.Left)
                dx = -dx;

            double angle = Math.Atan2(dy, dx) * (180d / Math.PI);
            double difference = Math.Abs(angle - (double)CenterDegrees);
            difference = Math.Min(difference, 360d - difference);

            // Allow rounding at the inclusive angular boundary.
            const double toleranceDegrees = 1e-9;
            return difference <= (double)HalfWidthDegrees + toleranceDegrees;
        }

        private static double Difference(decimal left, decimal right)
        {
            // Preserve small offsets on the same side of zero without risking
            // decimal overflow for coordinates on opposite extremes.
            if ((left >= 0m) == (right >= 0m))
                return (double)(left - right);
            return (double)left - (double)right;
        }
    }
}
