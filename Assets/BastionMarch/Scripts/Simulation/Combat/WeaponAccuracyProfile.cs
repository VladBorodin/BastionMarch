using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable base angular spread in the game plane. This is not a hit
    /// probability, physical weapon model or final situational deviation.
    /// </summary>
    public sealed class WeaponAccuracyProfile
    {
        public decimal BaseDeviationDegrees { get; }

        public WeaponAccuracyProfile(decimal baseDeviationDegrees)
        {
            if (baseDeviationDegrees < 0m || baseDeviationDegrees > 180m)
                throw new ArgumentOutOfRangeException(nameof(baseDeviationDegrees));

            BaseDeviationDegrees = baseDeviationDegrees;
        }
    }
}
