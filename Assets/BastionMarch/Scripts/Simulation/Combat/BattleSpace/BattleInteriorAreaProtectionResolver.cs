using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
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

    public enum BattleInteriorPressureShareStatus
    {
        NoUnits,
        OriginPending,
        PathUnavailable,
        Localized,
        IsolationUnknown,
        NotLocalized,
        OriginReached,
        Reached
    }

    /// <summary>Classification of a reserved abstract game share against the
    /// pre-resolution isolation state. Explicit delivery may make a share
    /// available to the reached volume, but no status applies damage.</summary>
    public sealed class BattleInteriorPressureShareAssessment
    {
        public BattleInteriorAreaShare Share { get; }
        public long AllocatedUnits { get; }
        public BattleInteriorPressureShareStatus Status { get; }
        public BattleBastionBoundaryContact Boundary { get; }
        public BattleInteriorIsolationAssessment Isolation { get; }
        public long LocalizedUnits => Isolation?.LocalizedPressureUnits ?? 0L;
        public long AvailableUnits => Status == BattleInteriorPressureShareStatus.OriginReached ||
            Status == BattleInteriorPressureShareStatus.Reached ? AllocatedUnits : 0L;

        internal BattleInteriorPressureShareAssessment(BattleInteriorAreaShare share, long allocatedUnits,
            BattleInteriorPressureShareStatus status, BattleBastionBoundaryContact boundary = null,
            BattleInteriorIsolationAssessment isolation = null)
        {
            Share = share;
            AllocatedUnits = allocatedUnits;
            Status = status;
            Boundary = boundary;
            Isolation = isolation;
        }
    }

    /// <summary>Conserved game-unit accounting, not an additional effect or
    /// permission to replay. Includes unassigned and unsupported shares.</summary>
    public sealed class BattleInteriorAreaProtectionResolution
    {
        public BattleInteriorAreaPlan Plan { get; }
        public IReadOnlyList<BattleInteriorAreaShareResolution> Shares { get; }
        public IReadOnlyList<BattleInteriorPressureShareAssessment> PressureShares { get; }
        // Classification only: a subset of UnresolvedUnits, not extra units.
        public long LocalizedPressureUnits { get; }
        // Historical delivered amount, before applying equipment effects.
        public long PressureAvailableUnits { get; }
        public IReadOnlyList<BattleInteriorPressureModuleEffectResolution> PressureModuleEffects { get; }
        public long AppliedPressureModuleUnits { get; }
        // Historical remainder after equipment, before any crew application.
        public long PressureRemainingUnits => PressureAvailableUnits - AppliedPressureModuleUnits;
        public IReadOnlyList<BattleInteriorPressureCrewPlan> PressureCrewPlans { get; }
        public long PlannedPressureCrewUnits { get; }
        public long AppliedPressureCrewUnits { get; }
        public long PressureUnspentUnits => PressureRemainingUnits - AppliedPressureCrewUnits;
        public long PendingPressureUnits => (Plan.Effect.InteriorEffectBudget?.PressureUnits ?? 0L) -
            LocalizedPressureUnits - PressureAvailableUnits;
        public long AbsorbedUnits { get; }
        public IReadOnlyList<BattleInteriorModuleEffectResolution> ModuleEffects { get; }
        public long AppliedModuleUnits { get; }
        // Per-share protection evidence remains historical. The aggregate
        // available amount excludes units already applied to equipment.
        public long ProtectionAvailableUnits { get; }
        public long AvailableUnits => ProtectionAvailableUnits - AppliedModuleUnits;
        // Independent of the historical structural protection remainder.
        public BattleOriginFragmentModuleEffectResolution OriginFragmentModuleEffect { get; }
        public long AppliedOriginFragmentModuleUnits => OriginFragmentModuleEffect?.AppliedUnits ?? 0L;
        public IReadOnlyList<BattleInteriorModuleEffectResolution> NeighborFragmentModuleEffects { get; }
        public long AppliedNeighborFragmentModuleUnits { get; }
        public long AppliedFragmentModuleUnits => AppliedOriginFragmentModuleUnits + AppliedNeighborFragmentModuleUnits;
        // Separate fragment shares, never a second spend of structural shares.
        public IReadOnlyList<BattleInteriorAreaShareResolution> NeighborFragmentShares { get; }
        public long FragmentAbsorbedUnits { get; }
        // Historical reached neighbor residual before equipment effects.
        public long FragmentProtectionAvailableUnits { get; }
        public long FragmentAvailableUnits => FragmentProtectionAvailableUnits - AppliedNeighborFragmentModuleUnits;
        // Historical plans and committed crew outcomes are separate. Neighbor
        // application consumes the reached residual; origin consumes pending units.
        public IReadOnlyList<BattleInteriorFragmentCrewPlan> FragmentCrewPlans { get; }
        public long PlannedOriginFragmentCrewUnits { get; }
        public long PlannedNeighborFragmentCrewUnits { get; }
        public long PlannedFragmentCrewUnits => PlannedOriginFragmentCrewUnits + PlannedNeighborFragmentCrewUnits;
        public long AppliedOriginFragmentCrewUnits { get; }
        public long AppliedNeighborFragmentCrewUnits { get; }
        public long AppliedFragmentCrewUnits => AppliedOriginFragmentCrewUnits + AppliedNeighborFragmentCrewUnits;
        public long FragmentUnspentUnits => FragmentAvailableUnits - AppliedNeighborFragmentCrewUnits;
        public long UnresolvedUnits => Plan.Effect.ExplosiveUnits - AbsorbedUnits - ProtectionAvailableUnits -
            AppliedOriginFragmentModuleUnits - AppliedOriginFragmentCrewUnits - FragmentAbsorbedUnits - FragmentProtectionAvailableUnits -
            PressureAvailableUnits;

        // Disjoint accounting projections of the unresolved total. For a
        // legacy profile AllocationUnresolvedUnits covers the entire legacy
        // remainder; it does not retroactively label that budget structural.
        public long AllocationUnresolvedUnits => Plan.AllocationUnits - AbsorbedUnits - ProtectionAvailableUnits;
        public long PendingFragmentUnits => (Plan.Effect.InteriorEffectBudget?.FragmentUnits ?? 0L) -
            AppliedOriginFragmentModuleUnits - AppliedOriginFragmentCrewUnits - FragmentAbsorbedUnits - FragmentProtectionAvailableUnits;
        public long UnassignedEffectUnits => Plan.Effect.InteriorEffectBudget?.UnassignedUnits ?? 0L;
        // Included in PendingPressureUnits; not an additional pending category.
        public long AllocatedPressureUnits { get; }
        public long UnallocatedPressureUnits => (Plan.Effect.InteriorEffectBudget?.PressureUnits ?? 0L) -
            AllocatedPressureUnits;

        internal BattleInteriorAreaProtectionResolution(BattleInteriorAreaPlan plan,
            IEnumerable<BattleInteriorAreaShareResolution> shares,
            IEnumerable<BattleInteriorPressureShareAssessment> pressureShares = null,
            IEnumerable<BattleInteriorModuleEffectResolution> moduleEffects = null,
            BattleOriginFragmentModuleEffectResolution originFragmentModuleEffect = null,
            IEnumerable<BattleInteriorAreaShareResolution> neighborFragmentShares = null,
            IEnumerable<BattleInteriorModuleEffectResolution> neighborFragmentModuleEffects = null,
            IEnumerable<BattleInteriorPressureModuleEffectResolution> pressureModuleEffects = null,
            IEnumerable<BattleInteriorPressureCrewPlan> pressureCrewPlans = null,
            IEnumerable<BattleInteriorFragmentCrewPlan> fragmentCrewPlans = null,
            bool pressureCrewEffectsApplied = false, bool fragmentCrewEffectsApplied = false)
        {
            Plan = plan;
            OriginFragmentModuleEffect = originFragmentModuleEffect;
            NeighborFragmentShares = Array.AsReadOnly((neighborFragmentShares ??
                Array.Empty<BattleInteriorAreaShareResolution>()).ToArray());
            FragmentAbsorbedUnits = NeighborFragmentShares.Sum(item => item.AbsorbedUnits);
            FragmentProtectionAvailableUnits = NeighborFragmentShares.Sum(item => item.AvailableUnits);
            NeighborFragmentModuleEffects = Array.AsReadOnly((neighborFragmentModuleEffects ??
                Array.Empty<BattleInteriorModuleEffectResolution>()).ToArray());
            AppliedNeighborFragmentModuleUnits = NeighborFragmentModuleEffects.Sum(item => item.AppliedUnits);
            FragmentCrewPlans = Array.AsReadOnly((fragmentCrewPlans ??
                Array.Empty<BattleInteriorFragmentCrewPlan>()).ToArray());
            PlannedOriginFragmentCrewUnits = FragmentCrewPlans.Where(item => item.Source.IsOrigin).Sum(item => item.ReservedUnits);
            PlannedNeighborFragmentCrewUnits = FragmentCrewPlans.Where(item => !item.Source.IsOrigin).Sum(item => item.ReservedUnits);
            AppliedOriginFragmentCrewUnits = fragmentCrewEffectsApplied ? PlannedOriginFragmentCrewUnits : 0L;
            AppliedNeighborFragmentCrewUnits = fragmentCrewEffectsApplied ? PlannedNeighborFragmentCrewUnits : 0L;
            PressureShares = Array.AsReadOnly((pressureShares ??
                Array.Empty<BattleInteriorPressureShareAssessment>()).ToArray());
            LocalizedPressureUnits = PressureShares.Sum(item => item.LocalizedUnits);
            PressureAvailableUnits = PressureShares.Sum(item => item.AvailableUnits);
            AllocatedPressureUnits = PressureShares.Sum(item => item.AllocatedUnits);
            PressureModuleEffects = Array.AsReadOnly((pressureModuleEffects ??
                Array.Empty<BattleInteriorPressureModuleEffectResolution>()).ToArray());
            AppliedPressureModuleUnits = PressureModuleEffects.Sum(item => item.AppliedUnits);
            PressureCrewPlans = Array.AsReadOnly((pressureCrewPlans ??
                Array.Empty<BattleInteriorPressureCrewPlan>()).ToArray());
            PlannedPressureCrewUnits = PressureCrewPlans.Sum(item => item.ReservedUnits);
            AppliedPressureCrewUnits = pressureCrewEffectsApplied ? PlannedPressureCrewUnits : 0L;
            Shares = Array.AsReadOnly(shares.ToArray());
            AbsorbedUnits = Shares.Sum(item => item.AbsorbedUnits);
            ProtectionAvailableUnits = Shares.Sum(item => item.AvailableUnits);
            ModuleEffects = Array.AsReadOnly((moduleEffects ??
                Array.Empty<BattleInteriorModuleEffectResolution>()).ToArray());
            AppliedModuleUnits = ModuleEffects.Sum(item => item.AppliedUnits);
        }
    }

    // A continuous internal sample follows an ordered chain of layout volumes.
    // The original entry face is not a second contact. Ambiguous paths remain
    // unresolved rather than inheriting a delivery exception.
    // Only the owning phase calls this mutating resolver, once per plan.
    internal static class BattleInteriorAreaProtectionResolver
    {
        internal static BattleInteriorAreaProtectionResolution Resolve(BattleSpace pose,
            BattleInteriorAreaPlan plan,
            Action<BattleParticipant, IEnumerable<CrewBrigadeInjuryAssessment>> commitCrewInjuries)
        {
            if (plan.Status != BattleInteriorAreaPlanStatus.Planned)
                return new BattleInteriorAreaProtectionResolution(plan, Array.Empty<BattleInteriorAreaShareResolution>());
            var origin = plan.Shares.Single(item => item.IsOrigin);
            if (!pose.TryGetParticipant(origin.ParticipantId, out var participant) ||
                participant.Bastion == null || !participant.HasGeometry)
                return new BattleInteriorAreaProtectionResolution(plan, plan.Shares.Select(item =>
                    new BattleInteriorAreaShareResolution(item, BattleInteriorAreaShareStatus.PathUnavailable)));
            // The original plan fixes participant, origin and destination geometry.
            // Cache only the path (including an unavailable path) per original share.
            // This event does not change layout; protection is still queried live.
            var paths = new Dictionary<BattleInteriorAreaShare, BattleBastionBoundaryContact[]>();
            BattleBastionBoundaryContact[] PathFor(BattleInteriorAreaShare source)
            {
                if (!paths.TryGetValue(source, out var path))
                {
                    path = GetPartitions(participant, plan, origin, source);
                    paths.Add(source, path);
                }
                return path;
            }

            // Capture classification for this event before its first structural
            // mutation. A later event sees fresh state; this one is never replayed.
            var pressureShares = AssessPressure(participant, plan, PathFor);
            var shares = plan.Shares.Select(item => ResolveShare(participant, plan, item, PathFor)).ToArray();
            var moduleEffects = BattleInteriorModuleEffectResolver.Resolve(participant, plan, shares);
            var fragmentEffect = BattleInteriorModuleEffectResolver.ResolveOriginFragments(participant, plan, origin);
            var neighborFragments = ResolveNeighborFragments(participant, plan, PathFor);
            // Reuse the reached-share equipment resolver without replaying protection.
            var neighborModuleEffects = plan.Effect.Launch.Action.ImpactProfile.AppliesNeighborFragmentModuleEffect
                ? BattleInteriorModuleEffectResolver.Resolve(participant, plan, neighborFragments)
                : Array.Empty<BattleInteriorModuleEffectResolution>();
            // Use the frozen pre-mutation pressure assessment, not a second path query.
            var pressureModuleEffects = BattleInteriorModuleEffectResolver.ResolvePressure(participant, plan, pressureShares);
            // Provisional game ordering: finish the pressure crew commit before
            // assessing fragment crew outcomes. Never precompute both transitions
            // from the same composition or reuse the earlier shelter snapshot.
            var pressureCrewPlans = BattleInteriorPressureCrewPlanner.Assess(participant, plan,
                pressureShares, pressureModuleEffects);
            bool applyPressureCrew = plan.Effect.Launch.Action.ImpactProfile.AppliesPressureCrewEffects;
            if (applyPressureCrew)
                commitCrewInjuries(participant, pressureCrewPlans.SelectMany(item => item.InjuryAssessments));
            var fragmentCrewPlans = BattleInteriorFragmentCrewPlanner.Assess(participant, plan,
                fragmentEffect, neighborFragments, neighborModuleEffects);
            bool applyFragmentCrew = plan.Effect.Launch.Action.ImpactProfile.AppliesFragmentCrewEffects;
            if (applyFragmentCrew)
                commitCrewInjuries(participant, fragmentCrewPlans.SelectMany(item => item.InjuryAssessments));
            return new BattleInteriorAreaProtectionResolution(plan, shares, pressureShares, moduleEffects,
                fragmentEffect, neighborFragments, neighborModuleEffects, pressureModuleEffects, pressureCrewPlans, fragmentCrewPlans,
                pressureCrewEffectsApplied: applyPressureCrew, fragmentCrewEffectsApplied: applyFragmentCrew);
        }

        private static BattleInteriorAreaShareResolution[] ResolveNeighborFragments(BattleParticipant participant,
            BattleInteriorAreaPlan plan, Func<BattleInteriorAreaShare, BattleBastionBoundaryContact[]> pathFor)
        {
            var profile = plan.Effect.Launch.Action.ImpactProfile;
            if (!profile.ResolvesNeighborFragmentProtection)
                return Array.Empty<BattleInteriorAreaShareResolution>();

            long units = profile.InteriorEffectBudget.FragmentUnits / plan.Shares.Count;
            if (units == 0L)
                return Array.Empty<BattleInteriorAreaShareResolution>();

            // Use the same geometry, but a separately reserved category. Each
            // sample follows current protection after the structural effects.
            // This pass resolves only protection, not equipment or crew effects.
            return plan.Shares.Where(item => !item.IsOrigin).Select(item =>
            {
                var fragmentShare = new BattleInteriorAreaShare(item.ParticipantId, item.ModuleId,
                    item.Anchor, item.Size, item.Bounds, item.ClosestPoint, item.Distance, false, units);
                return ResolveShare(participant, plan, fragmentShare, pathFor, item);
            }).ToArray();
        }

        private static BattleInteriorAreaShareResolution ResolveShare(BattleParticipant participant,
            BattleInteriorAreaPlan plan, BattleInteriorAreaShare share,
            Func<BattleInteriorAreaShare, BattleBastionBoundaryContact[]> pathFor,
            BattleInteriorAreaShare originalShare = null)
        {
            var applied = new List<BattleArmorBoundaryContactAssessment>();
            BattleInteriorAreaShareResolution Result(BattleInteriorAreaShareStatus status) =>
                new BattleInteriorAreaShareResolution(share, status, applied);
            if (share.AllocatedUnits == 0L)
                return Result(BattleInteriorAreaShareStatus.NoUnits);
            if (share.IsOrigin)
                return Result(BattleInteriorAreaShareStatus.Reached);

            var partitions = pathFor(originalShare ?? share);
            if (partitions == null)
                return Result(BattleInteriorAreaShareStatus.PathUnavailable);
            var start = plan.Effect.Position;
            var end = share.ClosestPoint;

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

        private static BattleInteriorPressureShareAssessment[] AssessPressure(BattleParticipant participant,
            BattleInteriorAreaPlan plan, Func<BattleInteriorAreaShare, BattleBastionBoundaryContact[]> pathFor)
        {
            var budget = plan.Effect.InteriorEffectBudget;
            if (budget == null)
                return Array.Empty<BattleInteriorPressureShareAssessment>();
            bool deliver = plan.Effect.Launch.Action.ImpactProfile.ResolvesInteriorPressureDelivery;
            // Same provisional equal-share policy; remainder stays pending.
            long units = budget.PressureUnits / plan.Shares.Count;
            return plan.Shares.Select(share =>
            {
                if (units == 0L)
                    return new BattleInteriorPressureShareAssessment(share, units, BattleInteriorPressureShareStatus.NoUnits);
                if (share.IsOrigin)
                    return new BattleInteriorPressureShareAssessment(share, units, deliver ?
                        BattleInteriorPressureShareStatus.OriginReached : BattleInteriorPressureShareStatus.OriginPending);
                var partitions = pathFor(share);
                if (partitions == null)
                    return new BattleInteriorPressureShareAssessment(share, units, BattleInteriorPressureShareStatus.PathUnavailable);
                var reserved = new BattleInteriorEffectBudget(units, 0L, 0L, units);
                foreach (var contact in partitions)
                {
                    var state = BattlePartitionIsolationQuery.Assess(participant.Bastion, contact.Partition.Value);
                    var isolation = BattleInteriorIsolationQuery.Assess(reserved, state);
                    // Stop at the first uncertain or localized boundary. Do not
                    // classify a later boundary as reached through unknown state.
                    if (isolation.PressureDisposition == BattleInteriorPressureDisposition.Localized)
                        return new BattleInteriorPressureShareAssessment(share, units,
                            BattleInteriorPressureShareStatus.Localized, contact, isolation);
                    if (isolation.PressureDisposition == BattleInteriorPressureDisposition.IsolationUnknown)
                        return new BattleInteriorPressureShareAssessment(share, units,
                            BattleInteriorPressureShareStatus.IsolationUnknown, contact, isolation);
                }
                // Only an explicitly enabled, fully classified path can deliver
                // this abstract share. No additional boundary mutation occurs.
                return new BattleInteriorPressureShareAssessment(share, units, deliver ?
                    BattleInteriorPressureShareStatus.Reached : BattleInteriorPressureShareStatus.NotLocalized);
            }).ToArray();
        }

        private static BattleBastionBoundaryContact[] GetPartitions(BattleParticipant participant,
            BattleInteriorAreaPlan plan, BattleInteriorAreaShare origin, BattleInteriorAreaShare share)
        {
            var start = plan.Effect.Position;
            var end = share.ClosestPoint;
            if (start == end || share.ParticipantId != origin.ParticipantId)
                return null;

            // Validate the entire geometric chain before any state change.
            // Its open interval must be covered by distinct contiguous volumes,
            // followed by exactly one terminal destination touch.
            var geometry = BattleInteriorVolumeQuery.Assess(participant, start, end);
            if (!geometry.IsComplete)
                return null;
            var spans = geometry.Contacts.Where(item => item.Kind == BattleInteriorContactKind.InteriorSpan)
                .OrderBy(item => item.EntryFraction).ToArray();
            var destinations = geometry.Contacts.Where(item => SameVolume(item, share) &&
                item.Kind == BattleInteriorContactKind.BoundaryOnly && item.EntryFraction == 1m &&
                item.ExitFraction == 1m).ToArray();
            if (spans.Length == 0 || !SameVolume(spans[0], origin) || spans[0].EntryFraction != 0m ||
                spans[spans.Length - 1].ExitFraction != 1m || destinations.Length != 1 ||
                geometry.Contacts.Count != spans.Length + 1)
                return null;
            for (int i = 1; i < spans.Length; i++)
                if (spans[i - 1].ExitFraction != spans[i].EntryFraction)
                    return null;

            IReadOnlyList<BattleBastionBoundaryContact> contacts;
            try
            {
                contacts = BattleBastionBoundaryContactQuery.Assess(participant, start, end);
            }
            catch (ArithmeticException)
            {
                return null;
            }
            catch (ArgumentException)
            {
                return null;
            }
            var entryFace = plan.Effect.Entry.Boundary.Armor.ExteriorFace;
            // Only the exact recorded origin face may be excluded, and only
            // as an isolated touch at the start of this internal sample.
            var startContacts = contacts.Where(item => item.Contact.EntryFraction == 0m &&
                item.Contact.ExitFraction == 0m && item.Contact.Kind == BattleBoundaryContactKind.Touch &&
                entryFace.HasValue && item.ExteriorFace.HasValue && item.ExteriorFace.Value.Equals(entryFace.Value)).ToArray();
            if (startContacts.Length != 1 || contacts.Count != spans.Length + 1)
                return null;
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
                    return null;
                var partition = contact.Partition.Value;
                bool adjacent = (ContainsCell(from, partition.CellA) && ContainsCell(to, partition.CellB)) ||
                    (ContainsCell(from, partition.CellB) && ContainsCell(to, partition.CellA));
                if (!adjacent)
                    return null;
            }

            return partitions;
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
