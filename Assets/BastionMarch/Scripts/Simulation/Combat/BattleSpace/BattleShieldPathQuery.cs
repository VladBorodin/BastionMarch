using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One field at one position along the path. Coincident raw
    /// contacts of the same field (e.g. at a corner) are grouped, not erased.
    /// Different modules retain separate groups, even at the same fraction.</summary>
    public sealed class BattleShieldPathContact
    {
        public BattleShieldGeometryResult Geometry { get; }
        public Guid ModuleId => Geometry.ModuleId;
        public decimal EntryFraction { get; }
        public IReadOnlyList<BattleShieldBoundaryContact> Contacts { get; }
        public bool IsStrictCrossing => Contacts.Count == 1 &&
            Contacts[0].Contact.Kind == BattleBoundaryContactKind.Crossing;

        internal BattleShieldPathContact(BattleShieldGeometryResult geometry,
            decimal entryFraction, IEnumerable<BattleShieldBoundaryContact> contacts)
        {
            Geometry = geometry;
            EntryFraction = entryFraction;
            Contacts = Array.AsReadOnly(contacts.OrderBy(item => item.BoundaryIndex).ToArray());
        }
    }

    /// <summary>Geometric candidates in one participant pose. Complete does
    /// not mean that any field is active or that all contacts are resolvable.
    /// Unconfigured fields have no geometry and are not an error.</summary>
    public sealed class BattleShieldPathGeometry
    {
        public Guid ParticipantId { get; }
        public bool IsComplete { get; }
        public IReadOnlyList<BattleShieldGeometryResult> Fields { get; }
        public IReadOnlyList<BattleShieldPathContact> Contacts { get; }

        internal BattleShieldPathGeometry(Guid participantId, bool hasPose,
            BattleShieldGeometryResult[] fields)
        {
            ParticipantId = participantId;
            Fields = Array.AsReadOnly(fields);
            IsComplete = hasPose && fields.All(field => field.Status == BattleShieldGeometryStatus.Captured ||
                field.Status == BattleShieldGeometryStatus.Unconfigured);
            Contacts = Array.AsReadOnly(fields
                .Where(field => field.Status == BattleShieldGeometryStatus.Captured)
                .SelectMany(field => field.Contacts.GroupBy(item => item.Contact.EntryFraction)
                    .Select(group => new BattleShieldPathContact(field, group.Key, group)))
                .OrderBy(item => item.EntryFraction)
                .ThenBy(item => item.ModuleId)
                .ToArray());
        }
    }

    /// <summary>Collect all installed field candidates in one finite segment.
    /// Equal fractions of different fields have a stable provisional order by
    /// module identity. Opposite crossings of the same field remain distinct.
    /// This does not resolve corners, phase seams, eligibility, or impact loss.
    /// The delivery owner must interleave candidates with hull/other contacts.</summary>
    public static class BattleShieldPathQuery
    {
        public static BattleShieldPathGeometry Assess(BattleParticipant participant,
            BattlePosition start, BattlePosition end)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            if (participant.Bastion == null)
                throw new ArgumentException("A bastion participant is required.", nameof(participant));

            var fields = participant.Bastion.Modules.Where(module => module.Shield != null)
                .OrderBy(module => module.Id)
                .Select(module => BattleShieldGeometryQuery.Assess(participant, module.Id, start, end))
                .ToArray();
            return new BattleShieldPathGeometry(participant.Id, participant.HasGeometry, fields);
        }
    }
}
