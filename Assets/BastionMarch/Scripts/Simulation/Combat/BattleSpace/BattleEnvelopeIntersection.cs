using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Read-only segment/rectangle clipping in the game plane.</summary>
    public static class BattleEnvelopeIntersection
    {
        // Fractions are measured along the entire finite segment, not a ray.
        // Boundaries are inclusive; a tangent is a zero-length contact interval.
        public static bool TryIntersect(BattlePosition start, BattlePosition end,
            BattleBounds bounds, out double entryFraction, out double exitFraction)
        {
            if (bounds.Max.X <= bounds.Min.X || bounds.Max.Y <= bounds.Min.Y)
                throw new ArgumentException("Bounds must have positive dimensions.", nameof(bounds));

            entryFraction = 0d;
            exitFraction = 0d;
            if (start == end)
                return bounds.Contains(start);

            double entry = 0d;
            double exit = 1d;
            if (!ClipAxis(start.X, end.X, bounds.Min.X, bounds.Max.X, ref entry, ref exit) ||
                !ClipAxis(start.Y, end.Y, bounds.Min.Y, bounds.Max.Y, ref entry, ref exit))
                return false;

            entryFraction = entry;
            exitFraction = exit;
            return true;
        }

        private static bool ClipAxis(decimal start, decimal end, decimal min, decimal max,
            ref double entry, ref double exit)
        {
            // Reject a segment wholly outside this slab before taking ratios.
            if ((start < min && end < min) || (start > max && end > max))
                return false;
            if (start == end)
                return true;

            double delta = Difference(end, start);
            if (start < min)
                entry = Math.Max(entry, Difference(min, start) / delta);
            else if (start > max)
                entry = Math.Max(entry, Difference(max, start) / delta);
            if (end < min)
                exit = Math.Min(exit, Difference(min, start) / delta);
            else if (end > max)
                exit = Math.Min(exit, Difference(max, start) / delta);

            return entry <= exit;
        }

        private static double Difference(decimal left, decimal right)
        {
            // Preserve small same-sign offsets and avoid decimal overflow
            // when endpoints lie at opposite extremes of the coordinate space.
            if ((left >= 0m) == (right >= 0m))
                return (double)(left - right);
            return (double)left - (double)right;
        }
    }
}
