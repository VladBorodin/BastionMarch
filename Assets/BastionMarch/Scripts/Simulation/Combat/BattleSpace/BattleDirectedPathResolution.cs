using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleDirectedPathStatus
    {
        Completed,
        Stopped,
        PayloadReleased,
        ContactOrderUnavailable,
        BudgetUnavailable,
        UnresolvedContact,
        // Known limit of the ordered prefix, not a resolved damaging hit.
        SourceFireObstruction
    }

    public enum BattleDirectedContactBlockReason
    {
        None,
        AmbiguousShieldBoundary,
        ShieldAssessmentUnresolved,
        ArmorAssessmentUnresolved,
        ExteriorAttachmentUnsupported,
        SmallParticipantUnsupported
    }

    /// <summary>One committed directed contact. Exactly one assessment is present.
    /// A shield reaction can terminate the original delivery independently of absorption.</summary>
    public sealed class BattleDirectedPathEntry
    {
        public BattleDeliveryPathContact Contact { get; }
        public BattleShieldPayloadAssessment ShieldReaction { get; }
        public BattleArmorBoundaryContactAssessment Armor { get; }
        public long IncomingUnits { get; }
        public long ResidualUnits { get; }

        internal BattleDirectedPathEntry(BattleDeliveryPathContact contact, BattleShieldPayloadAssessment reaction)
        {
            Contact = contact;
            ShieldReaction = reaction;
            IncomingUnits = reaction.Contact.IncomingUnits;
            ResidualUnits = reaction.RemainingDirectedUnits.Value;
        }

        internal BattleDirectedPathEntry(BattleDeliveryPathContact contact, BattleArmorBoundaryContactAssessment armor)
        {
            Contact = contact;
            Armor = armor;
            IncomingUnits = armor.IncomingUnits;
            ResidualUnits = armor.ResidualUnits.Value;
        }
    }

    /// <summary>Result of a new scenario segment, not a phase replay token.
    /// On unresolved contact the journal is the committed prefix, not a rollback.
    /// The remaining directed units are diagnostic, not permission to resume.</summary>
    public sealed class BattleDirectedPathResolution
    {
        public BattleDeliveryContactOrder Order { get; }
        public BattleDirectedPathStatus Status { get; }
        public ArmorDirectedImpactKind Kind { get; }
        public long IncomingUnits { get; }
        public long RemainingAfterResolvedPrefix { get; }
        public IReadOnlyList<BattleDirectedPathEntry> Entries { get; }
        public BattleDeliveryPathContact BlockedContact { get; }
        // Diagnostic only. Neither assessment is a committed contact or a retry token.
        public BattleDirectedContactBlockReason BlockReason { get; }
        public BattleShieldContactAssessment BlockedShieldAssessment { get; }
        public BattleArmorBoundaryContactAssessment BlockedArmorAssessment { get; }
        public BattleShieldPayloadAssessment ReleasedPayload { get; }
        public bool IsResolved => Status == BattleDirectedPathStatus.Completed ||
            Status == BattleDirectedPathStatus.Stopped || Status == BattleDirectedPathStatus.PayloadReleased;
        public long? ResidualUnits => IsResolved ? (long?)RemainingAfterResolvedPrefix : null;

        internal BattleDirectedPathResolution(BattleDeliveryContactOrder order, BattleDirectedPathStatus status,
            ArmorDirectedImpactKind kind, long incomingUnits, long remaining,
            IEnumerable<BattleDirectedPathEntry> entries, BattleDeliveryPathContact blockedContact = null,
            BattleShieldPayloadAssessment releasedPayload = null,
            BattleDirectedContactBlockReason blockReason = BattleDirectedContactBlockReason.None,
            BattleShieldContactAssessment blockedShieldAssessment = null,
            BattleArmorBoundaryContactAssessment blockedArmorAssessment = null)
        {
            Order = order;
            Status = status;
            Kind = kind;
            IncomingUnits = incomingUnits;
            RemainingAfterResolvedPrefix = remaining;
            Entries = Array.AsReadOnly(entries.ToArray());
            BlockedContact = blockedContact;
            BlockReason = blockReason;
            BlockedShieldAssessment = blockedShieldAssessment;
            BlockedArmorAssessment = blockedArmorAssessment;
            ReleasedPayload = releasedPayload;
        }
    }

    public enum BattleDeliveryImpactStatus
    {
        DirectedPathProcessed,
        ImpactProfileMissing,
        GroupedImpactUnsupported,
        ComponentsUnsupported,
        ImpactDepleted
    }

    /// <summary>One actual segment's outcome at the phase impact boundary.
    /// A skipped profile has no applied contacts. DirectedPathProcessed can
    /// contain an unresolved path, not necessarily a successful impact.
    /// ResolvedEnd describes only a confirmed traversal or termination. It is
    /// null for unsupported or unresolved impacts, even with a committed prefix.</summary>
    public sealed class BattleDeliveryImpactResolution
    {
        public BattleDeliveryContactOrder Order { get; }
        public BattleDeliveryImpactStatus Status { get; }
        public BattleDirectedPathResolution DirectedPath { get; }
        // Decimal boundary geometry, never a reconstructed double ordering key.
        public BattlePosition? ResolvedEnd { get; }
        public decimal? ResolvedEndFraction { get; }
        public bool EndsFlight => Status == BattleDeliveryImpactStatus.ImpactDepleted ||
            (DirectedPath != null && DirectedPath.Status != BattleDirectedPathStatus.Completed);

        internal BattleDeliveryImpactResolution(BattleDeliveryContactOrder order,
            BattleDeliveryImpactStatus status, BattleDirectedPathResolution directedPath = null)
        {
            Order = order;
            Status = status;
            DirectedPath = directedPath;
            if (status == BattleDeliveryImpactStatus.ImpactDepleted ||
                (directedPath?.Status == BattleDirectedPathStatus.Stopped && directedPath.IncomingUnits == 0))
            {
                ResolvedEnd = order.Geometry.Start;
                ResolvedEndFraction = 0m;
            }
            else if (directedPath?.Status == BattleDirectedPathStatus.Completed)
            {
                ResolvedEnd = order.Geometry.End;
                ResolvedEndFraction = 1m;
            }
            else if (directedPath?.Status == BattleDirectedPathStatus.Stopped ||
                directedPath?.Status == BattleDirectedPathStatus.PayloadReleased)
            {
                var entry = directedPath.Entries.LastOrDefault();
                var boundary = entry?.ShieldReaction?.Contact?.BoundaryContact?.Contact ??
                    entry?.Contact.ProtectionContact?.BastionContact?.BoundaryContact?.Contact;
                if (boundary.HasValue)
                {
                    ResolvedEnd = boundary.Value.EntryPoint;
                    ResolvedEndFraction = boundary.Value.EntryFraction;
                }
            }
        }
    }
}
