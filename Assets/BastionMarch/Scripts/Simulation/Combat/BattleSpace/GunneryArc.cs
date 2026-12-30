using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    // World positions in range units. A phase is a unit of time. The charge
    // varies with distance, while the crew selects one of three elevations.
    public readonly struct GunneryArc
    {
        public const decimal Deck = 2.16m;
        public const decimal AimHeight = Deck + 7;
        public const decimal AxisX = 31.5m, AxisY = 10.65m, Barrel = 10.5m;
        public const decimal Gravity = 36m;
        public BattlePosition Muzzle { get; }
        public decimal SpeedX { get; }
        public decimal SpeedY { get; }
        public decimal Charge { get; }
        public decimal Duration { get; }
        public int Angle { get; }
        public RangeWeather Weather { get; }
        public decimal Wind { get; }
        public decimal Peak => Muzzle.Y + SpeedY*SpeedY/(2*Gravity);
        public decimal Endpoint => At(Duration).X;

        public GunneryArc(decimal center, bool east, decimal x, int angle,
            RangeWeather weather = RangeWeather.Calm)
        {
            if (center < 24 || center > GunneryRange.MobileLength-24)
                throw new ArgumentOutOfRangeException(nameof(center));
            if (x < 0 || x > GunneryRange.MobileLength)
                throw new ArgumentOutOfRangeException(nameof(x));
            if (angle != 38 && angle != 50 && angle != 65)
                throw new ArgumentOutOfRangeException(nameof(angle));
            Weather = weather;
            Wind = GunneryWeather.Acceleration(weather);
            Angle = angle;
            int sign = east ? -1 : 1;
            double radians = Math.PI * angle / 180;
            decimal sin = (decimal)Math.Sin(radians), cos = (decimal)Math.Cos(radians);
            Muzzle = new BattlePosition(center + sign * (AxisX-24 + Barrel*cos), Deck + AxisY + Barrel*sin);
            decimal distance = sign*(x-Muzzle.X);
            if (distance <= 0) throw new ArgumentOutOfRangeException(nameof(x));
            // Solve the charge in still air. Only subsequent motion is
            // affected by wind, so initial velocity follows the barrel.
            decimal horizontal = Root(Gravity*distance*distance /
                (2*(Muzzle.Y - AimHeight + distance*sin/cos)));
            if (horizontal == 0) throw new ArgumentOutOfRangeException(nameof(x));
            SpeedX = sign*horizontal;
            SpeedY = horizontal*sin/cos;
            Charge = horizontal/cos;
            Duration = (SpeedY + Root(SpeedY*SpeedY + 2*Gravity*Muzzle.Y))/Gravity;
        }

        private static decimal Root(decimal value) => (decimal)Math.Sqrt((double)value);

        public decimal VelocityXAt(decimal t) => SpeedX + Wind*Math.Clamp(t, 0, Duration);

        public BattlePosition At(decimal phaseTime)
        {
            var t = Math.Clamp(phaseTime, 0, Duration);
            return new BattlePosition(Muzzle.X + SpeedX*t + Wind*t*t/2, t == Duration ? 0 :
                Muzzle.Y + t*(SpeedY-Gravity*t/2));
        }

        internal decimal DescentAt(decimal height) =>
            (SpeedY + Root(SpeedY*SpeedY + 2*Gravity*(Muzzle.Y-height)))/Gravity;

        /// <summary>
        /// Sweep one phase against an opposing hull with 3-by-2 cells.
        /// Age and the returned contact time are relative to launch. The
        /// centre moves linearly from age to age+1, even in a partial flight.
        /// </summary>
        public bool TryHullContact(BastionHullMask mask, int age, decimal fromCenter, decimal toCenter,
            out decimal contact, out BastionHullFace face)
        {
            if (mask == null) throw new ArgumentNullException(nameof(mask));
            if (age < 0) throw new ArgumentOutOfRangeException(nameof(age));
            decimal half = mask.Width*1.5m, roof = Deck + 2m*mask.DeckCount;
            // The muzzle starts above the entire range hull. Only the
            // descending branch can reach a roof or a vertical plate.
            if (roof > Muzzle.Y) throw new ArgumentOutOfRangeException(nameof(mask));
            if (fromCenter < half || fromCenter > GunneryRange.MobileLength-half)
                throw new ArgumentOutOfRangeException(nameof(fromCenter));
            if (toCenter < half || toCenter > GunneryRange.MobileLength-half)
                throw new ArgumentOutOfRangeException(nameof(toCenter));
            contact = Duration;
            face = default;
            if (age >= Duration || age+1m < DescentAt(roof)) return false;

            // In target-local space x(t) = origin + v*t + a*t²/2.
            // Subtract the translation of this phase, not the whole flight.
            int sign = SpeedX > 0 ? -1 : 1;
            decimal shift = toCenter-fromCenter;
            decimal origin = half + sign*(Muzzle.X-fromCenter+age*shift);
            decimal v = sign*(SpeedX-shift), a = sign*Wind;
            bool hit = false;
            foreach (var panel in mask.EnumerateExteriorFaces())
            {
                if (panel.Direction == GridDirection.Down) continue;
                decimal low = Deck + 2*panel.Cell.Deck;
                decimal left = 3*panel.Cell.X;
                decimal t;
                if (panel.Direction == GridDirection.Up)
                {
                    t = DescentAt(low+2);
                    decimal x = origin + v*t + a*t*t/2;
                    if (x < left || x > left+3) continue;
                }
                else
                {
                    bool right = panel.Direction == GridDirection.Right;
                    decimal offset = origin - (right ? left+3 : left);
                    if (!Crossing(offset, v, a, right, out t) ||
                        t < DescentAt(low+2) || t > DescentAt(low)) continue;
                }
                if (t < age || t > age+1m || t > contact) continue;
                // Stable cell order at seams. A top corner of the same
                // cell belongs to the roof, as in the stationary exercise.
                if (hit && t == contact &&
                    (face.Cell != panel.Cell || panel.Direction != GridDirection.Up)) continue;
                hit = true;
                contact = t;
                face = panel;
            }
            return hit;
        }

        private bool Crossing(decimal offset, decimal v, decimal a, bool right, out decimal t)
        {
            t = 0;
            if (a == 0)
            {
                if (right ? v >= 0 : v <= 0) return false;
                if (Math.Abs(offset) > Math.Abs(v)*Duration) return false;
                t = -offset/v;
                return true;
            }
            decimal discriminant = v*v - 2*a*offset;
            if (discriminant < 0) return false;
            // At a root the relative velocity is ±sqrt(discriminant).
            // Choose the entering direction and avoid cancellation.
            decimal speed = (right ? -1 : 1)*Root(discriminant);
            t = v*speed > 0 ? -2*offset/(v+speed) : (speed-v)/a;
            return true;
        }
    }

    internal sealed class GunneryRound
    {
        internal readonly GunneryArc Arc;
        internal readonly bool Friendly;
        internal readonly int Launch;
        private readonly GunneryBattery _target;
        private bool _arrived;
        internal decimal Contact { get; private set; }
        internal BastionHullFace? Face { get; private set; }
        internal bool Applied { get; private set; }

        internal GunneryRound(GunneryArc arc, bool friendly, int launch, GunneryBattery target)
        {
            Arc = arc;
            Friendly = friendly;
            Launch = launch;
            Contact = arc.Duration;
            _target = target ?? throw new ArgumentNullException(nameof(target));
        }

        internal bool Arrives(int tick, GunneryBattery target, decimal fromCenter, decimal toCenter)
        {
            if (Applied || tick < Launch || !ReferenceEquals(target, _target)) return false;
            if (_arrived) return true;
            int age = tick-Launch;
            if (Arc.TryHullContact(target.Equipment.Hull.HullMask, age, fromCenter, toCenter,
                out var contact, out var face))
            {
                Contact = contact;
                Face = face;
            }
            _arrived = age+1m >= Contact;
            return _arrived;
        }

        internal GunneryStrike Apply(GunneryBattery target)
        {
            if (!_arrived || Applied || !ReferenceEquals(target, _target))
                throw new InvalidOperationException("Artillery round cannot be applied.");
            Applied = true;
            var point = Arc.At(Contact);
            if (!Face.HasValue) return new GunneryStrike(point, false, 0, null, 0);

            var face = Face.Value;
            var hull = target.Equipment.Hull;
            long shield = hull.TryGetBaseArmor(face, out var armor) ? armor.CurrentIntegrity : 0;
            long lost = Math.Min(42, shield);
            if (lost > 0 && !hull.TryApplyBaseArmorDamage(face, lost, out _))
                throw new InvalidOperationException("Range armour could not record a confirmed hit.");

            // Spalling reaches at most one deck below an empty cell. Do not
            // search sideways for a more valuable module on a miss.
            var cell = face.Cell;
            if (!hull.TryGetModuleAt(cell, out var module) && cell.Deck > 0)
                hull.TryGetModuleAt(new GridPosition(cell.X, cell.Deck-1), out module);
            int before = module?.CurrentDurability ?? 0;
            if (before > 0)
            {
                int percent = shield == 0 ? 59 : shield < 75 ? 45 : 39;
                module.ApplyDamage(Math.Max(1, module.Definition.MaxDurability*percent/100));
            }
            return new GunneryStrike(point, true, lost, module?.Id, before-(module?.CurrentDurability ?? 0));
        }
    }

    public readonly struct GunneryStrike
    {
        public BattlePosition Point { get; }
        public bool Hit { get; }
        public long PlateDamage { get; }
        public Guid? ModuleId { get; }
        public int Damage { get; }

        internal GunneryStrike(BattlePosition point, bool hit, long plate, Guid? module, int damage)
        {
            Point = point;
            Hit = hit;
            PlateDamage = plate;
            ModuleId = module;
            Damage = damage;
        }
    }
}
