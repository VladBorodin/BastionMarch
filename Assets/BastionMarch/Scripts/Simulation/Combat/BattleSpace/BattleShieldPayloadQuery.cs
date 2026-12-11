using System;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleShieldPayloadStatus
    {
        Unresolved,
        ContinueDirected,
        Stopped,
        PayloadReleased
    }

    /// <summary>Pure proposal for the next delivery event. The directed remainder
    /// is distinct from the newly released area-effect component. The proposal
    /// itself does not mutate a field, stop a flight or execute an area effect.</summary>
    public sealed class BattleShieldPayloadAssessment
    {
        public BattleShieldContactAssessment Contact { get; }
        public BattleShieldPayloadStatus Status { get; }
        public long? RemainingDirectedUnits { get; }
        public BattlePosition? PayloadPosition { get; }
        public long ReleasedExplosiveUnits { get; }
        public bool EndsOriginalDelivery => Status == BattleShieldPayloadStatus.Stopped ||
            Status == BattleShieldPayloadStatus.PayloadReleased;

        internal BattleShieldPayloadAssessment(BattleShieldContactAssessment contact,
            BattleShieldPayloadStatus status, long? remainingDirectedUnits,
            BattlePosition? payloadPosition = null, long releasedExplosiveUnits = 0)
        {
            Contact = contact;
            Status = status;
            RemainingDirectedUnits = remainingDirectedUnits;
            PayloadPosition = payloadPosition;
            ReleasedExplosiveUnits = releasedExplosiveUnits;
        }
    }

    /// <summary>Abstract game policy for one actual shield contact. A future
    /// delivery owner must use the frozen launch profiles, commit protection and
    /// consume the delivery once, then resolve the independent area effect.
    /// Never submit this proposal as an authorization to mutate simulation state.</summary>
    public static class BattleShieldPayloadQuery
    {
        internal static void ValidateProfiles(WeaponDeliveryProfile deliveryProfile, WeaponImpactProfile impactProfile)
        {
            if (deliveryProfile?.ReleasesPayloadOnShieldContact == true &&
                (impactProfile == null || impactProfile.ExplosiveUnits == 0))
                throw new ArgumentException("Shield-contact payload requires a positive explosive game component.",
                    nameof(impactProfile));
        }

        public static BattleShieldPayloadAssessment Assess(BattleShieldContactAssessment contact,
            WeaponDeliveryProfile deliveryProfile, WeaponImpactProfile impactProfile)
        {
            if (contact == null)
                throw new ArgumentNullException(nameof(contact));

            ValidateProfiles(deliveryProfile, impactProfile);
            bool releaseOnContact = deliveryProfile?.ReleasesPayloadOnShieldContact == true;

            if (!contact.IsResolved)
                return new BattleShieldPayloadAssessment(contact, BattleShieldPayloadStatus.Unresolved, null);

            // Only a resolved interaction with an active field may release the
            // payload. Bypass, own outgoing fire, inactive fields and misses do not.
            if (releaseOnContact && contact.Status == BattleShieldContactStatus.Assessed &&
                contact.IncomingUnits > 0)
            {
                // The original directed delivery terminates even when a residual
                // would otherwise continue. Only its separate area component is
                // proposed here, not a second full directed impact.
                return new BattleShieldPayloadAssessment(contact, BattleShieldPayloadStatus.PayloadReleased,
                    0, contact.BoundaryContact.Contact.EntryPoint, impactProfile.ExplosiveUnits);
            }

            long residual = contact.ResidualUnits.Value;
            return new BattleShieldPayloadAssessment(contact, residual == 0
                ? BattleShieldPayloadStatus.Stopped : BattleShieldPayloadStatus.ContinueDirected, residual);
        }
    }
}
