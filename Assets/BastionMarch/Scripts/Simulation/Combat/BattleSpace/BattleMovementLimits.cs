using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Explicit prototype displacement limits per action phase.
    /// Scenario envelope; runtime propulsion may reduce these limits.
    /// </summary>
    public sealed class BattleMovementLimits
    {
        public decimal MaxForward { get; }
        public decimal MaxReverse { get; }
        public decimal MaxVertical { get; }

        public BattleMovementLimits(decimal maxForward, decimal maxReverse, decimal maxVertical)
        {
            if (maxForward < 0m)
                throw new ArgumentOutOfRangeException(nameof(maxForward));

            if (maxReverse < 0m)
                throw new ArgumentOutOfRangeException(nameof(maxReverse));

            if (maxVertical < 0m)
                throw new ArgumentOutOfRangeException(nameof(maxVertical));

            MaxForward = maxForward;
            MaxReverse = maxReverse;
            MaxVertical = maxVertical;
        }

        internal BattleMovementLimits Scale(decimal ratio)
        {
            return new BattleMovementLimits(MaxForward * ratio, MaxReverse * ratio, MaxVertical * ratio);
        }

        internal bool Allows(BattleMoveRequest request)
        {
            return request.LongitudinalDelta >= -MaxReverse && request.LongitudinalDelta <= MaxForward &&
                   request.VerticalDelta >= -MaxVertical && request.VerticalDelta <= MaxVertical;
        }
    }
}
