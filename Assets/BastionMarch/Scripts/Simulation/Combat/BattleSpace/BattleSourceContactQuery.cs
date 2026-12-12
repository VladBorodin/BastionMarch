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
        LaunchContextChanged,
        ContinuationClassified
    }

    public enum BattleSourcePortExitState
    {
        AwaitingExit,
        AtPort,
        Exited,
        Invalidated
    }

    /// <summary>One geometric exit opportunity carried by a direct flight.
    /// Does not certify that damage resolution allowed the flight to continue.</summary>
    public sealed class BattleSourcePortExitHistory
    {
        public BattleSourcePortExitState State { get; }
        public BattlePosition LastEnd { get; }
        internal BattleBoundarySegment Interval { get; }

        internal BattleSourcePortExitHistory(BattleSourcePortExitState state,
            BattlePosition lastEnd, BattleBoundarySegment interval)
        {
            State = state;
            LastEnd = lastEnd;
            Interval = interval;
        }

        internal BattleSourcePortExitHistory Invalidate(BattlePosition end) =>
            new BattleSourcePortExitHistory(State == BattleSourcePortExitState.Exited
                ? State : BattleSourcePortExitState.Invalidated, end, Interval);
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
        public BattleSourcePortExitHistory PortExitHistoryAfter { get; }

        internal BattleSourceContactResult(BattleDeliverySegment segment, BattleSourceContactStatus status,
            IReadOnlyList<BattleBastionContact> contacts = null,
            IReadOnlyList<BattleExteriorAttachmentContact> fireObstructions = null,
            BattleSourceLaunchPolicyStatus launchPolicyStatus = BattleSourceLaunchPolicyStatus.NotAssessed,
            IEnumerable<BattleBastionContact> permittedLaunchContacts = null,
            IEnumerable<BattleExteriorAttachmentContact> permittedLaunchFireObstructions = null,
            BattleBastionContact pendingPortExitAtEnd = null,
            BattleSourcePortExitHistory portExitHistoryAfter = null)
        {
            Segment = segment;
            Status = status;
            LaunchPolicyStatus = launchPolicyStatus;
            PermittedLaunchContacts = Array.AsReadOnly((permittedLaunchContacts ?? Array.Empty<BattleBastionContact>()).ToArray());
            PermittedLaunchFireObstructions = Array.AsReadOnly((permittedLaunchFireObstructions ??
                Array.Empty<BattleExteriorAttachmentContact>()).ToArray());
            PendingPortExitAtEnd = pendingPortExitAtEnd;
            PortExitHistoryAfter = portExitHistoryAfter ?? segment.PortExitHistory?.Invalidate(segment.End);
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
            BattleSourceContactResult Result(BattleSourceLaunchPolicyStatus status) =>
                new BattleSourceContactResult(segment, BattleSourceContactStatus.Assessed, contacts, obstructions, status);

            var spatial = segment.Launch.Spatial;
            var frozen = spatial.LaunchConnection;
            var history = segment.PortExitHistory;
            var policy = segment.IsLaunchSegment ? BattleSourceLaunchPolicyStatus.InitialSegmentClassified
                : BattleSourceLaunchPolicyStatus.ContinuationClassified;

            if (!segment.IsLaunchSegment)
            {
                // Exterior attachments grant only an initial point exception.
                // A later segment needs no port history and must not regain it.
                if (frozen.Attachment != null && frozen.Opening == null)
                    return Result(policy);
                if (history == null)
                    return Result(BattleSourceLaunchPolicyStatus.ContinuationRequiresHistory);
                // Once consumed or invalidated, the exception never returns.
                if (history.State == BattleSourcePortExitState.Exited ||
                    history.State == BattleSourcePortExitState.Invalidated)
                    return Result(policy);
                if (frozen.Opening == null || history.LastEnd != segment.Start)
                    return Result(BattleSourceLaunchPolicyStatus.LaunchContextChanged);
            }

            var request = spatial.Order.Resources;
            var current = BattleWeaponLaunchPositionQuery.Assess(source, request.WeaponModuleId, request.MountKey);
            if (current.Status != BattleWeaponLaunchPositionStatus.Resolved ||
                current.Position.Value != spatial.LaunchPosition.Value ||
                (segment.IsLaunchSegment && spatial.LaunchPosition.Value != segment.Start) ||
                segment.Start == segment.End || !ReferenceEquals(current.Connection.Opening, frozen.Opening) ||
                !ReferenceEquals(current.Connection.Attachment, frozen.Attachment))
                return Result(BattleSourceLaunchPolicyStatus.LaunchContextChanged);

            var permitted = new List<BattleBastionContact>();
            var permittedObstructions = new List<BattleExteriorAttachmentContact>();
            if (frozen.Opening != null)
            {
                var interval = new BattleBastionGeometryTransform(source).ToBattleSegment(
                    BastionLocalBoundarySegment.FromOpening(frozen.Opening));
                if (!segment.IsLaunchSegment && (history.Interval.Start != interval.Start ||
                    history.Interval.End != interval.End))
                    return Result(BattleSourceLaunchPolicyStatus.LaunchContextChanged);
                // A cover may close after launch, before the flight reaches the port.
                // Keep raw contacts; invalidate the exception only when the segment
                // actually meets the intended port while its cover is closed.
                if (source.Bastion.TryGetExteriorOpeningProtection(frozen.Opening.Id, out var protection) &&
                    protection.Status == BastionExteriorOpeningProtectionStatus.Closed &&
                    contacts.Any(candidate => candidate.BoundaryContact != null &&
                        candidate.BoundaryContact.ExteriorOpenings.Any(port => ReferenceEquals(port.Opening, frozen.Opening))))
                    return Result(BattleSourceLaunchPolicyStatus.LaunchContextChanged);
                return ClassifyPort(segment, contacts, obstructions, interval, policy);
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
                policy, permitted, permittedObstructions);
        }

        private static BattleSourceContactResult ClassifyPort(BattleDeliverySegment segment,
            IReadOnlyList<BattleBastionContact> contacts, IReadOnlyList<BattleExteriorAttachmentContact> obstructions,
            BattleBoundarySegment interval, BattleSourceLaunchPolicyStatus policy)
        {
            var opening = segment.Launch.Spatial.LaunchConnection.Opening;
            var history = segment.PortExitHistory;
            bool onPort = !segment.IsLaunchSegment && history.State == BattleSourcePortExitState.AtPort;
            var origin = segment.Launch.Spatial.LaunchPosition.Value;
            bool vertical = interval.Start.X == interval.End.X;
            decimal plane = vertical ? interval.Start.X : interval.Start.Y;
            decimal inside = vertical ? origin.X : origin.Y;
            decimal start = vertical ? segment.Start.X : segment.Start.Y;
            decimal end = vertical ? segment.End.X : segment.End.Y;
            bool Inward(decimal value) => inside < plane ? value < plane : value > plane;
            bool Outward(decimal value) => inside < plane ? value > plane : value < plane;

            BattleSourceContactResult Result(BattleSourcePortExitState state,
                BattleBastionContact permitted = null, BattleBastionContact pending = null) =>
                new BattleSourceContactResult(segment, BattleSourceContactStatus.Assessed, contacts, obstructions,
                    policy, permitted == null ? Array.Empty<BattleBastionContact>() : new[] { permitted },
                    pendingPortExitAtEnd: pending, portExitHistoryAfter:
                    new BattleSourcePortExitHistory(state, segment.End, interval));

            if (inside == plane || (onPort ? start != plane || !IsStrictlyInside(interval, segment.Start) : !Inward(start)))
                return Result(BattleSourcePortExitState.Invalidated);

            BattleBastionContact pendingExit = null;
            foreach (var candidate in contacts)
            {
                var boundary = candidate.BoundaryContact;
                if (boundary == null || !boundary.ExteriorFace.HasValue || boundary.ExteriorFace.Value != opening.Face)
                    continue;
                foreach (var port in boundary.ExteriorOpenings)
                {
                    if (!ReferenceEquals(port.Opening, opening) ||
                        !IsStrictlyInside(interval, port.Contact.EntryPoint) ||
                        boundary.Contact.EntryFraction != port.Contact.EntryFraction)
                        continue;
                    if (Outward(end) && ((!onPort && boundary.Contact.Kind == BattleBoundaryContactKind.Crossing &&
                        port.Contact.Kind == BattleBoundaryContactKind.Crossing) ||
                        (onPort && boundary.Contact.Kind == BattleBoundaryContactKind.Touch &&
                        port.Contact.Kind == BattleBoundaryContactKind.Touch && port.Contact.EntryFraction == 0m)))
                        return Result(BattleSourcePortExitState.Exited, permitted: candidate);
                    if (!onPort && end == plane && port.Contact.Kind == BattleBoundaryContactKind.Touch &&
                        port.Contact.EntryFraction == 1m)
                        pendingExit = candidate;
                }
            }

            // Do not carry an unfinished opportunity past another potential contact,
            // an obstruction, or a discontinuity. Never create it on a later step.
            if (obstructions.Count == 0 && pendingExit != null && contacts.Count == 1)
                return Result(BattleSourcePortExitState.AtPort, pending: pendingExit);
            if (!onPort && Inward(end) && contacts.Count == 0 && obstructions.Count == 0)
                return Result(BattleSourcePortExitState.AwaitingExit);
            return Result(BattleSourcePortExitState.Invalidated);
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
