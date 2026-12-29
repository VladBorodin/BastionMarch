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
        SourceFireObstruction,
        InteriorPayloadReleased
    }

    public enum BattleDirectedContactBlockReason
    {
        None,
        AmbiguousShieldBoundary,
        ShieldAssessmentUnresolved,
        ArmorAssessmentUnresolved,
        ExteriorAttachmentUnsupported,
        SmallParticipantUnsupported,
        InteriorGeometryUnresolved
    }

    /// <summary>One committed directed contact. Exactly one assessment is present.
    /// A shield reaction can terminate the original delivery independently of absorption.</summary>
    public sealed class BattleDirectedPathEntry
    {
        public BattleDeliveryPathContact Contact { get; }
        public BattleShieldPayloadAssessment ShieldReaction { get; }
        public BattleArmorBoundaryContactAssessment Armor { get; }
        public ArmorDirectedImpactKind Kind => ShieldReaction != null ? ShieldReaction.Contact.Kind : Armor.Kind;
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

    /// <summary>One ordered traversal, with independent kinetic and thermal
    /// units. Entries record the actual contact/channel order, not two whole
    /// traversals. An unresolved result retains only the committed prefix.</summary>
    public class BattleDirectedComponentsResolution
    {
        public BattleDeliveryContactOrder Order { get; }
        public BattleDirectedPathStatus Status { get; }
        public long IncomingKineticUnits { get; }
        public long IncomingThermalUnits { get; }
        public long RemainingKineticUnits { get; }
        public long RemainingThermalUnits { get; }
        public IReadOnlyList<BattleDirectedPathEntry> Entries { get; }
        public BattleDeliveryPathContact BlockedContact { get; }
        // Diagnostic only. Neither assessment is a committed contact or a retry token.
        public BattleDirectedContactBlockReason BlockReason { get; }
        public BattleShieldContactAssessment BlockedShieldAssessment { get; }
        public BattleArmorBoundaryContactAssessment BlockedArmorAssessment { get; }
        public BattleShieldPayloadAssessment ReleasedPayload { get; }
        public BattleInteriorPayloadRelease InteriorPayloadRelease { get; }
        public bool IsResolved => Status == BattleDirectedPathStatus.Completed ||
            Status == BattleDirectedPathStatus.Stopped || Status == BattleDirectedPathStatus.PayloadReleased ||
            Status == BattleDirectedPathStatus.InteriorPayloadReleased;
        public long? ResidualKineticUnits => IsResolved ? (long?)RemainingKineticUnits : null;
        public long? ResidualThermalUnits => IsResolved ? (long?)RemainingThermalUnits : null;

        internal BattleDirectedComponentsResolution(BattleDeliveryContactOrder order, BattleDirectedPathStatus status,
            long incomingKinetic, long incomingThermal, long remainingKinetic, long remainingThermal,
            IEnumerable<BattleDirectedPathEntry> entries, BattleDeliveryPathContact blockedContact,
            BattleShieldPayloadAssessment releasedPayload, BattleDirectedContactBlockReason blockReason,
            BattleShieldContactAssessment blockedShieldAssessment, BattleArmorBoundaryContactAssessment blockedArmorAssessment,
            BattleInteriorPayloadRelease interiorPayloadRelease = null)
        {
            Order = order;
            Status = status;
            IncomingKineticUnits = incomingKinetic;
            IncomingThermalUnits = incomingThermal;
            RemainingKineticUnits = remainingKinetic;
            RemainingThermalUnits = remainingThermal;
            Entries = Array.AsReadOnly(entries.ToArray());
            BlockedContact = blockedContact;
            BlockReason = blockReason;
            BlockedShieldAssessment = blockedShieldAssessment;
            BlockedArmorAssessment = blockedArmorAssessment;
            ReleasedPayload = releasedPayload;
            InteriorPayloadRelease = interiorPayloadRelease;
        }
    }

    /// <summary>Single-channel projection for the existing directed path API.
    /// On unresolved contact the remaining units are diagnostic, not a retry token.</summary>
    public sealed class BattleDirectedPathResolution : BattleDirectedComponentsResolution
    {
        public ArmorDirectedImpactKind Kind { get; }
        public long IncomingUnits => Kind == ArmorDirectedImpactKind.Kinetic ? IncomingKineticUnits : IncomingThermalUnits;
        public long RemainingAfterResolvedPrefix => Kind == ArmorDirectedImpactKind.Kinetic ? RemainingKineticUnits : RemainingThermalUnits;
        public long? ResidualUnits => IsResolved ? (long?)RemainingAfterResolvedPrefix : null;

        internal BattleDirectedPathResolution(BattleDeliveryContactOrder order, BattleDirectedPathStatus status,
            ArmorDirectedImpactKind kind, long incomingUnits, long remaining,
            IEnumerable<BattleDirectedPathEntry> entries, BattleDeliveryPathContact blockedContact = null,
            BattleShieldPayloadAssessment releasedPayload = null,
            BattleDirectedContactBlockReason blockReason = BattleDirectedContactBlockReason.None,
            BattleShieldContactAssessment blockedShieldAssessment = null,
            BattleArmorBoundaryContactAssessment blockedArmorAssessment = null,
            BattleInteriorPayloadRelease interiorPayloadRelease = null)
            : base(order, status, kind == ArmorDirectedImpactKind.Kinetic ? incomingUnits : 0L,
                kind == ArmorDirectedImpactKind.Thermal ? incomingUnits : 0L,
                kind == ArmorDirectedImpactKind.Kinetic ? remaining : 0L,
                kind == ArmorDirectedImpactKind.Thermal ? remaining : 0L,
                entries, blockedContact, releasedPayload, blockReason, blockedShieldAssessment, blockedArmorAssessment,
                interiorPayloadRelease)
        {
            Kind = kind;
        }
    }

    /// <summary>One committed abstract interior-area event. Its origin is the
    /// captured entry on the named interior side, not a new external hit.
    /// No area damage has been applied; this record is not a replay token.</summary>
    public sealed class BattleInteriorPayloadRelease
    {
        public BattleDeliverySegment Segment { get; }
        public BattleFireExecutionRecord Launch => Segment.Launch;
        public int IndividualIndex => Segment.ImpactBefore.IndividualIndex.Value;
        public BattleInteriorEntry Entry { get; }
        public BattlePosition Position => Entry.EntryPosition;
        public long ExplosiveUnits => Segment.ImpactBefore.ExplosiveUnits;
        public decimal? Radius => Launch.Action.ImpactProfile.ExplosiveRadius;
        // Frozen source metadata only; not a second budget or a replay token.
        public BattleInteriorEffectBudget InteriorEffectBudget => Launch.Action.ImpactProfile.InteriorEffectBudget;

        internal BattleInteriorPayloadRelease(BattleDeliverySegment segment, BattleInteriorEntry entry)
        {
            if (segment?.ImpactBefore == null || !segment.ImpactBefore.CanResolveIndividually ||
                !segment.ImpactBefore.IndividualIndex.HasValue || segment.ImpactBefore.ExplosiveUnits <= 0L ||
                entry == null || !entry.PenetratedResistance || entry.Kind != ArmorDirectedImpactKind.Kinetic)
                throw new InvalidOperationException("Invalid interior payload event.");
            Segment = segment;
            Entry = entry;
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

    /// <summary>One committed release of an independent game area effect.
    /// This is a historical event, not an area damage result or a replay token.
    /// The frozen launch and individual index identify the source of the release.
    /// No delivery bypass or directed remainder is inherited by the area effect.</summary>
    public sealed class BattleReleasedAreaEffect
    {
        public BattleDeliverySegment Segment { get; }
        public BattleFireExecutionRecord Launch => Segment.Launch;
        public int IndividualIndex => Segment.ImpactBefore.IndividualIndex.Value;
        public BattlePosition Position { get; }
        public long ExplosiveUnits { get; }
        public decimal? Radius => Launch.Action.ImpactProfile.ExplosiveRadius;
        public BattleShieldPayloadAssessment Trigger { get; }
        // A release belongs to the field actually struck, with no exception for the shooter.
        public int Plane => Trigger.Contact.Geometry.Plane;

        internal BattleReleasedAreaEffect(BattleDeliverySegment segment, BattleShieldPayloadAssessment trigger)
        {
            if (segment == null || trigger == null || trigger.Status != BattleShieldPayloadStatus.PayloadReleased ||
                !trigger.PayloadPosition.HasValue || trigger.ReleasedExplosiveUnits <= 0L ||
                segment.ImpactBefore == null || !segment.ImpactBefore.CanResolveIndividually ||
                !segment.ImpactBefore.IndividualIndex.HasValue ||
                segment.ImpactBefore.ExplosiveUnits != trigger.ReleasedExplosiveUnits)
                throw new InvalidOperationException("Invalid actual area-effect release.");
            Segment = segment;
            Trigger = trigger;
            Position = trigger.PayloadPosition.Value;
            ExplosiveUnits = trigger.ReleasedExplosiveUnits;
        }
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
        // Single-channel compatibility view; null for an actual mixed traversal.
        public BattleDirectedPathResolution DirectedPath => DirectedComponents as BattleDirectedPathResolution;
        public BattleDirectedComponentsResolution DirectedComponents { get; }
        public BattleReleasedAreaEffect ReleasedAreaEffect { get; }
        public BattleInteriorPayloadRelease InteriorPayloadRelease => DirectedComponents?.InteriorPayloadRelease;
        // Null for a skipped profile; an unspent payload at a terminal or
        // unresolved contact is diagnostic, not permission to resume/release.
        public long? RemainingExplosiveUnits { get; }
        // Decimal boundary geometry, never a reconstructed double ordering key.
        public BattlePosition? ResolvedEnd { get; }
        public decimal? ResolvedEndFraction { get; }
        public bool EndsFlight => Status == BattleDeliveryImpactStatus.ImpactDepleted ||
            (DirectedComponents != null && DirectedComponents.Status != BattleDirectedPathStatus.Completed);

        internal BattleDeliveryImpactResolution(BattleDeliveryContactOrder order,
            BattleDeliveryImpactStatus status, BattleDirectedComponentsResolution directedPath = null)
        {
            Order = order;
            Status = status;
            DirectedComponents = directedPath;
            if (directedPath != null)
            {
                if (directedPath.Status == BattleDirectedPathStatus.PayloadReleased)
                {
                    ReleasedAreaEffect = new BattleReleasedAreaEffect(order.Geometry.Segment, directedPath.ReleasedPayload);
                    RemainingExplosiveUnits = 0L;
                }
                else if (directedPath.Status == BattleDirectedPathStatus.InteriorPayloadReleased)
                    RemainingExplosiveUnits = 0L;
                else
                    RemainingExplosiveUnits = order.Geometry.Segment.ImpactBefore.ExplosiveUnits;
            }
            if (status == BattleDeliveryImpactStatus.ImpactDepleted ||
                (directedPath?.Status == BattleDirectedPathStatus.Stopped &&
                    directedPath.IncomingKineticUnits == 0L && directedPath.IncomingThermalUnits == 0L))
            {
                ResolvedEnd = order.Geometry.Start;
                ResolvedEndFraction = 0m;
            }
            else if (directedPath?.Status == BattleDirectedPathStatus.Completed)
            {
                ResolvedEnd = order.Geometry.End;
                ResolvedEndFraction = 1m;
            }
            else if (directedPath?.Status == BattleDirectedPathStatus.InteriorPayloadReleased)
            {
                ResolvedEnd = InteriorPayloadRelease.Position;
                ResolvedEndFraction = InteriorPayloadRelease.Entry.EntryFraction;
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
