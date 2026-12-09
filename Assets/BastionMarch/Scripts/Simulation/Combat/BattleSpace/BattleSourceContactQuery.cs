using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleSourceContactStatus
    {
        Assessed,
        LegacyLaunchNotConfigured,
        SourceUnavailable,
        GeometryInvalid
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

        internal BattleSourceContactResult(BattleDeliverySegment segment, BattleSourceContactStatus status,
            IReadOnlyList<BattleBastionContact> contacts = null,
            IReadOnlyList<BattleExteriorAttachmentContact> fireObstructions = null)
        {
            Segment = segment;
            Status = status;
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
                return new BattleSourceContactResult(segment, BattleSourceContactStatus.Assessed, contacts, obstructions);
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
    }
}
