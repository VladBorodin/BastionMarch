using System;
using System.Linq;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Height at the middle of the bottom deck, and its rise per horizontal unit.</summary>
    public readonly struct MarchPose
    {
        public decimal DeckY { get; }
        public decimal Grade { get; }
        public decimal SuspensionTravel { get; }

        internal MarchPose(decimal deckY, decimal grade, decimal travel)
        {
            DeckY = deckY;
            Grade = grade;
            SuspensionTravel = travel;
        }
    }

    /// <summary>
    /// Surveyed quarry route. One grid cell is 3 wide and 2 high in this scenario.
    /// The same profile feeds the road mesh, roller contacts and phase admission.
    /// </summary>
    public sealed class FirstMarchRoad
    {
        public const int End = 384;
        public const int HalfWidth = 24;
        public const decimal Clearance = 2.6m;
        public const decimal GradeLimit = .10m;
        public const decimal TravelLimit = .5m;
        public const int SamplesPerUnit = 4;
        public ConvoyRoute Route { get; }
        public MarchChassis Chassis { get; }
        private const int Border = 96;
        private readonly decimal[] _height;
        private readonly MarchPose[] _poses = new MarchPose[End * SamplesPerUnit + 1];
        private readonly bool[] _safe = new bool[End * SamplesPerUnit + 1];

        public static decimal[] GetContacts(int minX, int maxXExclusive)
        {
            if (minX < 0 || maxXExclusive > 16 || maxXExclusive - minX < 2)
                throw new ArgumentOutOfRangeException(nameof(maxXExclusive));
            int count = 2 * (maxXExclusive - minX - 1);
            decimal first = minX * 3m + 2.38m, last = maxXExclusive * 3m - 2.38m;
            var xs = new decimal[count];
            for (int i = 0; i < count; i++) xs[i] = first + i * (last - first) / (count - 1);
            return xs;
        }

        public static decimal[] GetSupports(int minX, int maxXExclusive, MarchChassis chassis)
        {
            if (chassis == MarchChassis.Tracked) return GetContacts(minX, maxXExclusive);
            if (minX < 0 || maxXExclusive > 16 || maxXExclusive - minX < 2)
                throw new ArgumentOutOfRangeException(nameof(maxXExclusive));
            decimal width = 3m * (maxXExclusive - minX) - .36m;
            int count = (int)Math.Round(width / (chassis == MarchChassis.Wheeled ? 3m : 5.2m));
            var xs = new decimal[count];
            for (int i = 0; i < count; i++) xs[i] = 3m * minX + .18m + (.5m+i) * width / count;
            return xs;
        }

        public FirstMarchRoad() : this(Survey) { }

        public FirstMarchRoad(MarchChassis chassis, ConvoyRoute route)
            : this(x => Profile(x, route), chassis, route) { }

        // A sampled profile also lets a scenario reject an unsafe section in advance.
        public FirstMarchRoad(Func<decimal, decimal> survey)
            : this(survey, MarchChassis.Tracked, ConvoyRoute.Quarry) { }

        private FirstMarchRoad(Func<decimal, decimal> survey, MarchChassis chassis, ConvoyRoute route)
        {
            if (survey == null) throw new ArgumentNullException(nameof(survey));
            Chassis = chassis;
            Route = route;
            _height = new decimal[(End + 2 * Border) * SamplesPerUnit + 1];
            for (int i = 0; i < _height.Length; i++)
                _height[i] = survey((decimal)i / SamplesPerUnit - Border);

            int bow = chassis == MarchChassis.Tracked || chassis == MarchChassis.Wheeled ? 12 : 11;
            Fit(GetSupports(0, 6, chassis).Concat(GetSupports(8, 11, chassis))
                .Concat(GetSupports(bow, 16, chassis)).ToArray());
        }

        // Share only the immutable survey. The fitted suspension belongs
        // to one particular arrangement of track stations.
        internal FirstMarchRoad WithTracks(FirstMarchBattery battery) => new(this, battery);

        private FirstMarchRoad(FirstMarchRoad route, FirstMarchBattery battery)
        {
            _height = route._height;
            Route = route.Route;
            Chassis = battery.Chassis;
            Fit(battery.Hull.ExteriorAttachments.Where(a => a.Kind.IsRunningGear())
                .OrderBy(a => a.ContactBounds[0].MinX)
                .SelectMany(a => GetSupports((int)a.ContactBounds[0].MinX,
                    (int)decimal.Ceiling(a.ContactBounds[0].MaxX), Chassis)).ToArray());
        }

        private void Fit(decimal[] contacts)
        {
            // Least squares over all road wheels. A short bump mainly changes
            // individual suspension compression. A sustained grade tips the hull.
            bool articulated = Chassis == MarchChassis.Walking || Chassis == MarchChassis.Gravity;
            decimal pitch = Chassis == MarchChassis.Gravity ? .52m : articulated ? .70m : 1m;
            decimal clearance = ConvoyMobility.Clearance(Chassis);
            decimal travelLimit = articulated ? 1.65m : TravelLimit;
            decimal mean = contacts.Average(), variance = 0;
            foreach (var u in contacts) variance += (u - mean) * (u - mean);
            for (int i = 0; i < _poses.Length; i++)
            {
                decimal x = (decimal)i / SamplesPerUnit, sum = 0, slope = 0;
                foreach (var u in contacts)
                {
                    decimal h = Height(x + u);
                    sum += h;
                    slope += (u - mean) * h;
                }
                slope = pitch * slope / variance;
                decimal center = sum / contacts.Length + (HalfWidth - mean) * slope;
                decimal travel = 0;
                foreach (var u in contacts)
                    travel = Math.Max(travel, Math.Abs(Height(x + u) - center - slope * (u - HalfWidth)));
                _poses[i] = new MarchPose(center + clearance, slope, travel);
                _safe[i] = Math.Abs(slope) <= GradeLimit && travel <= travelLimit;
            }
        }

        private static decimal Bump(decimal x, decimal at, decimal radius, decimal height)
        {
            decimal t = (x - at) / radius;
            if (Math.Abs(t) >= 1) return 0;
            decimal f = 1 - t * t;
            return height * f * f;
        }

        private static decimal Survey(decimal x) => Bump(x,62,3.2m,.32m) + Bump(x,79,4,.26m)
            + Bump(x,209,119,7m) - Bump(x,363,68,1.45m) + Bump(x,407,4.2m,.21m);

        private static decimal Profile(decimal x, ConvoyRoute route) => route switch
        {
            ConvoyRoute.Road => Survey(x) * .49m,
            ConvoyRoute.Quarry => Survey(x),
            ConvoyRoute.Scree => Survey(x) * .55m + Bump(x,71,5,.88m) - Bump(x,87,6,.69m)
                + Bump(x,114,10,.91m) - Bump(x,155,8,.65m) + Bump(x,238,7,.93m)
                + Bump(x,257,6,.75m) - Bump(x,311,9,.78m) + Bump(x,368,9,1.02m),
            ConvoyRoute.Rift => Survey(x) * .54m + Bump(x,90,8,.73m) - Bump(x,115,8,.47m),
            _ => throw new ArgumentOutOfRangeException(nameof(route))
        };

        // The ground mesh falls away. Only the authorised field crossing
        // has continuous support. There is no free altitude control.
        public decimal Ground(decimal x)
        {
            decimal h = Height(x);
            if (Route != ConvoyRoute.Rift) return h;
            decimal u = x - ConvoyMobility.GapStart;
            if (u <= 0 || u >= ConvoyMobility.GapWidth) return h;
            decimal depth = Math.Min(1, Math.Min(u, ConvoyMobility.GapWidth - u) / 2);
            return h - depth*18;
        }

        public decimal Height(decimal x)
        {
            decimal index = (x + Border) * SamplesPerUnit;
            if (index <= 0) return _height[0];
            if (index >= _height.Length - 1) return _height[_height.Length - 1];
            int i = (int)index;
            return _height[i] + (index - i) * (_height[i + 1] - _height[i]);
        }

        public MarchPose At(decimal x)
        {
            if (x < 0 || x > End) throw new ArgumentOutOfRangeException(nameof(x));
            decimal index = x * SamplesPerUnit;
            int i = (int)index;
            var a = _poses[i];
            if (i == _poses.Length - 1) return a;
            var b = _poses[i + 1];
            decimal Lerp(decimal p, decimal q) => p + (q - p) * (index - i);
            return new MarchPose(Lerp(a.DeckY, b.DeckY), Lerp(a.Grade, b.Grade),
                Lerp(a.SuspensionTravel, b.SuspensionTravel));
        }

        public bool Passable(decimal start, decimal end)
        {
            if (ConvoyMobility.Check(Chassis, Route, false) != RouteDenial.None) return false;
            decimal lo = Math.Min(start, end), hi = Math.Max(start, end);
            if (lo < 0 || hi > End) return false;
            for (int i = (int)(lo * SamplesPerUnit); i <= (int)Math.Ceiling(hi * SamplesPerUnit); i++)
                if (!_safe[i]) return false;
            return true;
        }

        /// <summary>On one ground lane the order of large hulls cannot change.
        /// Signed clearance is linear during a phase, so its minimum is at an
        /// endpoint. Keeping the original ordering also rejects a complete swap.</summary>
        public static bool KeepsSeparation(BattleSpace before, BattleSpace after, decimal margin)
        {
            if (before == null || after == null || margin < 0) throw new ArgumentException();
            foreach (var a in before.Participants)
            {
                if (a.Bastion == null) continue;
                if (!a.HasGeometry || !after.TryGetParticipant(a.Id, out var nextA) || !nextA.HasGeometry ||
                    nextA.Plane != a.Plane) return false;
                foreach (var b in before.Participants)
                {
                    if (b.Bastion == null || b.Id == a.Id || a.Plane != b.Plane) continue;
                    if (!b.HasGeometry || !after.TryGetParticipant(b.Id, out var nextB) || !nextB.HasGeometry)
                        return false;
                    if (a.Position.X > b.Position.X) continue;
                    if (a.Position.X + (a.Geometry.Width + b.Geometry.Width) / 2 + margin >= b.Position.X ||
                        nextA.Position.X + (nextA.Geometry.Width + nextB.Geometry.Width) / 2 + margin >= nextB.Position.X)
                        return false;
                }
            }
            return true;
        }
    }
}
