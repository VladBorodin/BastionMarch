using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Axis-aligned rectangular area in one coordinate space.</summary>
    public readonly struct BattleBounds
    {
        public BattlePosition Min { get; }
        public BattlePosition Max { get; }

        public BattleBounds(BattlePosition min, BattlePosition max)
        {
            if (max.X <= min.X || max.Y <= min.Y)
                throw new ArgumentException("Bounds must have positive dimensions.", nameof(max));

            Min = min;
            Max = max;
        }

        public bool Contains(BattlePosition point)
        {
            return point.X >= Min.X && point.X <= Max.X &&
                   point.Y >= Min.Y && point.Y <= Max.Y;
        }
    }
}
