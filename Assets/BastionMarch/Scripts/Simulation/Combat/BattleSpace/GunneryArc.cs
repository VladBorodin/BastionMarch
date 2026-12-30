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
        public decimal Peak => Muzzle.Y + SpeedY*SpeedY/(2*Gravity);
        public decimal Endpoint => At(Duration).X;

        internal GunneryArc(decimal center, bool east, decimal x, int angle)
        {
            Angle = angle;
            int sign = east ? -1 : 1;
            double radians = Math.PI * angle / 180;
            decimal sin = (decimal)Math.Sin(radians), cos = (decimal)Math.Cos(radians);
            Muzzle = new BattlePosition(center + sign * (AxisX-24 + Barrel*cos), Deck + AxisY + Barrel*sin);
            decimal distance = sign*(x-Muzzle.X);
            if (distance <= 0) throw new ArgumentOutOfRangeException(nameof(x));
            // Solve y(x) at the nominal roof aim line. The first intersection
            // with actual armour can be earlier than this point.
            decimal horizontal = Root(Gravity*distance*distance /
                (2*(Muzzle.Y - AimHeight + distance*sin/cos)));
            SpeedX = sign*horizontal;
            SpeedY = horizontal*sin/cos;
            Charge = horizontal/cos;
            Duration = (SpeedY + Root(SpeedY*SpeedY + 2*Gravity*Muzzle.Y))/Gravity;
        }

        private static decimal Root(decimal value) => (decimal)Math.Sqrt((double)value);

        public BattlePosition At(decimal phaseTime)
        {
            var t = Math.Clamp(phaseTime, 0, Duration);
            return new BattlePosition(Muzzle.X + SpeedX*t, t == Duration ? 0 :
                Muzzle.Y + t*(SpeedY-Gravity*t/2));
        }

        internal decimal DescentAt(decimal height) =>
            (SpeedY + Root(SpeedY*SpeedY + 2*Gravity*(Muzzle.Y-height)))/Gravity;
    }

    // Artillery on this range engages a stationary hull. Sweep every
    // potentially crossed cell instead of testing the end of each phase.
    internal sealed class GunneryRound
    {
        internal readonly GunneryArc Arc;
        internal readonly bool Friendly;
        internal readonly int Launch;
        internal readonly decimal Contact;
        internal readonly BastionHullFace? Face;
        internal bool Applied;

        internal GunneryRound(GunneryArc arc, bool friendly, int launch, GunneryBattery target)
        {
            Arc = arc;
            Friendly = friendly;
            Launch = launch;
            Contact = arc.Duration;
            int sign = friendly ? -1 : 1;
            decimal origin = target.Center - 24*sign;
            foreach (var cell in target.Equipment.Hull.HullMask.EnumerateCells())
            {
                // Both targets are approached from their front (local +X).
                decimal near = (origin + sign*3*(cell.X+1) - arc.Muzzle.X)/arc.SpeedX;
                decimal far = (origin + sign*3*cell.X - arc.Muzzle.X)/arc.SpeedX;
                decimal low = GunneryArc.Deck+2*cell.Deck;
                decimal top = arc.DescentAt(low+2);
                decimal t = Math.Max(near, top);
                if (t <= 0 || t >= Contact || t > far || t > arc.DescentAt(low)) continue;
                Contact = t;
                Face = new BastionHullFace(cell, top >= near ? GridDirection.Up : GridDirection.Right);
            }
        }

        internal GunneryStrike Apply(GunneryBattery target)
        {
            if (Applied) throw new InvalidOperationException("Artillery round already spent.");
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
