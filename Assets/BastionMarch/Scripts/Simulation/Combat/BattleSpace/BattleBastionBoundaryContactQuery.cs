using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A contact with the interval of a declared exterior opening,
    /// not an additional hit or a claim that the interval is unobstructed.</summary>
    public sealed class BattleExteriorOpeningContact
    {
        public BastionExteriorOpening Opening { get; }
        public BattleBoundaryContact Contact { get; }

        internal BattleExteriorOpeningContact(BastionExteriorOpening opening, BattleBoundaryContact contact)
        {
            Opening = opening;
            Contact = contact;
        }
    }

    /// <summary>One structural boundary contact, with optional opening metadata.</summary>
    public sealed class BattleBastionBoundaryContact
    {
        public Guid ParticipantId { get; }
        public BastionHullFace? ExteriorFace { get; }
        public GridBoundarySegment? Partition { get; }
        public BattleBoundarySegment Boundary { get; }
        public BattleBoundaryContact Contact { get; }
        public IReadOnlyList<BattleExteriorOpeningContact> ExteriorOpenings { get; }
        // Interior passages do not yet have a geometric interval. This is
        // metadata of the partition, not evidence that the path hit the door.
        public BastionPartitionOpening PartitionOpening { get; }

        internal BattleBastionBoundaryContact(Guid participantId, BastionHullFace? exteriorFace,
            GridBoundarySegment? partition, BattleBoundarySegment boundary, BattleBoundaryContact contact,
            IEnumerable<BattleExteriorOpeningContact> exteriorOpenings, BastionPartitionOpening partitionOpening)
        {
            ParticipantId = participantId;
            ExteriorFace = exteriorFace;
            Partition = partition;
            Boundary = boundary;
            Contact = contact;
            ExteriorOpenings = Array.AsReadOnly(exteriorOpenings.ToArray());
            PartitionOpening = partitionOpening;
        }
    }

    /// <summary>Read-only narrow-phase query for one supplied bastion pose and
    /// its current structural layout. No damage, armor or traversal policy.</summary>
    public static class BattleBastionBoundaryContactQuery
    {
        public static IReadOnlyList<BattleBastionBoundaryContact> Assess(BattleParticipant participant,
            BattlePosition start, BattlePosition end)
        {
            var transform = new BattleBastionGeometryTransform(participant);
            var bastion = participant.Bastion;
            var contacts = new List<BattleBastionBoundaryContact>();
            foreach (var face in bastion.HullMask.EnumerateExteriorFaces())
            {
                var boundary = transform.ToBattleSegment(BastionLocalBoundarySegment.FromFace(face));
                if (!BattleBoundaryIntersection.TryIntersect(start, end, boundary, out var contact))
                    continue;

                var openings = new List<BattleExteriorOpeningContact>();
                foreach (var opening in bastion.GetExteriorOpenings(face))
                {
                    var interval = transform.ToBattleSegment(BastionLocalBoundarySegment.FromOpening(opening));
                    if (BattleBoundaryIntersection.TryIntersect(start, end, interval, out var openingContact))
                        openings.Add(new BattleExteriorOpeningContact(opening, openingContact));
                }
                contacts.Add(new BattleBastionBoundaryContact(participant.Id, face, null, boundary, contact,
                    openings.OrderBy(item => item.Contact.EntryFraction).ThenBy(item => item.Contact.ExitFraction), null));
            }

            foreach (var partition in BastionPartitionTopology.Capture(bastion))
            {
                var boundary = transform.ToBattleSegment(BastionLocalBoundarySegment.FromPartition(partition));
                if (!BattleBoundaryIntersection.TryIntersect(start, end, boundary, out var contact))
                    continue;
                BastionPartitionOpeningTopology.TryGet(bastion, partition, out var opening);
                contacts.Add(new BattleBastionBoundaryContact(participant.Id, null, partition, boundary, contact,
                    Array.Empty<BattleExteriorOpeningContact>(), opening));
            }

            // LINQ ordering is stable: equal fractions retain topology order,
            // exterior before interior. Equal-time contacts are not merged.
            return Array.AsReadOnly(contacts.OrderBy(item => item.Contact.EntryFraction)
                .ThenBy(item => item.Contact.ExitFraction).ToArray());
        }
    }
}
