using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only prototype accuracy policy in the game plane. All tuning values
    /// are gameplay abstractions, not physical measurements or hit probabilities.
    /// </summary>
    public static class WeaponAccuracyCalculator
    {
        public const double MovementReferenceDistance = 100d;
        public const decimal MaximumMovementPenaltyDegrees = 5m;
        public const decimal MaximumVeteranCompensation = 0.5m;

        public static decimal? CalculateMaximumDeviation(WeaponAccuracyProfile profile,
            double? crewPerformanceRatio, int? crewExperience,
            double sourceTravelDistance, double? targetTravelDistance)
        {
            // Legacy definitions have no calculated spread, not perfect accuracy.
            if (profile == null)
                return null;

            if (crewPerformanceRatio.HasValue)
                ValidateNonNegativeFinite(crewPerformanceRatio.Value, nameof(crewPerformanceRatio));
            if (crewExperience.HasValue && (crewExperience.Value < 0 || crewExperience.Value > 100))
                throw new ArgumentOutOfRangeException(nameof(crewExperience));
            ValidateNonNegativeFinite(sourceTravelDistance, nameof(sourceTravelDistance));
            if (targetTravelDistance.HasValue)
                ValidateNonNegativeFinite(targetTravelDistance.Value, nameof(targetTravelDistance));

            // Already includes experience, morale, fatigue, affinity and staffing.
            // Crewless mounts are neutral; high performance has a bounded benefit.
            decimal performance = (decimal)Math.Min(1.25d, crewPerformanceRatio ?? 1d);
            decimal baseSpread = profile.BaseDeviationDegrees * (2m - performance);

            // Experience only compensates movement here, not the base spread again.
            decimal compensation = MaximumVeteranCompensation * (crewExperience ?? 0) / 100m;
            decimal movementSpread = (MovementPenalty(sourceTravelDistance) +
                MovementPenalty(targetTravelDistance ?? 0d)) * (1m - compensation);

            return Math.Min(180m, baseSpread + movementSpread);
        }

        private static decimal MovementPenalty(double distance)
        {
            // Bounded, monotonic game-space penalty; zero distance adds nothing.
            return MaximumMovementPenaltyDegrees * (decimal)(distance / (MovementReferenceDistance + distance));
        }

        private static void ValidateNonNegativeFinite(double value, string parameter)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0d)
                throw new ArgumentOutOfRangeException(parameter);
        }
    }
}
