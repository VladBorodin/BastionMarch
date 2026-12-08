using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One intersected region, not a resolved hit or firing decision.</summary>
    public sealed class BattleExteriorAttachmentContact
    {
        public Guid ParticipantId { get; }
        public Guid AttachmentId { get; }
        public int RegionIndex { get; }
        public BattleBounds Bounds { get; }
        public double EntryFraction { get; }
        public double ExitFraction { get; }
        public bool StartsInside { get; }
        public bool EndsInside { get; }

        internal BattleExteriorAttachmentContact(Guid participantId, Guid attachmentId,
            int regionIndex, BattleBounds bounds, double entryFraction, double exitFraction,
            bool startsInside, bool endsInside)
        {
            ParticipantId = participantId;
            AttachmentId = attachmentId;
            RegionIndex = regionIndex;
            Bounds = bounds;
            EntryFraction = entryFraction;
            ExitFraction = exitFraction;
            StartsInside = startsInside;
            EndsInside = endsInside;
        }
    }

    /// <summary>
    /// Read-only narrow-phase queries for the supplied pose and current attachments.
    /// The two purposes are independent. Never infer geometry from mounting or sprites.
    /// Regions are reported separately, including overlaps within one attachment.
    /// </summary>
    public static class BattleExteriorAttachmentContactQuery
    {
        public static IReadOnlyList<BattleExteriorAttachmentContact> AssessContacts(
            BattleParticipant participant, BattlePosition start, BattlePosition end) =>
            Assess(participant, start, end, false);

        public static IReadOnlyList<BattleExteriorAttachmentContact> AssessFireObstructions(
            BattleParticipant participant, BattlePosition start, BattlePosition end) =>
            Assess(participant, start, end, true);

        private static IReadOnlyList<BattleExteriorAttachmentContact> Assess(
            BattleParticipant participant, BattlePosition start, BattlePosition end, bool obstruction)
        {
            var transform = new BattleBastionGeometryTransform(participant);
            var contacts = new List<BattleExteriorAttachmentContact>();
            foreach (var attachment in participant.Bastion.ExteriorAttachments)
            {
                var regions = obstruction ? attachment.FireObstructionBounds : attachment.ContactBounds;
                for (int i = 0; i < regions.Count; i++)
                {
                    var bounds = transform.ToBattleBounds(regions[i]);
                    if (BattleEnvelopeIntersection.TryIntersect(start, end, bounds,
                        out double entry, out double exit))
                    {
                        contacts.Add(new BattleExteriorAttachmentContact(participant.Id, attachment.Id,
                            i, bounds, entry, exit, bounds.Contains(start), bounds.Contains(end)));
                    }
                }
            }
            return Array.AsReadOnly(contacts.OrderBy(item => item.EntryFraction)
                .ThenBy(item => item.ExitFraction).ThenBy(item => item.AttachmentId)
                .ThenBy(item => item.RegionIndex).ToArray());
        }
    }
}
