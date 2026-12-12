using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A candidate on the common segment. A non-bastion envelope is
    /// coarse geometry only; it is not a resolved impact or a structural hit.</summary>
    public sealed class BattleDeliveryPathContact
    {
        public Guid ParticipantId { get; }
        public double EntryFraction { get; }
        public double ExitFraction { get; }
        public BattleProtectionPathContact ProtectionContact { get; }
        public BattleEnvelopeContact EnvelopeContact { get; }

        internal BattleDeliveryPathContact(BattleProtectionPathContact protection)
        {
            ProtectionContact = protection;
            ParticipantId = protection.ParticipantId;
            EntryFraction = protection.EntryFraction;
            ExitFraction = protection.ExitFraction;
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
            BastionPaths = Array.AsReadOnly(bastionPaths.ToArray());
            UnresolvedParticipantIds = Array.AsReadOnly(unresolved.OrderBy(id => id).ToArray());
            Contacts = Array.AsReadOnly(IsComplete ? contacts.OrderBy(item => item.EntryFraction)
                .ThenBy(item => item.ParticipantId).ToArray() : Array.Empty<BattleDeliveryPathContact>());
            ContactGroups = Array.AsReadOnly(Contacts.GroupBy(item => item.EntryFraction)
                .Select(group => new BattleDeliveryPathContactGroup(group.Key, group)).ToArray());
        }
    }

    /// <summary>Collect all participant paths without side/target filtering.
    /// Bastions use narrow-phase geometry directly, because shields can extend
    /// beyond the existing envelope. Other participants contribute only coarse
    /// envelope contacts. Source launch policy is separate metadata, not a
    /// second set of hits. The future owner must reconcile it with the path.</summary>
    public static class BattleDeliveryPathQuery
    {
        public static BattleDeliveryPathGeometry Assess(BattleSpace space, BattlePosition start, BattlePosition end) =>
            AssessCore(space, start, end, null);

        public static BattleDeliveryPathGeometry Assess(BattleSpace space, BattleDeliverySegment segment)
        {
            if (segment == null)
                throw new ArgumentNullException(nameof(segment));
            return AssessCore(space, segment.Start, segment.End, segment);
        }

        private static BattleDeliveryPathGeometry AssessCore(BattleSpace space,
            BattlePosition start, BattlePosition end, BattleDeliverySegment segment)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));

            var paths = new List<BattleProtectionPathGeometry>();
            var unresolved = new List<Guid>();
            var contacts = new List<BattleDeliveryPathContact>();
            foreach (var participant in space.Participants)
            {
                if (participant.Bastion != null)
                {
                    var path = BattleProtectionPathQuery.Assess(participant, start, end);
                    paths.Add(path);
                    if (!path.IsComplete)
                        unresolved.Add(participant.Id);
                    else
                        contacts.AddRange(path.Contacts.Select(item => new BattleDeliveryPathContact(item)));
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

            var source = segment == null ? null : BattleSourceContactQuery.Assess(space, segment);
            return new BattleDeliveryPathGeometry(start, end, segment, source, paths, unresolved, contacts);
        }
    }
}
