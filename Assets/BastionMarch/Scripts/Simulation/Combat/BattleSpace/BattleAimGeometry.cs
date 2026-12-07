using System;

namespace BastionMarch.Simulation.Combat
{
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
