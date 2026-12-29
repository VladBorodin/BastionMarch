using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Candidate overlap with an envelope, not a solid hull hit.</summary>
    public sealed class BattleEnvelopeContact
    {
        public Guid ParticipantId { get; }
        public BattleBounds Bounds { get; }
        public double EntryFraction { get; }
        public double ExitFraction { get; }
        public bool StartsInside { get; }
        public bool EndsInside { get; }
        public bool IsSource { get; }

        internal BattleEnvelopeContact(Guid participantId, BattleBounds bounds,
            double entryFraction, double exitFraction, bool startsInside, bool endsInside, bool isSource)
        {
            ParticipantId = participantId;
            Bounds = bounds;
            EntryFraction = entryFraction;
            ExitFraction = exitFraction;
            StartsInside = startsInside;
            EndsInside = endsInside;
            IsSource = isSource;
        }
    }

    public sealed class BattleEnvelopeContactResult
    {
        public BattleDeliverySegment Segment { get; }
        public IReadOnlyList<BattleEnvelopeContact> Contacts { get; }
        // No usable envelope: absence of a candidate is not proof of empty space.
        public IReadOnlyList<Guid> UnresolvedParticipantIds { get; }
        // Configured source geometry is evaluated independently of the broad phase.
        public BattleSourceContactResult SourceContacts { get; }

        internal BattleEnvelopeContactResult(BattleDeliverySegment segment,
            IEnumerable<BattleEnvelopeContact> contacts, IEnumerable<Guid> unresolved, BattleSourceContactResult sourceContacts)
        {
            Segment = segment;
            SourceContacts = sourceContacts;
            Contacts = Array.AsReadOnly(contacts.OrderBy(item => item.EntryFraction)
                .ThenBy(item => item.ParticipantId).ToArray());
            UnresolvedParticipantIds = Array.AsReadOnly(unresolved.OrderBy(id => id).ToArray());
        }
    }

    /// <summary>
    /// Broad-phase geometry and configured source contacts against the supplied spatial snapshot.
    /// No mutation, protection checks, intel filtering, or flight termination.
    /// </summary>
    public static class BattleEnvelopeContactQuery
    {
        public static BattleEnvelopeContactResult Assess(BattleSpace space, BattleDeliverySegment segment)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));
            if (segment == null)
                throw new ArgumentNullException(nameof(segment));

            var contacts = new List<BattleEnvelopeContact>();
            var unresolved = new List<Guid>();
            foreach (var participant in space.OnPath(segment.Launch.TargetPlane, segment.Launch.SourceParticipantId))
            {
                if (!TryGetEnvelope(participant, out var bounds))
                {
                    unresolved.Add(participant.Id);
                    continue;
                }

                if (BattleEnvelopeIntersection.TryIntersect(segment.Start, segment.End, bounds,
                    out double entry, out double exit))
                {
                    contacts.Add(new BattleEnvelopeContact(participant.Id, bounds, entry, exit,
                        bounds.Contains(segment.Start), bounds.Contains(segment.End),
                        participant.Id == segment.Launch.SourceParticipantId));
                }
            }

            return new BattleEnvelopeContactResult(segment, contacts, unresolved,
                BattleSourceContactQuery.Assess(space, segment));
        }

        /// <summary>Conservative contact envelope; not an occupancy or movement bound.
        /// Returns false if any required region cannot be represented.</summary>
        public static bool TryGetEnvelope(BattleParticipant participant, out BattleBounds bounds)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            bounds = default;
            if (!participant.HasGeometry)
                return false;

            try
            {
                decimal halfWidth = participant.Geometry.Width / 2m;
                var min = new BattlePosition(participant.Position.X - halfWidth, participant.Position.Y);
                var max = new BattlePosition(participant.Position.X + halfWidth,
                    participant.Position.Y + participant.Geometry.Height);
                // Extreme coordinates or dimensions can collapse a decimal interval.
                if (max.X <= min.X || max.Y <= min.Y)
                    return false;
                if (participant.Bastion != null)
                {
                    var transform = new BattleBastionGeometryTransform(participant);
                    foreach (var attachment in participant.Bastion.ExteriorAttachments)
                    {
                        foreach (var region in attachment.ContactBounds)
                        {
                            var world = transform.ToBattleBounds(region);
                            min = new BattlePosition(Math.Min(min.X, world.Min.X), Math.Min(min.Y, world.Min.Y));
                            max = new BattlePosition(Math.Max(max.X, world.Max.X), Math.Max(max.Y, world.Max.Y));
                        }
                    }
                }
                bounds = new BattleBounds(min, max);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
            catch (ArgumentException)
            {
                // A transformed region may collapse at extreme coordinates.
                // Never fall back to a smaller, potentially misleading envelope.
                return false;
            }
        }
    }
}
