using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleSourceContactStatus
    {
        Assessed,
        LegacyLaunchNotConfigured,
        SourceUnavailable,
        GeometryInvalid
    }

    public enum BattleSourceLaunchPolicyStatus
    {
        NotAssessed,
        InitialSegmentClassified,
        ContinuationRequiresHistory,
        LaunchContextChanged
    }

    /// <summary>Actual segment contacts, not an obstruction verdict or damage result.
    /// The launch connection is preserved on Segment.Launch.Spatial.</summary>
    public sealed class BattleSourceContactResult
    {
        public BattleDeliverySegment Segment { get; }
        public BattleSourceContactStatus Status { get; }
        public IReadOnlyList<BattleBastionContact> Contacts { get; }
        public IReadOnlyList<BattleExteriorAttachmentContact> FireObstructions { get; }
        // Identity match only. A matching port can still be closed, touched at
        // its edge or crossed on re-entry. No contact is discarded here.
        public IReadOnlyList<BattleExteriorOpeningContact> LaunchOpeningContacts { get; }
        public BattleSourceLaunchPolicyStatus LaunchPolicyStatus { get; }
        // These are annotations of the raw contacts, not removed hits or a
        // guarantee that the delivery reaches this point unobstructed.
        public IReadOnlyList<BattleBastionContact> PermittedLaunchContacts { get; }
        public IReadOnlyList<BattleExteriorAttachmentContact> PermittedLaunchFireObstructions { get; }
        public BattleBastionContact PendingPortExitAtEnd { get; }

        internal BattleSourceContactResult(BattleDeliverySegment segment, BattleSourceContactStatus status,
            IReadOnlyList<BattleBastionContact> contacts = null,
            IReadOnlyList<BattleExteriorAttachmentContact> fireObstructions = null,
            BattleSourceLaunchPolicyStatus launchPolicyStatus = BattleSourceLaunchPolicyStatus.NotAssessed,
            IEnumerable<BattleBastionContact> permittedLaunchContacts = null,
            IEnumerable<BattleExteriorAttachmentContact> permittedLaunchFireObstructions = null,
            BattleBastionContact pendingPortExitAtEnd = null)
        {
            Segment = segment;
            Status = status;
            LaunchPolicyStatus = launchPolicyStatus;
            PermittedLaunchContacts = Array.AsReadOnly((permittedLaunchContacts ?? Array.Empty<BattleBastionContact>()).ToArray());
            PermittedLaunchFireObstructions = Array.AsReadOnly((permittedLaunchFireObstructions ??
                Array.Empty<BattleExteriorAttachmentContact>()).ToArray());
            PendingPortExitAtEnd = pendingPortExitAtEnd;
            Contacts = Array.AsReadOnly((contacts ?? Array.Empty<BattleBastionContact>()).ToArray());
            FireObstructions = Array.AsReadOnly((fireObstructions ?? Array.Empty<BattleExteriorAttachmentContact>()).ToArray());
            var opening = segment.Launch.Spatial.LaunchConnection?.Opening;
            LaunchOpeningContacts = Array.AsReadOnly(Contacts.Where(item => item.BoundaryContact != null)
                .SelectMany(item => item.BoundaryContact.ExteriorOpenings)
                .Where(item => opening != null && ReferenceEquals(item.Opening, opening)).ToArray());
        }
    }

    /// <summary>Use the actual finite delivery segment, including spread and
    /// subsequent phase steps, against the source's current pose/layout.
    /// Never rerun nominal preflight, infer a clear exit or stop a flight.</summary>
    public static class BattleSourceContactQuery
    {
        public static BattleSourceContactResult Assess(BattleSpace space, BattleDeliverySegment segment)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));
            if (segment == null)
                throw new ArgumentNullException(nameof(segment));

            if (segment.Launch.Spatial.LaunchConnection == null)
                return new BattleSourceContactResult(segment, BattleSourceContactStatus.LegacyLaunchNotConfigured);
            if (!space.TryGetParticipant(segment.Launch.SourceParticipantId, out var source) ||
                source.Bastion == null || !source.HasGeometry)
                return new BattleSourceContactResult(segment, BattleSourceContactStatus.SourceUnavailable);

            try
            {
                // Fire-only regions may extend beyond the contact envelope.
                // Do not gate this query on a broad-phase source candidate.
                var contacts = BattleBastionContactQuery.Assess(source, segment.Start, segment.End);
                var obstructions = BattleExteriorAttachmentContactQuery.AssessFireObstructions(source, segment.Start, segment.End);
                return ClassifyLaunch(source, segment, contacts, obstructions);
            }
            catch (ArithmeticException)
            {
                return new BattleSourceContactResult(segment, BattleSourceContactStatus.GeometryInvalid);
            }
            catch (ArgumentException)
            {
                return new BattleSourceContactResult(segment, BattleSourceContactStatus.GeometryInvalid);
            }
        }

        private static BattleSourceContactResult ClassifyLaunch(BattleParticipant source,
            BattleDeliverySegment segment, IReadOnlyList<BattleBastionContact> contacts,
            IReadOnlyList<BattleExteriorAttachmentContact> obstructions)
        {
            BattleSourceContactResult Result(BattleSourceLaunchPolicyStatus policy) =>
                new BattleSourceContactResult(segment, BattleSourceContactStatus.Assessed, contacts, obstructions, policy);

            // A later segment can begin on the same coordinate as the muzzle.
            // Only explicit launch metadata grants eligibility, never equality alone.
            if (!segment.IsLaunchSegment)
                return Result(BattleSourceLaunchPolicyStatus.ContinuationRequiresHistory);

            var spatial = segment.Launch.Spatial;
            var frozen = spatial.LaunchConnection;
            var request = spatial.Order.Resources;
            var current = BattleWeaponLaunchPositionQuery.Assess(source, request.WeaponModuleId, request.MountKey);
            if (current.Status != BattleWeaponLaunchPositionStatus.Resolved ||
                current.Position.Value != segment.Start || spatial.LaunchPosition.Value != segment.Start ||
                segment.Start == segment.End || !ReferenceEquals(current.Connection.Opening, frozen.Opening) ||
                !ReferenceEquals(current.Connection.Attachment, frozen.Attachment))
                return Result(BattleSourceLaunchPolicyStatus.LaunchContextChanged);

            var permitted = new List<BattleBastionContact>();
            var permittedObstructions = new List<BattleExteriorAttachmentContact>();
            BattleBastionContact pending = null;
            if (frozen.Opening != null)
            {
                // The verified origin lies strictly within the source module;
                // crossing the intended exterior face therefore goes outward.
                var interval = new BattleBastionGeometryTransform(source).ToBattleSegment(
                    BastionLocalBoundarySegment.FromOpening(frozen.Opening));
                foreach (var candidate in contacts)
                {
                    var boundary = candidate.BoundaryContact;
                    if (boundary == null || !boundary.ExteriorFace.HasValue ||
                        boundary.ExteriorFace.Value != frozen.Opening.Face)
                        continue;
                    foreach (var port in boundary.ExteriorOpenings)
                    {
                        if (!ReferenceEquals(port.Opening, frozen.Opening))
                            continue;
                        if (boundary.Contact.Kind == BattleBoundaryContactKind.Crossing &&
                            port.Contact.Kind == BattleBoundaryContactKind.Crossing &&
                            boundary.Contact.EntryFraction == port.Contact.EntryFraction)
                            permitted.Add(candidate);
                        else if (port.Contact.Kind == BattleBoundaryContactKind.Touch &&
                            port.Contact.EntryFraction == 1m && IsStrictlyInside(interval, port.Contact.EntryPoint))
                            pending = candidate;
                    }
                }
            }
            else if (frozen.Attachment != null)
            {
                foreach (var candidate in contacts)
                    if (candidate.AttachmentContact != null && IsLaunchPointOnly(candidate.AttachmentContact, frozen.Attachment.Id))
                        permitted.Add(candidate);
                foreach (var obstruction in obstructions)
                    if (IsLaunchPointOnly(obstruction, frozen.Attachment.Id))
                        permittedObstructions.Add(obstruction);
            }

            return new BattleSourceContactResult(segment, BattleSourceContactStatus.Assessed, contacts, obstructions,
                BattleSourceLaunchPolicyStatus.InitialSegmentClassified, permitted, permittedObstructions, pending);
        }

        private static bool IsLaunchPointOnly(BattleExteriorAttachmentContact contact, Guid attachmentId) =>
            contact.AttachmentId == attachmentId && contact.StartsInside &&
            contact.EntryFraction == 0d && contact.ExitFraction == 0d;

        private static bool IsStrictlyInside(BattleBoundarySegment interval, BattlePosition point) =>
            interval.Start.X == interval.End.X
                ? point.X == interval.Start.X && point.Y > Math.Min(interval.Start.Y, interval.End.Y) &&
                    point.Y < Math.Max(interval.Start.Y, interval.End.Y)
                : point.Y == interval.Start.Y && point.X > Math.Min(interval.Start.X, interval.End.X) &&
                    point.X < Math.Max(interval.Start.X, interval.End.X);
    }
}
