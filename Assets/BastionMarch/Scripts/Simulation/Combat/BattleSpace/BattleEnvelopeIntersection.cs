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

            if (start < min)
                entry = Math.Max(entry, Fraction(start, end, min));
            else if (start > max)
                entry = Math.Max(entry, Fraction(start, end, max));
            if (end < min)
                exit = Math.Min(exit, Fraction(start, end, min));
            else if (end > max)
                exit = Math.Min(exit, Fraction(start, end, max));

            return entry <= exit;
        }

        private static double Fraction(decimal start, decimal end, decimal coordinate)
        {
            if (coordinate == start) return 0d;
            if (coordinate == end) return 1d;

            // Match BattleBoundaryIntersection's decimal ratio before converting
            // to the common double ordering key. A direct double division can
            // round a coincident boundary and envelope contact differently.
            try
            {
                decimal fraction = (coordinate - start) / (end - start);
                if (fraction > 0m && fraction < 1m)
                    return (double)fraction;
            }
            catch (OverflowException)
            {
                // Preserve the existing approximate envelope contract for
                // extreme coordinates that cannot use a decimal difference.
            }

            // Also preserve that contract when decimal rounds an interior
            // fraction to an endpoint. This does not certify a narrow-phase hit.
            return Difference(coordinate, start) / Difference(end, start);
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
