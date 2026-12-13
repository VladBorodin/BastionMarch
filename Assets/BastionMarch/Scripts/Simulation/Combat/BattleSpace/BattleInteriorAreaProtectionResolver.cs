using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleInteriorAreaShareStatus
    {
        NoUnits,
        Reached,
        Absorbed,
        PathUnavailable,
        PartitionUnresolved
    }

    /// <summary>One phase-owned result for a reserved game-unit share.
    /// A reached volume is not yet a module or crew damage result.</summary>
    public sealed class BattleInteriorAreaShareResolution
    {
        public BattleInteriorAreaShare Share { get; }
        public BattleInteriorAreaShareStatus Status { get; }
        // Compatibility projection: last attempted contact, not the whole path.
        public BattleArmorBoundaryContactAssessment PartitionContact => PartitionContacts.LastOrDefault();
        public IReadOnlyList<BattleArmorBoundaryContactAssessment> PartitionContacts { get; }
        public long RemainingUnits { get; }
        public long AbsorbedUnits => Share.AllocatedUnits - RemainingUnits;
        public long AvailableUnits => Status == BattleInteriorAreaShareStatus.Reached ? RemainingUnits : 0L;
        public long UnresolvedUnits => RemainingUnits - AvailableUnits;

        internal BattleInteriorAreaShareResolution(BattleInteriorAreaShare share,
            BattleInteriorAreaShareStatus status, IEnumerable<BattleArmorBoundaryContactAssessment> partitionContacts = null)
        {
            Share = share;
            Status = status;
            PartitionContacts = Array.AsReadOnly((partitionContacts ??
                Array.Empty<BattleArmorBoundaryContactAssessment>()).ToArray());
            RemainingUnits = PartitionContacts.LastOrDefault(item => item.IsResolved)?.ResidualUnits ??
                share.AllocatedUnits;
        }
    }

    /// <summary>Conserved game-unit accounting, not an additional effect or
    /// permission to replay. Includes unassigned and unsupported shares.</summary>
    public sealed class BattleInteriorAreaProtectionResolution
    {
        public BattleInteriorAreaPlan Plan { get; }
        public IReadOnlyList<BattleInteriorAreaShareResolution> Shares { get; }
        public long AbsorbedUnits { get; }
        public long AvailableUnits { get; }
        public long UnresolvedUnits => Plan.Effect.ExplosiveUnits - AbsorbedUnits - AvailableUnits;

        internal BattleInteriorAreaProtectionResolution(BattleInteriorAreaPlan plan,
            IEnumerable<BattleInteriorAreaShareResolution> shares)
        {
            Plan = plan;
            Shares = Array.AsReadOnly(shares.ToArray());
            AbsorbedUnits = Shares.Sum(item => item.AbsorbedUnits);
            AvailableUnits = Shares.Sum(item => item.AvailableUnits);
        }
    }

    // A continuous internal sample follows an ordered chain of layout volumes.
    // The original entry face is not a second contact. Ambiguous paths remain
    // unresolved rather than inheriting a delivery exception.
    // Only the owning phase calls this mutating resolver, once per plan.
    internal static class BattleInteriorAreaProtectionResolver
    {
        internal static BattleInteriorAreaProtectionResolution Resolve(BattleSpace pose,
            BattleInteriorAreaPlan plan)
        {
            if (plan.Status != BattleInteriorAreaPlanStatus.Planned)
                return new BattleInteriorAreaProtectionResolution(plan, Array.Empty<BattleInteriorAreaShareResolution>());
            var origin = plan.Shares.Single(item => item.IsOrigin);
            if (!pose.TryGetParticipant(origin.ParticipantId, out var participant) ||
                participant.Bastion == null || !participant.HasGeometry)
                return new BattleInteriorAreaProtectionResolution(plan, plan.Shares.Select(item =>
                    new BattleInteriorAreaShareResolution(item, BattleInteriorAreaShareStatus.PathUnavailable)));
            return new BattleInteriorAreaProtectionResolution(plan, plan.Shares.Select(item =>
                ResolveShare(participant, plan, origin, item)));
        }

        private static BattleInteriorAreaShareResolution ResolveShare(BattleParticipant participant,
            BattleInteriorAreaPlan plan, BattleInteriorAreaShare origin, BattleInteriorAreaShare share)
        {
            var applied = new List<BattleArmorBoundaryContactAssessment>();
            BattleInteriorAreaShareResolution Result(BattleInteriorAreaShareStatus status) =>
                new BattleInteriorAreaShareResolution(share, status, applied);
            if (share.AllocatedUnits == 0L)
                return Result(BattleInteriorAreaShareStatus.NoUnits);
            if (share.IsOrigin)
                return Result(BattleInteriorAreaShareStatus.Reached);

            var start = plan.Effect.Position;
            var end = share.ClosestPoint;
            if (start == end || share.ParticipantId != origin.ParticipantId)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);

            // Validate the entire geometric chain before any state change.
            // Its open interval must be covered by distinct contiguous volumes,
            // followed by exactly one terminal destination touch.
            var geometry = BattleInteriorVolumeQuery.Assess(participant, start, end);
            if (!geometry.IsComplete)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            var spans = geometry.Contacts.Where(item => item.Kind == BattleInteriorContactKind.InteriorSpan)
                .OrderBy(item => item.EntryFraction).ToArray();
            var destinations = geometry.Contacts.Where(item => SameVolume(item, share) &&
                item.Kind == BattleInteriorContactKind.BoundaryOnly && item.EntryFraction == 1m &&
                item.ExitFraction == 1m).ToArray();
            if (spans.Length == 0 || !SameVolume(spans[0], origin) || spans[0].EntryFraction != 0m ||
                spans[spans.Length - 1].ExitFraction != 1m || destinations.Length != 1 ||
                geometry.Contacts.Count != spans.Length + 1)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            for (int i = 1; i < spans.Length; i++)
                if (spans[i - 1].ExitFraction != spans[i].EntryFraction)
                    return Result(BattleInteriorAreaShareStatus.PathUnavailable);

            IReadOnlyList<BattleBastionBoundaryContact> contacts;
            try
            {
                contacts = BattleBastionBoundaryContactQuery.Assess(participant, start, end);
            }
            catch (ArithmeticException)
            {
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            }
            catch (ArgumentException)
            {
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            }
            var entryFace = plan.Effect.Entry.Boundary.Armor.ExteriorFace;
            // Only the exact recorded origin face may be excluded, and only
            // as an isolated touch at the start of this internal sample.
            var startContacts = contacts.Where(item => item.Contact.EntryFraction == 0m &&
                item.Contact.ExitFraction == 0m && item.Contact.Kind == BattleBoundaryContactKind.Touch &&
                entryFace.HasValue && item.ExteriorFace.HasValue && item.ExteriorFace.Value.Equals(entryFace.Value)).ToArray();
            if (startContacts.Length != 1 || contacts.Count != spans.Length + 1)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            var partitions = contacts.Where(item => !ReferenceEquals(item, startContacts[0]))
                .OrderBy(item => item.Contact.EntryFraction).ToArray();
            for (int i = 0; i < partitions.Length; i++)
            {
                var contact = partitions[i];
                var from = spans[i];
                bool terminal = i == spans.Length - 1;
                var to = terminal ? destinations[0] : spans[i + 1];
                if (!contact.Partition.HasValue || contact.Contact.Kind != (terminal
                        ? BattleBoundaryContactKind.Touch : BattleBoundaryContactKind.Crossing) ||
                    contact.Contact.EntryFraction != from.ExitFraction ||
                    contact.Contact.ExitFraction != from.ExitFraction ||
                    contact.Contact.EntryFraction != to.EntryFraction ||
                    contact.Contact.EntryPoint == contact.Boundary.Start ||
                    contact.Contact.EntryPoint == contact.Boundary.End ||
                    !from.Bounds.Contains(contact.Contact.EntryPoint) || !to.Bounds.Contains(contact.Contact.EntryPoint))
                    return Result(BattleInteriorAreaShareStatus.PathUnavailable);
                var partition = contact.Partition.Value;
                bool adjacent = (ContainsCell(from, partition.CellA) && ContainsCell(to, partition.CellB)) ||
                    (ContainsCell(from, partition.CellB) && ContainsCell(to, partition.CellA));
                if (!adjacent)
                    return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            }

            // Each share retains its own budget. Fresh protection state is
            // shared by all samples; unresolved suffixes never restore units.
            long remaining = share.AllocatedUnits;
            foreach (var contact in partitions)
            {
                var armor = BattleArmorBoundaryDamageResolver.ResolveAreaPartition(participant,
                    contact.Partition.Value, start, end, remaining);
                applied.Add(armor);
                if (!armor.IsResolved)
                    return Result(BattleInteriorAreaShareStatus.PartitionUnresolved);
                remaining = armor.ResidualUnits.Value;
                if (remaining == 0L)
                    return Result(BattleInteriorAreaShareStatus.Absorbed);
            }
            return Result(BattleInteriorAreaShareStatus.Reached);
        }

        private static bool SameVolume(BattleInteriorVolumeContact volume, BattleInteriorAreaShare share) =>
            volume.ParticipantId == share.ParticipantId && volume.ModuleId == share.ModuleId &&
            volume.Anchor.Equals(share.Anchor) && volume.Size.Width == share.Size.Width &&
            volume.Size.Height == share.Size.Height && volume.Bounds.Min == share.Bounds.Min &&
            volume.Bounds.Max == share.Bounds.Max;

        private static bool ContainsCell(BattleInteriorVolumeContact volume, GridPosition cell) =>
            cell.X >= volume.Anchor.X && cell.Deck >= volume.Anchor.Deck &&
            (long)cell.X < (long)volume.Anchor.X + volume.Size.Width &&
            (long)cell.Deck < (long)volume.Anchor.Deck + volume.Size.Height;
    }
}
