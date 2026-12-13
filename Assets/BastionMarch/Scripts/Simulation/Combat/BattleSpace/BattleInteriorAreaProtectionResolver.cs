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
        public BattleArmorBoundaryContactAssessment PartitionContact { get; }
        public long RemainingUnits => PartitionContact?.ResidualUnits ?? Share.AllocatedUnits;
        public long AbsorbedUnits => Share.AllocatedUnits - RemainingUnits;
        public long AvailableUnits => Status == BattleInteriorAreaShareStatus.Reached ? RemainingUnits : 0L;
        public long UnresolvedUnits => RemainingUnits - AvailableUnits;

        internal BattleInteriorAreaShareResolution(BattleInteriorAreaShare share,
            BattleInteriorAreaShareStatus status, BattleArmorBoundaryContactAssessment partitionContact = null)
        {
            Share = share;
            Status = status;
            PartitionContact = partitionContact;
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

    // First slice: origin and one adjacent volume via one unambiguous
    // partition. The original entry face is not a second contact. Other
    // paths remain unresolved rather than inheriting a delivery exception.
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
            BattleInteriorAreaShareResolution Result(BattleInteriorAreaShareStatus status,
                BattleArmorBoundaryContactAssessment assessment = null) =>
                new BattleInteriorAreaShareResolution(share, status, assessment);
            if (share.AllocatedUnits == 0L)
                return Result(BattleInteriorAreaShareStatus.NoUnits);
            if (share.IsOrigin)
                return Result(BattleInteriorAreaShareStatus.Reached);

            var start = plan.Effect.Position;
            var end = share.ClosestPoint;
            if (start == end || share.ParticipantId != origin.ParticipantId)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);

            // The complete open segment must lie in the confirmed origin.
            // Its endpoint must touch the actual destination at one partition.
            // This excludes routes along a face, across gaps or through a third volume.
            var geometry = BattleInteriorVolumeQuery.Assess(participant, start, end);
            if (!geometry.IsComplete || geometry.Contacts.Count(item => item.Kind == BattleInteriorContactKind.InteriorSpan) != 1 ||
                !geometry.Contacts.Any(item => SameVolume(item, origin) && item.Kind == BattleInteriorContactKind.InteriorSpan &&
                    item.EntryFraction == 0m && item.ExitFraction == 1m) ||
                !geometry.Contacts.Any(item => SameVolume(item, share) && item.Kind == BattleInteriorContactKind.BoundaryOnly &&
                    item.EntryFraction == 1m && item.ExitFraction == 1m))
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
            if (startContacts.Length != 1 || contacts.Count != 2)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            var terminal = contacts.Single(item => !ReferenceEquals(item, startContacts[0]));
            if (!terminal.Partition.HasValue || terminal.Contact.Kind != BattleBoundaryContactKind.Touch ||
                terminal.Contact.EntryFraction != 1m || terminal.Contact.ExitFraction != 1m ||
                terminal.Contact.EntryPoint == terminal.Boundary.Start || terminal.Contact.EntryPoint == terminal.Boundary.End)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            var partition = terminal.Partition.Value;
            bool adjacent = (ContainsCell(origin, partition.CellA) && ContainsCell(share, partition.CellB)) ||
                (ContainsCell(origin, partition.CellB) && ContainsCell(share, partition.CellA));
            if (!adjacent)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);

            // Reuse the game's existing area-boundary policy against fresh state.
            // No mutation is performed by that resolver for unresolved contacts.
            var armor = BattleArmorBoundaryDamageResolver.ResolveAreaPartition(participant, partition,
                start, end, share.AllocatedUnits);
            if (!armor.IsResolved)
                return Result(BattleInteriorAreaShareStatus.PartitionUnresolved, armor);
            return Result(armor.ResidualUnits.Value == 0L ? BattleInteriorAreaShareStatus.Absorbed :
                BattleInteriorAreaShareStatus.Reached, armor);
        }

        private static bool SameVolume(BattleInteriorVolumeContact volume, BattleInteriorAreaShare share) =>
            volume.ParticipantId == share.ParticipantId && volume.ModuleId == share.ModuleId &&
            volume.Anchor.Equals(share.Anchor) && volume.Size.Width == share.Size.Width &&
            volume.Size.Height == share.Size.Height && volume.Bounds.Min == share.Bounds.Min &&
            volume.Bounds.Max == share.Bounds.Max;

        private static bool ContainsCell(BattleInteriorAreaShare volume, GridPosition cell) =>
            cell.X >= volume.Anchor.X && cell.Deck >= volume.Anchor.Deck &&
            (long)cell.X < (long)volume.Anchor.X + volume.Size.Width &&
            (long)cell.Deck < (long)volume.Anchor.Deck + volume.Size.Height;
    }
}
