using System;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleBoundaryContactKind
    {
        None,
        Crossing,
        Touch,
        CollinearOverlap
    }

    /// <summary>Geometric contact only; fractions follow the finite trajectory.</summary>
    public readonly struct BattleBoundaryContact
    {
        public BattleBoundaryContactKind Kind { get; }
        public decimal EntryFraction { get; }
        public decimal ExitFraction { get; }
        public BattlePosition EntryPoint { get; }
        public BattlePosition ExitPoint { get; }

        internal BattleBoundaryContact(BattleBoundaryContactKind kind, decimal entryFraction,
            decimal exitFraction, BattlePosition entryPoint, BattlePosition exitPoint)
        {
            Kind = kind;
            EntryFraction = entryFraction;
            ExitFraction = exitFraction;
            EntryPoint = entryPoint;
            ExitPoint = exitPoint;
        }
    }

    /// <summary>
    /// Finite segment against an axis-aligned protective boundary. Inclusive
    /// endpoints, no epsilon, no topology or damage policy. Decimal arithmetic
    /// may round interpolated coordinates; overflow is not treated as a miss.
    /// </summary>
    public static class BattleBoundaryIntersection
    {
        public static bool TryIntersect(BattlePosition start, BattlePosition end,
            BattleBoundarySegment boundary, out BattleBoundaryContact contact)
        {
            if (!boundary.IsValid)
                throw new ArgumentException("Invalid boundary segment.", nameof(boundary));

            contact = default;
            bool vertical = boundary.Start.X == boundary.End.X;
            decimal fixedCoordinate = Normal(boundary.Start, vertical);
            decimal min = Math.Min(Along(boundary.Start, vertical), Along(boundary.End, vertical));
            decimal max = Math.Max(Along(boundary.Start, vertical), Along(boundary.End, vertical));
            decimal a = Normal(start, vertical);
            decimal b = Normal(end, vertical);
            decimal u = Along(start, vertical);
            decimal v = Along(end, vertical);

            if (a == fixedCoordinate && b == fixedCoordinate)
                return TryCollinear(u, v, min, max, fixedCoordinate, vertical, out contact);

            if ((a < fixedCoordinate && b < fixedCoordinate) ||
                (a > fixedCoordinate && b > fixedCoordinate))
                return false;

            decimal t = Fraction(a, b, fixedCoordinate);
            decimal along = Interpolate(u, v, t);
            if (along < min || along > max)
                return false;

            var point = Point(fixedCoordinate, along, vertical);
            var kind = a == fixedCoordinate || b == fixedCoordinate || along == min || along == max
                ? BattleBoundaryContactKind.Touch : BattleBoundaryContactKind.Crossing;
            contact = new BattleBoundaryContact(kind, t, t, point, point);
            return true;
        }

        private static bool TryCollinear(decimal u, decimal v, decimal min, decimal max,
            decimal fixedCoordinate, bool vertical, out BattleBoundaryContact contact)
        {
            contact = default;
            decimal low = Math.Max(Math.Min(u, v), min);
            decimal high = Math.Min(Math.Max(u, v), max);
            if (low > high)
                return false;

            decimal entry = u <= v ? low : high;
            decimal exit = u <= v ? high : low;
            decimal t0 = u == v ? 0m : Fraction(u, v, entry);
            decimal t1 = u == v ? 0m : Fraction(u, v, exit);
            if (low < high && t0 >= t1)
                throw new ArithmeticException("Contact interval cannot be represented as trajectory fractions.");

            var kind = low == high ? BattleBoundaryContactKind.Touch : BattleBoundaryContactKind.CollinearOverlap;
            contact = new BattleBoundaryContact(kind, t0, t1, Point(fixedCoordinate, entry, vertical),
                Point(fixedCoordinate, exit, vertical));
            return true;
        }

        private static decimal Fraction(decimal start, decimal end, decimal coordinate)
        {
            if (coordinate == start) return 0m;
            if (coordinate == end) return 1m;
            decimal fraction = (coordinate - start) / (end - start);
            if (fraction <= 0m || fraction >= 1m)
                throw new ArithmeticException("Interior contact fraction cannot be represented.");
            return fraction;
        }

        private static decimal Interpolate(decimal start, decimal end, decimal fraction)
        {
            if (fraction == 0m) return start;
            if (fraction == 1m) return end;
            // Opposite signs could overflow when taking the difference.
            return (start >= 0m) == (end >= 0m)
                ? start + (end - start) * fraction
                : start * (1m - fraction) + end * fraction;
        }

        private static decimal Normal(BattlePosition point, bool vertical) => vertical ? point.X : point.Y;
        private static decimal Along(BattlePosition point, bool vertical) => vertical ? point.Y : point.X;
        private static BattlePosition Point(decimal normal, decimal along, bool vertical) =>
            vertical ? new BattlePosition(normal, along) : new BattlePosition(along, normal);
    }
}
