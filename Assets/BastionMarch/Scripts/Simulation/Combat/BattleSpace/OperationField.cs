using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    // One-dimensional, public feature of the firing lane. X denotes the centre.
    public readonly struct OpObstacle
    {
        public double X { get; }
        public double Width { get; }
        public double Height { get; }
        public double Left => X - Width * .5;
        public double Right => X + Width * .5;

        internal OpObstacle(double x, double width, double height)
        {
            X = x;
            Width = width;
            Height = height;
        }

        // Sight runs between the observer's eye and the top of the object.
        // Visibility at the endpoints alone is insufficient on a slant.
        internal bool Cuts(double ax, double ay, double bx, double by)
        {
            double lo = Math.Max(Left, Math.Min(ax, bx));
            double hi = Math.Min(Right, Math.Max(ax, bx));
            if (lo > hi) return false;
            if (ax == bx) return Math.Min(ay, by) <= Height;
            double slope = (by - ay) / (bx - ax);
            double x = slope >= 0 ? lo : hi;
            return ay + slope * (x - ax) <= Height;
        }
    }

    /// <summary>The operation strip. Legacy proving grounds use their own dimensions.</summary>
    public static class OpField
    {
        public const int Length = 5000;
        public const int GapWest = Length / 2 - 14;
        public const int GapEast = Length / 2 + 14;
        public const int SmokePhases = 8;
        public const decimal SmokeRadius = 46m;
        public const decimal LightRadius = 800m;
        public const decimal ThermalRadius = 1200m;
        public const decimal MovementRadius = 320m;
        public const decimal HullSight = 260m;
        public const decimal PatrolSight = 425m;
        public const decimal ScoutDetection = 270m;
        public const decimal FragmentRadius = 30m;
        public const int FireMemory = 16;
        public const int ContactMemory = 24;
        public static IReadOnlyList<OpObstacle> Cover { get; } = Array.AsReadOnly(new[]
        {
            // Shallow industrial parapets shelter the approaches to the bridge.
            // Their outer edges stay within the heavy vehicle safety margin.
            new OpObstacle(GapWest - 8, 4, 3.6),
            new OpObstacle(GapEast + 8, 4, 3.6)
        });

        internal static bool ClearSight(decimal from, double eye, decimal to, double height)
        {
            foreach (var cover in Cover)
                if (cover.Cuts((double)from, eye, (double)to, height)) return false;
            return true;
        }
    }

    [Flags]
    public enum OpSignal
    {
        None = 0,
        Motion = 1,
        Light = 2,
        Artillery = 4,
        Energy = 8,
        Flyover = 16,
        Optical = 32,
        // Receiver-only evidence. These are not weapon signatures.
        Radar = 64,
        Emission = 128
    }

    // Only the owning observer gets the position of its screen. The other
    // observer learns about an occlusion through loss of sight.
    internal readonly struct OpSmoke
    {
        internal readonly decimal? X;
        internal readonly int Remaining;

        internal OpSmoke(RangeIntelView last, RangeIntelInput input)
        {
            bool deploy = input.Smoke && last.SmokeLeft == 0;
            Remaining = deploy ? OpField.SmokePhases : Math.Max(0, last.SmokeLeft - 1);
            X = deploy ? input.LaunchX ?? input.X : Remaining > 0 ? last.SmokeX : null;
        }

        internal bool Obscures(decimal a, decimal b) =>
            X.HasValue && Math.Min(a, b) <= X.Value + OpField.SmokeRadius &&
            Math.Max(a, b) >= X.Value - OpField.SmokeRadius;
    }
}
