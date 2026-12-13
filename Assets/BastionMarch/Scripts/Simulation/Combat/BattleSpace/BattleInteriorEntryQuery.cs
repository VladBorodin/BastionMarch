using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleInteriorEntryStatus
    {
        Assessed,
        GeometryUnavailable,
        ImpactUnavailable,
        BoundaryMismatch
    }

    /// <summary>A newly entered volume, for one directed game channel. The
    /// residual is the amount at entry, not a separately spendable budget.
    /// A geometric span is not a claim that the entire volume was traversed.</summary>
    public sealed class BattleInteriorEntry
    {
        public BattleInteriorVolumeContact Volume { get; }
        // Null for a confirmed exterior entry; a partition entry records the
        // previously reached volume on the other side of the same crossing.
        public BattleInteriorVolumeContact PreviousVolume { get; }
        public BattleDirectedPathEntry Boundary { get; }
        public ArmorDirectedImpactKind Kind => Boundary.Kind;
        public long EnteringUnits => Boundary.ResidualUnits;
        public decimal EntryFraction => Boundary.Armor.Geometry.Contact.Value.EntryFraction;
        public BattlePosition EntryPosition => Boundary.Armor.Geometry.Contact.Value.EntryPoint;
        // Free passage and previously destroyed layers are distinct from a
        // contact that overcame positive resistance in this channel.
        public bool PenetratedResistance => Boundary.Armor.Protection.Contacts.Any(item =>
            item.Contact.Outcome == ArmorDirectedContactOutcome.Penetrated && item.Contact.EffectiveResistance > 0L);

        internal BattleInteriorEntry(BattleInteriorVolumeContact volume, BattleDirectedPathEntry boundary,
            BattleInteriorVolumeContact previousVolume = null)
        {
            Volume = volume;
            PreviousVolume = previousVolume;
            Boundary = boundary;
        }
    }

    /// <summary>A previously confirmed volume at the start of the next actual
    /// segment. This is not a new entry or an additional damage budget.</summary>
    public sealed class BattleInteriorContinuation
    {
        public BattleInteriorVolumeContact Volume { get; }
        public ArmorDirectedImpactKind Kind { get; }
        public long StartingUnits { get; }

        internal BattleInteriorContinuation(BattleInteriorVolumeContact volume,
            ArmorDirectedImpactKind kind, long startingUnits)
        {
            Volume = volume;
            Kind = kind;
            StartingUnits = startingUnits;
        }
    }

    public sealed class BattleInteriorEntryAssessment
    {
        public BattleInteriorVolumeGeometry Geometry { get; }
        public BattleDeliveryImpactResolution Impact { get; }
        public BattleInteriorEntryStatus Status { get; }
        public IReadOnlyList<BattleInteriorEntry> Entries { get; }
        public IReadOnlyList<BattleInteriorContinuation> Continuations { get; }

        internal BattleInteriorEntryAssessment(BattleInteriorVolumeGeometry geometry,
            BattleDeliveryImpactResolution impact, BattleInteriorEntryStatus status,
            IEnumerable<BattleInteriorEntry> entries,
            IEnumerable<BattleInteriorContinuation> continuations = null)
        {
            Geometry = geometry;
            Impact = impact;
            Status = status;
            Entries = Array.AsReadOnly(entries.ToArray());
            Continuations = Array.AsReadOnly((continuations ?? Array.Empty<BattleInteriorContinuation>()).ToArray());
        }
    }

    /// <summary>Read-only projection of actual exterior and partition entries from a committed
    /// delivery and geometry captured in the same pose. Does not reread armor,
    /// infer entry from a selected target, mutate damage, or authorize replay.
    /// Continuation requires the immediately preceding committed flight step.</summary>
    public static class BattleInteriorEntryQuery
    {
        public static BattleInteriorEntryAssessment Assess(BattleInteriorVolumeGeometry geometry,
            BattleDeliveryImpactResolution impact) => AssessCore(geometry, impact, null);

        /// <summary>Project access across adjacent committed flight snapshots.
        /// The phase owner must supply geometry from the actual current pose.
        /// No access is inferred merely from beginning inside a hull.</summary>
        public static BattleInteriorEntryAssessment AssessContinuation(BattleInteriorVolumeGeometry geometry,
            BattleDirectFlightStep previousStep, BattleDirectFlightStep currentStep,
            BattleInteriorEntryAssessment previousAssessment)
        {
            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));
            if (previousStep == null || currentStep == null || previousAssessment == null ||
                !previousStep.IsActive || previousStep.ImpactResolution == null ||
                currentStep.ImpactResolution == null || previousStep.Segment == null || currentStep.Segment == null ||
                !ReferenceEquals(previousStep.After, currentStep.Before) ||
                !ReferenceEquals(previousAssessment.Impact, previousStep.ImpactResolution) ||
                previousAssessment.Geometry.ParticipantId != geometry.ParticipantId ||
                currentStep.Segment.IsLaunchSegment || previousStep.Segment.End != currentStep.Segment.Start)
                throw new ArgumentException("Continuation requires adjacent committed steps of the same individual flight.");
            return AssessCore(geometry, currentStep.ImpactResolution, previousAssessment);
        }

        private static BattleInteriorEntryAssessment AssessCore(BattleInteriorVolumeGeometry geometry,
            BattleDeliveryImpactResolution impact, BattleInteriorEntryAssessment previousAssessment)
        {
            if (geometry == null)
                throw new ArgumentNullException(nameof(geometry));
            if (impact == null)
                throw new ArgumentNullException(nameof(impact));
            var segment = impact.Order.Geometry.Segment;
            if (segment == null || geometry.Start != segment.Start || geometry.End != segment.End)
                throw new ArgumentException("Interior geometry must describe the actual proposed segment.", nameof(geometry));

            BattleInteriorEntryAssessment Empty(BattleInteriorEntryStatus status) =>
                new BattleInteriorEntryAssessment(geometry, impact, status, Array.Empty<BattleInteriorEntry>());
            if (!geometry.IsComplete)
                return Empty(BattleInteriorEntryStatus.GeometryUnavailable);
            var path = impact.DirectedComponents;
            // A conservative first slice: do not certify new entries from an
            // unresolved path, even if it contains a committed prefix.
            if (path == null || !path.IsResolved || !path.Order.IsComplete || !impact.ResolvedEndFraction.HasValue)
                return Empty(BattleInteriorEntryStatus.ImpactUnavailable);

            var entries = new List<BattleInteriorEntry>();
            var continuations = new List<BattleInteriorContinuation>();
            if (previousAssessment?.Status == BattleInteriorEntryStatus.Assessed &&
                previousAssessment.Impact.ResolvedEndFraction == 1m && impact.ResolvedEndFraction.Value > 0m)
            {
                // Only a strictly interior endpoint in the previously reached
                // region can carry access. Exact bounds/identity matching is a
                // conservative first slice; a changed pose does not grant access.
                var previousVolumes = previousAssessment.Entries.Select(item => new { item.Volume, item.Kind })
                    .Concat(previousAssessment.Continuations.Select(item => new { item.Volume, item.Kind }));
                foreach (var previous in previousVolumes)
                {
                    if (previous.Volume.ExitFraction != 1m || !StrictlyInside(previous.Volume.Bounds, geometry.Start))
                        continue;
                    long units = previous.Kind == ArmorDirectedImpactKind.Kinetic
                        ? path.IncomingKineticUnits : path.IncomingThermalUnits;
                    if (units <= 0L)
                        continue;
                    var candidates = geometry.Contacts.Where(item => item.Kind == BattleInteriorContactKind.InteriorSpan &&
                        item.EntryFraction == 0m && StrictlyInside(item.Bounds, geometry.Start) &&
                        SameVolume(item, previous.Volume)).ToArray();
                    if (candidates.Length == 0)
                        continue;
                    if (candidates.Length != 1 || continuations.Any(item => item.Kind == previous.Kind &&
                        ReferenceEquals(item.Volume, candidates[0])))
                        return Empty(BattleInteriorEntryStatus.BoundaryMismatch);
                    continuations.Add(new BattleInteriorContinuation(candidates[0], previous.Kind, units));
                }
            }
            foreach (var boundary in path.Entries)
            {
                var armor = boundary.Armor;
                if (armor == null || armor.ParticipantId != geometry.ParticipantId ||
                    !armor.IsResolved || boundary.ResidualUnits <= 0L || !armor.Geometry.Contact.HasValue)
                    continue;
                var crossing = armor.Geometry.Contact.Value;
                if (crossing.Kind != BattleBoundaryContactKind.Crossing ||
                    crossing.EntryFraction >= impact.ResolvedEndFraction.Value)
                    continue;

                bool Matches(BattleInteriorVolumeContact item) =>
                    item.Kind == BattleInteriorContactKind.InteriorSpan && item.Bounds.Contains(crossing.EntryPoint);
                var incoming = geometry.Contacts.Where(item => Matches(item) &&
                    item.EntryFraction == crossing.EntryFraction);
                if (armor.ExteriorFace.HasValue)
                {
                    if (armor.Geometry.ExteriorDirection != ArmorExteriorContactDirection.Inward)
                        continue;
                    var cell = armor.ExteriorFace.Value.Cell;
                    var candidates = incoming.Where(item => ContainsCell(item, cell)).ToArray();
                    if (candidates.Length != 1)
                        return Empty(BattleInteriorEntryStatus.BoundaryMismatch);
                    entries.Add(new BattleInteriorEntry(candidates[0], boundary));
                }
                else if (armor.Partition.HasValue)
                {
                    var partition = armor.Partition.Value;
                    var previous = entries.Where(item => item.Kind == boundary.Kind).Select(item => item.Volume)
                        .Concat(continuations.Where(item => item.Kind == boundary.Kind).Select(item => item.Volume))
                        .Where(item => item.ExitFraction == crossing.EntryFraction && Matches(item) &&
                            (ContainsCell(item, partition.CellA) || ContainsCell(item, partition.CellB))).ToArray();
                    // A crossing alone cannot establish access to the preceding volume.
                    if (previous.Length == 0)
                        continue;
                    if (previous.Length != 1)
                        return Empty(BattleInteriorEntryStatus.BoundaryMismatch);
                    var from = previous[0];
                    bool fromA = ContainsCell(from, partition.CellA);
                    bool fromB = ContainsCell(from, partition.CellB);
                    if (fromA == fromB)
                        return Empty(BattleInteriorEntryStatus.BoundaryMismatch);
                    var nextCell = fromA ? partition.CellB : partition.CellA;
                    var candidates = incoming.Where(item => !ReferenceEquals(item, from) &&
                        ContainsCell(item, nextCell)).ToArray();
                    if (candidates.Length != 1)
                        return Empty(BattleInteriorEntryStatus.BoundaryMismatch);
                    entries.Add(new BattleInteriorEntry(candidates[0], boundary, from));
                }
            }
            return new BattleInteriorEntryAssessment(geometry, impact, BattleInteriorEntryStatus.Assessed,
                entries, continuations);
        }

        private static bool StrictlyInside(BattleBounds bounds, BattlePosition point) =>
            point.X > bounds.Min.X && point.X < bounds.Max.X &&
            point.Y > bounds.Min.Y && point.Y < bounds.Max.Y;

        private static bool SameVolume(BattleInteriorVolumeContact first, BattleInteriorVolumeContact second) =>
            first.ParticipantId == second.ParticipantId && first.ModuleId == second.ModuleId &&
            first.Anchor.Equals(second.Anchor) && first.Size.Width == second.Size.Width &&
            first.Size.Height == second.Size.Height && first.Bounds.Min == second.Bounds.Min &&
            first.Bounds.Max == second.Bounds.Max;

        // Match a committed crossing before any later directed contact is applied.
        // Unlike the post-traversal projection, this also supports an event
        // that terminates the carrier at the entry boundary itself.
        internal static BattleInteriorEntry MatchExteriorEntry(BattleInteriorVolumeGeometry geometry,
            BattleDirectedPathEntry boundary)
        {
            var armor = boundary.Armor;
            if (!geometry.IsComplete || armor == null || armor.ParticipantId != geometry.ParticipantId ||
                !armor.IsResolved || !armor.ExteriorFace.HasValue || boundary.ResidualUnits <= 0L ||
                armor.Geometry.ExteriorDirection != ArmorExteriorContactDirection.Inward ||
                !armor.Geometry.Contact.HasValue)
                return null;
            var crossing = armor.Geometry.Contact.Value;
            if (crossing.Kind != BattleBoundaryContactKind.Crossing || crossing.EntryFraction >= 1m)
                return null;
            var candidates = geometry.Contacts.Where(item => item.Kind == BattleInteriorContactKind.InteriorSpan &&
                item.EntryFraction == crossing.EntryFraction && ContainsCell(item, armor.ExteriorFace.Value.Cell) &&
                item.Bounds.Contains(crossing.EntryPoint)).ToArray();
            return candidates.Length == 1 ? new BattleInteriorEntry(candidates[0], boundary) : null;
        }

        private static bool ContainsCell(BattleInteriorVolumeContact volume, GridPosition cell) =>
            cell.X >= volume.Anchor.X && cell.Deck >= volume.Anchor.Deck &&
            (long)cell.X < (long)volume.Anchor.X + volume.Size.Width &&
            (long)cell.Deck < (long)volume.Anchor.Deck + volume.Size.Height;
    }
}
