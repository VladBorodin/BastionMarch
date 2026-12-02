using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Continuous position in the shared longitudinal/vertical battle plane.
    /// Coordinates are game-space units, independent of the screen and module grid.
    /// Y is relative to the battle datum, not height above local terrain.
    /// </summary>
    public readonly struct BattlePosition : IEquatable<BattlePosition>
    {
        public decimal X { get; }
        public decimal Y { get; }

        public BattlePosition(decimal x, decimal y)
        {
            X = x;
            Y = y;
        }

        public double DistanceTo(BattlePosition other)
        {
            double dx = Difference(X, other.X);
            double dy = Difference(Y, other.Y);

            return Math.Sqrt(dx * dx + dy * dy);
        }

        private static double Difference(decimal left, decimal right)
        {
            // Subtract in decimal first where safe, preserving small offsets.
            // Opposite signs could overflow decimal at the extremes.
            if ((left >= 0m) == (right >= 0m))
                return (double)(left - right);

            return (double)left - (double)right;
        }

        public bool Equals(BattlePosition other) => X == other.X && Y == other.Y;

        public override bool Equals(object obj) => obj is BattlePosition other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (X.GetHashCode() * 397) ^ Y.GetHashCode();
            }
        }

        public static bool operator ==(BattlePosition left, BattlePosition right) => left.Equals(right);

        public static bool operator !=(BattlePosition left, BattlePosition right) => !left.Equals(right);
    }
}
