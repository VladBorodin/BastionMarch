using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleProtectionPathStatus
    {
        Complete,
        PoseUnavailable,
        GeometryUnavailable
    }

    public enum BattleProtectionContactKind
    {
        Shield,
        StructuralBoundary,
        ExteriorAttachment
    }

    /// <summary>A raw candidate, retaining the original typed contact. Common
    /// double fractions are ordering keys only; they do not establish that
    /// nearby contacts coincide physically or authorize a damage operation.</summary>
    public sealed class BattleProtectionPathContact
    {
        public Guid ParticipantId { get; }
        public BattleProtectionContactKind Kind { get; }
        public double EntryFraction { get; }
        public double ExitFraction { get; }
        public BattleShieldPathContact ShieldContact { get; }
        public BattleBastionContact BastionContact { get; }

        internal BattleProtectionPathContact(BattleShieldPathContact shield)
        {
            ParticipantId = shield.Geometry.ParticipantId;
            Kind = BattleProtectionContactKind.Shield;
            ShieldContact = shield;
            EntryFraction = (double)shield.EntryFraction;
            ExitFraction = (double)shield.Contacts.Max(item => item.Contact.ExitFraction);
        }

        internal BattleProtectionPathContact(BattleBastionContact contact)
        {
            ParticipantId = contact.ParticipantId;
            Kind = contact.Kind == BattleBastionContactKind.StructuralBoundary
                ? BattleProtectionContactKind.StructuralBoundary : BattleProtectionContactKind.ExteriorAttachment;
            BastionContact = contact;
            EntryFraction = contact.EntryFraction;
            ExitFraction = contact.ExitFraction;
        }
    }

    /// <summary>One read-only narrow-phase snapshot in one supplied pose.
    /// A failed snapshot is not a miss and exposes no traversable prefix.</summary>
    public sealed class BattleProtectionPathGeometry
    {
        public Guid ParticipantId { get; }
        public BattleProtectionPathStatus Status { get; }
        public bool IsComplete => Status == BattleProtectionPathStatus.Complete;
        public BattleShieldPathGeometry Shields { get; }
        public IReadOnlyList<BattleProtectionPathContact> Contacts { get; }

        internal BattleProtectionPathGeometry(Guid participantId, BattleProtectionPathStatus status,
            BattleShieldPathGeometry shields = null, IEnumerable<BattleProtectionPathContact> contacts = null)
        {
            ParticipantId = participantId;
            Status = status;
            Shields = shields;
            Contacts = Array.AsReadOnly((contacts ?? Array.Empty<BattleProtectionPathContact>()).ToArray());
        }
    }

    /// <summary>Combine existing shield and solid-boundary narrow-phase queries.
    /// No envelope gate: a field or equipment region can extend beyond the hull.
    /// Openings remain annotations of a structural contact; fire-only regions
    /// are not extra damage candidates. No eligibility or mutation is implied.</summary>
    public static class BattleProtectionPathQuery
    {
        public static BattleProtectionPathGeometry Assess(BattleParticipant participant,
            BattlePosition start, BattlePosition end) => Assess(participant, start, end, null);

        // The global query may reuse source contacts from the same fresh pose
        // and segment, preserving identity of the launch-policy annotations.
        internal static BattleProtectionPathGeometry Assess(BattleParticipant participant,
            BattlePosition start, BattlePosition end, IReadOnlyList<BattleBastionContact> sourceContacts)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            if (participant.Bastion == null)
                throw new ArgumentException("A bastion participant is required.", nameof(participant));
            if (!participant.HasGeometry)
                return new BattleProtectionPathGeometry(participant.Id, BattleProtectionPathStatus.PoseUnavailable);

            var shields = BattleShieldPathQuery.Assess(participant, start, end);
            if (!shields.IsComplete)
                return new BattleProtectionPathGeometry(participant.Id,
                    BattleProtectionPathStatus.GeometryUnavailable, shields);
            try
            {
                var solid = sourceContacts ?? BattleBastionContactQuery.Assess(participant, start, end);
                var ordered = shields.Contacts.Select(item => new BattleProtectionPathContact(item))
                    .Concat(solid.Select(item => new BattleProtectionPathContact(item)))
                    .OrderBy(item => item.EntryFraction);
                // Stable ties retain the original enumeration order (shield
                // candidates first). Not an authorization to resolve a tie as
                // shield-first; the traversal owner must classify such events.
                return new BattleProtectionPathGeometry(participant.Id,
                    BattleProtectionPathStatus.Complete, shields, ordered);
            }
            catch (ArithmeticException)
            {
                return new BattleProtectionPathGeometry(participant.Id,
                    BattleProtectionPathStatus.GeometryUnavailable, shields);
            }
            catch (ArgumentException)
            {
                return new BattleProtectionPathGeometry(participant.Id,
                    BattleProtectionPathStatus.GeometryUnavailable, shields);
            }
        }
    }
}
