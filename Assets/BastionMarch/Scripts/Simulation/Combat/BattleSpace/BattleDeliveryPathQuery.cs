using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleDeliveryLaunchDisposition
    {
        Ordinary,
        PermittedLaunchExit,
        PendingLaunchExit
    }

    /// <summary>A candidate on the common segment. A non-bastion envelope is
    /// coarse geometry only; it is not a resolved impact or a structural hit.</summary>
    public sealed class BattleDeliveryPathContact
    {
        public Guid ParticipantId { get; }
        public double EntryFraction { get; }
        public double ExitFraction { get; }
        public BattleProtectionPathContact ProtectionContact { get; }
        public BattleEnvelopeContact EnvelopeContact { get; }
        public BattleDeliveryLaunchDisposition LaunchDisposition { get; }

        internal BattleDeliveryPathContact(BattleProtectionPathContact protection,
            BattleSourceContactResult source = null)
        {
            ProtectionContact = protection;
            ParticipantId = protection.ParticipantId;
            EntryFraction = protection.EntryFraction;
            ExitFraction = protection.ExitFraction;
            // Only the actual source's solid candidate can carry permission.
            // Shields retain their independent own-outgoing policy.
            var solid = protection.BastionContact;
            if (solid != null && source != null && source.Status == BattleSourceContactStatus.Assessed &&
                ParticipantId == source.Segment.Launch.SourceParticipantId)
            {
                if (source.PermittedLaunchContacts.Any(item => ReferenceEquals(item, solid)))
                    LaunchDisposition = BattleDeliveryLaunchDisposition.PermittedLaunchExit;
                else if (ReferenceEquals(source.PendingPortExitAtEnd, solid))
                    LaunchDisposition = BattleDeliveryLaunchDisposition.PendingLaunchExit;
            }
        }

        internal BattleDeliveryPathContact(BattleEnvelopeContact envelope)
        {
            EnvelopeContact = envelope;
            ParticipantId = envelope.ParticipantId;
            EntryFraction = envelope.EntryFraction;
            ExitFraction = envelope.ExitFraction;
        }
    }

    /// <summary>Equal ordering keys are grouped, never merged into one impact.
    /// Double precision equality does not prove physical coincidence.</summary>
    public sealed class BattleDeliveryPathContactGroup
    {
        public double EntryFraction { get; }
        public IReadOnlyList<BattleDeliveryPathContact> Contacts { get; }

        internal BattleDeliveryPathContactGroup(double fraction, IEnumerable<BattleDeliveryPathContact> contacts)
        {
            EntryFraction = fraction;
            Contacts = Array.AsReadOnly(contacts.ToArray());
        }
    }

    /// <summary>Geometry of one finite segment in a supplied roster snapshot.
    /// Incomplete geometry exposes diagnostic paths, but no usable global order.
    /// A complete result is not proof of resolved eligibility or damage.</summary>
    public sealed class BattleDeliveryPathGeometry
    {
        public BattlePosition Start { get; }
        public BattlePosition End { get; }
        public BattleDeliverySegment Segment { get; }
        public BattleSourceContactResult SourceContacts { get; }
        // Independent source-policy diagnostic: a complete geometric path
        // alone does not establish a configured launch or continuation history.
        public bool IsSourcePolicyComplete => Segment == null || (SourceContacts != null &&
            SourceContacts.Status == BattleSourceContactStatus.Assessed &&
            SourceContacts.LaunchPolicyStatus != BattleSourceLaunchPolicyStatus.NotAssessed &&
            SourceContacts.LaunchPolicyStatus != BattleSourceLaunchPolicyStatus.ContinuationRequiresHistory);
        // Fire-only regions are not duplicate damage candidates. A future
        // traversal must consider these intervals in addition to Contacts.
        public IReadOnlyList<BattleExteriorAttachmentContact> UnpermittedSourceFireObstructions { get; }
        public IReadOnlyList<BattleProtectionPathGeometry> BastionPaths { get; }
        public IReadOnlyList<Guid> UnresolvedParticipantIds { get; }
        public bool IsComplete => UnresolvedParticipantIds.Count == 0;
        public IReadOnlyList<BattleDeliveryPathContactGroup> ContactGroups { get; }
        public IReadOnlyList<BattleDeliveryPathContact> Contacts { get; }

        internal BattleDeliveryPathGeometry(BattlePosition start, BattlePosition end,
            BattleDeliverySegment segment, BattleSourceContactResult sourceContacts,
            IEnumerable<BattleProtectionPathGeometry> bastionPaths, IEnumerable<Guid> unresolved,
            IEnumerable<BattleDeliveryPathContact> contacts)
        {
            Start = start;
            End = end;
            Segment = segment;
            SourceContacts = sourceContacts;
            UnpermittedSourceFireObstructions = Array.AsReadOnly(sourceContacts == null
                ? Array.Empty<BattleExteriorAttachmentContact>()
                : sourceContacts.FireObstructions.Where(item => !sourceContacts.PermittedLaunchFireObstructions
                    .Any(permitted => ReferenceEquals(permitted, item))).ToArray());
            BastionPaths = Array.AsReadOnly(bastionPaths.ToArray());
            UnresolvedParticipantIds = Array.AsReadOnly(unresolved.OrderBy(id => id).ToArray());
            Contacts = Array.AsReadOnly(IsComplete ? contacts.OrderBy(item => item.EntryFraction)
                .ThenBy(item => item.ParticipantId).ToArray() : Array.Empty<BattleDeliveryPathContact>());
            ContactGroups = Array.AsReadOnly(Contacts.GroupBy(item => item.EntryFraction)
                .Select(group => new BattleDeliveryPathContactGroup(group.Key, group)).ToArray());
        }
    }

    /// <summary>Collect paths in one plane, including launch geometry for directed fire.
    /// Bastions use narrow-phase geometry directly, because shields can extend
    /// beyond the existing envelope. Other participants contribute only coarse
    /// envelope contacts. Configured launch permission annotates the same
    /// source solid candidates; fire-only obstructions remain separate metadata.</summary>
    public static class BattleDeliveryPathQuery
    {
        public static BattleDeliveryPathGeometry Assess(BattleSpace space, BattlePosition start, BattlePosition end,
            int plane = 0) => AssessCore(space, start, end, plane, null);

        public static BattleDeliveryPathGeometry Assess(BattleSpace space, BattleDeliverySegment segment)
        {
            if (segment == null)
                throw new ArgumentNullException(nameof(segment));
            return AssessCore(space, segment.Start, segment.End, segment.Launch.TargetPlane, segment);
        }

        // The coordinator owns both queries against the same spatial snapshot.
        // Reuse the classified source contacts and proposed exit history.
        internal static BattleDeliveryPathGeometry AssessFromEnvelope(BattleSpace space,
            BattleEnvelopeContactResult envelope)
        {
            if (envelope == null)
                throw new ArgumentNullException(nameof(envelope));
            var segment = envelope.Segment;
            return AssessCore(space, segment.Start, segment.End, segment.Launch.TargetPlane, segment, envelope.SourceContacts);
        }

        private static BattleDeliveryPathGeometry AssessCore(BattleSpace space,
            BattlePosition start, BattlePosition end, int plane, BattleDeliverySegment segment,
            BattleSourceContactResult classifiedSource = null)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));

            var paths = new List<BattleProtectionPathGeometry>();
            var unresolved = new List<Guid>();
            var contacts = new List<BattleDeliveryPathContact>();
            var source = classifiedSource ?? (segment == null ? null : BattleSourceContactQuery.Assess(space, segment));
            foreach (var participant in space.OnPath(plane, segment?.Launch.SourceParticipantId))
            {
                if (participant.Bastion != null)
                {
                    var sourceForParticipant = source != null && source.Status == BattleSourceContactStatus.Assessed &&
                        participant.Id == segment.Launch.SourceParticipantId ? source : null;
                    var path = BattleProtectionPathQuery.Assess(participant, start, end, sourceForParticipant?.Contacts);
                    paths.Add(path);
                    if (!path.IsComplete)
                        unresolved.Add(participant.Id);
                    else
                        contacts.AddRange(path.Contacts.Select(item => new BattleDeliveryPathContact(item, sourceForParticipant)));
                    continue;
                }

                if (!BattleEnvelopeContactQuery.TryGetEnvelope(participant, out var bounds))
                {
                    unresolved.Add(participant.Id);
                    continue;
                }
                try
                {
                    if (BattleEnvelopeIntersection.TryIntersect(start, end, bounds, out double entry, out double exit))
                        contacts.Add(new BattleDeliveryPathContact(new BattleEnvelopeContact(participant.Id, bounds,
                            entry, exit, bounds.Contains(start), bounds.Contains(end),
                            segment != null && participant.Id == segment.Launch.SourceParticipantId)));
                }
                catch (ArithmeticException)
                {
                    unresolved.Add(participant.Id);
                }
                catch (ArgumentException)
                {
                    unresolved.Add(participant.Id);
                }
            }

            return new BattleDeliveryPathGeometry(start, end, segment, source, paths, unresolved, contacts);
        }
    }
}
