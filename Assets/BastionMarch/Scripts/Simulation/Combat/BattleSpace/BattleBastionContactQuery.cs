using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleBastionContactKind
    {
        StructuralBoundary,
        ExteriorAttachment
    }

    /// <summary>A unified geometric candidate, retaining the original typed result.
    /// Common double fractions are for ordering only, not damage resolution.</summary>
    public sealed class BattleBastionContact
    {
        public Guid ParticipantId { get; }
        public BattleBastionContactKind Kind { get; }
        public BattleBastionBoundaryContact BoundaryContact { get; }
        public BattleExteriorAttachmentContact AttachmentContact { get; }
        public double EntryFraction { get; }
        public double ExitFraction { get; }

        internal BattleBastionContact(BattleBastionBoundaryContact contact)
        {
            Kind = BattleBastionContactKind.StructuralBoundary;
            BoundaryContact = contact;
            ParticipantId = contact.ParticipantId;
            EntryFraction = (double)contact.Contact.EntryFraction;
            ExitFraction = (double)contact.Contact.ExitFraction;
        }

        internal BattleBastionContact(BattleExteriorAttachmentContact contact)
        {
            Kind = BattleBastionContactKind.ExteriorAttachment;
            AttachmentContact = contact;
            ParticipantId = contact.ParticipantId;
            EntryFraction = contact.EntryFraction;
            ExitFraction = contact.ExitFraction;
        }
    }

    /// <summary>Unified narrow-phase query for one bastion, without hit resolution.
    /// Fire-only obstructions and mounting reservations are not damage candidates.</summary>
    public static class BattleBastionContactQuery
    {
        public static IReadOnlyList<BattleBastionContact> Assess(BattleParticipant participant,
            BattlePosition start, BattlePosition end)
        {
            var boundaries = BattleBastionBoundaryContactQuery.Assess(participant, start, end);
            var attachments = BattleExteriorAttachmentContactQuery.AssessContacts(participant, start, end);
            var candidates = boundaries.Select(item => new BattleBastionContact(item))
                .Concat(attachments.Select(item => new BattleBastionContact(item)));

            // Stable ties retain the order of the underlying queries. Conversion
            // to double can make very close fractions equal; do not infer physical
            // priority or merge contacts from that equality.
            return Array.AsReadOnly(candidates.OrderBy(item => item.EntryFraction)
                .ThenBy(item => item.ExitFraction).ThenBy(item => item.Kind).ToArray());
        }
    }
}
