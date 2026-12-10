using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Optional, abstract gameplay tuning for one directed channel.
    /// No default weapon-specific values, physical model or reflection policy.</summary>
    public sealed class ArmorIncidenceProfile
    {
        public ArmorDirectedImpactKind Kind { get; }
        public double ObliqueStartDegrees { get; }
        public int ObliqueResistancePercent { get; }

        public ArmorIncidenceProfile(ArmorDirectedImpactKind kind, double obliqueStartDegrees,
            int obliqueResistancePercent)
        {
            if (kind != ArmorDirectedImpactKind.Kinetic && kind != ArmorDirectedImpactKind.Thermal)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (double.IsNaN(obliqueStartDegrees) || obliqueStartDegrees <= 0d || obliqueStartDegrees >= 90d)
                throw new ArgumentOutOfRangeException(nameof(obliqueStartDegrees));
            if (obliqueResistancePercent < 0 || obliqueResistancePercent > 400)
                throw new ArgumentOutOfRangeException(nameof(obliqueResistancePercent));
            Kind = kind;
            ObliqueStartDegrees = obliqueStartDegrees;
            ObliqueResistancePercent = obliqueResistancePercent;
        }
    }

    /// <summary>Frozen game profile and the angle of a resolved crossing.
    /// Unresolved geometry must not be substituted with a zero angle.</summary>
    public sealed class ArmorIncidenceContext
    {
        public ArmorIncidenceProfile Profile { get; }
        public double AngleFromNormalDegrees { get; }
        public int ResistancePercent => AngleFromNormalDegrees >= Profile.ObliqueStartDegrees
            ? Profile.ObliqueResistancePercent : 100;

        public ArmorIncidenceContext(ArmorIncidenceProfile profile, double angleFromNormalDegrees)
        {
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            if (double.IsNaN(angleFromNormalDegrees) || angleFromNormalDegrees < 0d || angleFromNormalDegrees >= 90d)
                throw new ArgumentOutOfRangeException(nameof(angleFromNormalDegrees));
            AngleFromNormalDegrees = angleFromNormalDegrees;
        }

        internal void ValidateKind(ArmorDirectedImpactKind kind)
        {
            if (Profile.Kind != kind)
                throw new ArgumentException("Incidence profile must match the directed impact channel.", nameof(kind));
        }

        internal long ModifyResistance(long nominalResistance)
        {
            // Bounded integer gameplay modifier. Decimal prevents long overflow;
            // round down once and saturate the result rather than wrap around.
            decimal modified = decimal.Floor((decimal)nominalResistance * ResistancePercent / 100m);
            return modified >= long.MaxValue ? long.MaxValue : (long)modified;
        }
    }
}
