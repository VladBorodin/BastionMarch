using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A proposed unobstructed path segment, not a contact or damage result.</summary>
    public sealed class BattleDeliverySegment
    {
        public BattleFireExecutionRecord Launch { get; }
        public BattlePosition Start { get; }
        public BattlePosition End { get; }
        public bool IsLaunchSegment { get; }
        public BattleSourcePortExitHistory PortExitHistory { get; }

        internal BattleDeliverySegment(BattleFireExecutionRecord launch, BattlePosition start, BattlePosition end, bool isLaunchSegment,
            BattleSourcePortExitHistory portExitHistory = null)
        {
            Launch = launch ?? throw new ArgumentNullException(nameof(launch));
            Start = start;
            End = end;
            IsLaunchSegment = isLaunchSegment;
            PortExitHistory = portExitHistory;
        }

        internal static void GetDirectionComponents(double angle, out decimal x, out decimal y)
        {
            // Exact cardinal directions avoid tiny perpendicular drift.
            if (angle == 0d) { x = 1m; y = 0m; }
            else if (angle == 90d) { x = 0m; y = 1m; }
            else if (angle == -90d) { x = 0m; y = -1m; }
            else if (angle == -180d) { x = -1m; y = 0m; }
            else
            {
                double radians = angle * (Math.PI / 180d);
                x = (decimal)Math.Cos(radians);
                y = (decimal)Math.Sin(radians);
            }
        }

        internal static BattlePosition PositionAt(BattlePosition origin, decimal x, decimal y, decimal distance)
        {
            return new BattlePosition(origin.X + x * distance, origin.Y + y * distance);
        }
    }
}
