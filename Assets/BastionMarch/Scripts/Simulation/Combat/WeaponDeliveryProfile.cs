using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable game-space delivery parameters, independent of preparation,
    /// resource consumption, accuracy and impact. No trajectory is calculated here.
    /// </summary>
    public sealed class WeaponDeliveryProfile
    {
        public WeaponDeliveryMode Mode { get; }

        // Nominal engagement range in BattleSpace units.
        public decimal MaximumRange { get; }

        // Path distance per Action Phase; null for an instantaneous beam.
        public decimal? TravelDistancePerPhase { get; }

        // Explicit game rule of the delivery, not of its damage components.
        // A later spawned effect has its own interaction policy.
        public bool BypassesShields { get; }

        // Abstract game event; no physical fuse mechanics or timing.
        public bool ReleasesPayloadOnShieldContact { get; }

        public bool IsInstantaneous => Mode == WeaponDeliveryMode.InstantBeam;

        public WeaponDeliveryProfile(WeaponDeliveryMode mode, decimal maximumRange,
            decimal? travelDistancePerPhase = null, bool bypassesShields = false,
            bool releasesPayloadOnShieldContact = false)
        {
            if (!Enum.IsDefined(typeof(WeaponDeliveryMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            if (maximumRange <= 0m)
                throw new ArgumentOutOfRangeException(nameof(maximumRange));

            if (releasesPayloadOnShieldContact && (bypassesShields || mode == WeaponDeliveryMode.InstantBeam))
                throw new ArgumentException("Shield-contact payload requires an interacting projectile delivery.",
                    nameof(releasesPayloadOnShieldContact));

            if (mode == WeaponDeliveryMode.InstantBeam)
            {
                if (travelDistancePerPhase.HasValue)
                    throw new ArgumentException("Instantaneous delivery has no travel distance per phase.",
                        nameof(travelDistancePerPhase));
            }
            else
            {
                if (!travelDistancePerPhase.HasValue)
                    throw new ArgumentException("Projectile delivery requires travel distance per phase.",
                        nameof(travelDistancePerPhase));
                if (travelDistancePerPhase.Value <= 0m)
                    throw new ArgumentOutOfRangeException(nameof(travelDistancePerPhase));
            }

            BypassesShields = bypassesShields;
            ReleasesPayloadOnShieldContact = releasesPayloadOnShieldContact;
            Mode = mode;
            MaximumRange = maximumRange;
            TravelDistancePerPhase = travelDistancePerPhase;
        }
    }
}
