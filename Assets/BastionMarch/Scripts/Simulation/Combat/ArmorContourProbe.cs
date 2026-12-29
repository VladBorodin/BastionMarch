using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum ArmorContourContact { Miss, Crossing, Touch, Collinear, PreviewUnavailable, GeometryInvalid }

    /// <summary>
    /// First contact with a proposed profile, in continuous local cell coordinates.
    /// No damage, armor choice, RNG, extrapolation or mutation of the battle.
    /// </summary>
    public sealed class ArmorContourProbe
    {
        public ArmorContourContact Contact { get; }
        public decimal? Fraction { get; }
        public ArmorContourPanel Panel { get; }
        public double? AngleFromNormalDegrees { get; }
        public ArmorExteriorContactDirection? Direction { get; }

        private ArmorContourProbe(ArmorContourContact contact, decimal? fraction = null,
            ArmorContourPanel panel = null, double? angle = null, ArmorExteriorContactDirection? direction = null)
        {
            Contact = contact;
            Fraction = fraction;
            Panel = panel;
            AngleFromNormalDegrees = angle;
            Direction = direction;
        }

        public static ArmorContourProbe Trace(BastionArmorContour contour,
            decimal startX, decimal startY, decimal endX, decimal endY, decimal cellWidth, decimal deckHeight)
        {
            if (contour == null)
                throw new ArgumentNullException(nameof(contour));
            if (cellWidth <= 0m)
                throw new ArgumentOutOfRangeException(nameof(cellWidth));
            if (deckHeight <= 0m)
                throw new ArgumentOutOfRangeException(nameof(deckHeight));
            if (contour.Panels.Count == 0)
                return new ArmorContourProbe(ArmorContourContact.PreviewUnavailable);
            if (startX == endX && startY == endY)
                return new ArmorContourProbe(ArmorContourContact.GeometryInvalid);

            try
            {
                var best = new ArmorContourProbe(ArmorContourContact.Miss);
                decimal dx = endX - startX, dy = endY - startY;
                foreach (var panel in contour.Panels)
                {
                    decimal px = panel.X1 - startX, py = panel.Y1 - startY;
                    decimal sx = panel.X2 - panel.X1, sy = panel.Y2 - panel.Y1;
                    decimal determinant = dx * sy - dy * sx;
                    decimal along = px * dy - py * dx;
                    if (determinant == 0m)
                    {
                        if (along != 0m)
                            continue;
                        decimal a = dx != 0m ? px / dx : py / dy;
                        decimal b = dx != 0m ? (px + sx) / dx : (py + sy) / dy;
                        decimal from = Math.Max(0m, Math.Min(a, b));
                        decimal to = Math.Min(1m, Math.Max(a, b));
                        if (from <= to && (!best.Fraction.HasValue || from <= best.Fraction.Value))
                        {
                            if (from < to)
                                best = new ArmorContourProbe(ArmorContourContact.Collinear, from);
                            else if (best.Contact != ArmorContourContact.Collinear || from < best.Fraction)
                                best = new ArmorContourProbe(ArmorContourContact.Touch, from);
                        }
                        continue;
                    }

                    decimal fraction = (px * sy - py * sx) / determinant;
                    decimal offset = along / determinant;
                    if (fraction < 0m || fraction > 1m || offset < 0m || offset > 1m || fraction > best.Fraction)
                        continue;

                    // A seam, an endpoint or a tie cannot pick one of two armor normals.
                    if (offset == 0m || offset == 1m || fraction == 0m || fraction == 1m || fraction == best.Fraction)
                    {
                        if (fraction != best.Fraction || best.Contact != ArmorContourContact.Collinear)
                            best = new ArmorContourProbe(ArmorContourContact.Touch, fraction);
                        continue;
                    }

                    // Dot and cross products must be measured after applying the deck aspect ratio.
                    double w = (double)cellWidth, h = (double)deckHeight;
                    double dot = (double)dx * (double)sx * w * w + (double)dy * (double)sy * h * h;
                    double cross = (double)determinant * w * h;
                    double angle = Math.Atan2(Math.Abs(dot), Math.Abs(cross)) * 180.0 / Math.PI;
                    best = new ArmorContourProbe(ArmorContourContact.Crossing, fraction, panel, angle,
                        determinant > 0m ? ArmorExteriorContactDirection.Inward : ArmorExteriorContactDirection.Outward);
                }
                return best;
            }
            catch (ArithmeticException)
            {
                return new ArmorContourProbe(ArmorContourContact.GeometryInvalid);
            }
        }
    }
}
