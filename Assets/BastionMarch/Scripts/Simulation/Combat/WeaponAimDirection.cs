using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Frozen world-plane aiming direction for one committed game action.
    /// Zero points towards positive X; positive angles turn towards positive Y.
    /// Not the tangent of an arc, an impact, or a legal path through the hull.
    /// </summary>
    public sealed class WeaponAimDirection
    {
        public double NominalDegrees { get; }
        public double SignedDeviationDegrees { get; }
        public double ActualDegrees { get; }

        private WeaponAimDirection(double nominalDegrees, double deviationDegrees)
        {
            NominalDegrees = Normalize(nominalDegrees);
            SignedDeviationDegrees = deviationDegrees;
            ActualDegrees = Normalize(NominalDegrees + deviationDegrees);
        }

        // Authoritative sampling only. Do not call from a player forecast.
        public static WeaponAimDirection Resolve(BattlePosition launch, BattlePosition nominalPoint,
            decimal? maximumDeviationDegrees, BattleRandomSource random, int turnNumber,
            int actionPhase, Guid actionId) => Resolve(launch, nominalPoint, maximumDeviationDegrees,
                random, turnNumber, actionPhase, actionId, 0);

        internal static WeaponAimDirection Resolve(BattlePosition launch, BattlePosition nominalPoint,
            decimal? maximumDeviationDegrees, BattleRandomSource random, int turnNumber,
            int actionPhase, Guid actionId, int individualIndex)
        {
            if (random == null)
                throw new ArgumentNullException(nameof(random));
            if (individualIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(individualIndex));
            if (!maximumDeviationDegrees.HasValue)
                return null;
            decimal bound = maximumDeviationDegrees.Value;
            if (bound < 0m || bound > 180m)
                throw new ArgumentOutOfRangeException(nameof(maximumDeviationDegrees));
            if (launch == nominalPoint)
                return null;

            double dx = Difference(nominalPoint.X, launch.X);
            double dy = Difference(nominalPoint.Y, launch.Y);
            double nominal = Math.Atan2(dy, dx) * (180d / Math.PI);
            double sample = random.SampleUnit(turnNumber, actionPhase, actionId,
                BattleRandomSource.AimDeviationChannel, individualIndex);
            double deviation = (2d * sample - 1d) * (double)bound;
            return new WeaponAimDirection(nominal, deviation);
        }

        private static double Normalize(double degrees)
        {
            degrees %= 360d;
            if (degrees >= 180d)
                degrees -= 360d;
            if (degrees < -180d)
                degrees += 360d;
            return degrees;
        }

        private static double Difference(decimal left, decimal right)
        {
            if ((left >= 0m) == (right >= 0m))
                return (double)(left - right);
            return (double)left - (double)right;
        }
    }
}
