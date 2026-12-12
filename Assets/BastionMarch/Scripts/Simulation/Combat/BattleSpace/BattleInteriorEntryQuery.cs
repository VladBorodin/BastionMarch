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

    public sealed class BattleInteriorEntryAssessment
    {
        public BattleInteriorVolumeGeometry Geometry { get; }
        public BattleDeliveryImpactResolution Impact { get; }
        public BattleInteriorEntryStatus Status { get; }
        public IReadOnlyList<BattleInteriorEntry> Entries { get; }

        internal BattleInteriorEntryAssessment(BattleInteriorVolumeGeometry geometry,
            BattleDeliveryImpactResolution impact, BattleInteriorEntryStatus status,
            IEnumerable<BattleInteriorEntry> entries)
        {
            Geometry = geometry;
            Impact = impact;
            Status = status;
            Entries = Array.AsReadOnly(entries.ToArray());
        }
    }

    /// <summary>Read-only projection of actual exterior and partition entries from a committed
    /// delivery and geometry captured in the same pose. Does not reread armor,
    /// infer entry from a selected target, mutate damage, or authorize replay.
    /// Continuation from a previous segment requires later policy.</summary>
    public static class BattleInteriorEntryQuery
    {
        public static BattleInteriorEntryAssessment Assess(BattleInteriorVolumeGeometry geometry,
            BattleDeliveryImpactResolution impact)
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
                    var previous = entries.Where(item => item.Kind == boundary.Kind &&
                        item.Volume.ExitFraction == crossing.EntryFraction && Matches(item.Volume) &&
                        (ContainsCell(item.Volume, partition.CellA) || ContainsCell(item.Volume, partition.CellB))).ToArray();
                    // A partition crossing alone cannot establish that the
                    // preceding compartment was accessible. In particular a
                    // phase beginning inside has no proof in this projection.
                    if (previous.Length == 0)
                        continue;
                    if (previous.Length != 1)
                        return Empty(BattleInteriorEntryStatus.BoundaryMismatch);
                    var from = previous[0].Volume;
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
            return new BattleInteriorEntryAssessment(geometry, impact, BattleInteriorEntryStatus.Assessed, entries);
        }

        private static bool ContainsCell(BattleInteriorVolumeContact volume, GridPosition cell) =>
            cell.X >= volume.Anchor.X && cell.Deck >= volume.Anchor.Deck &&
            (long)cell.X < (long)volume.Anchor.X + volume.Size.Width &&
            (long)cell.Deck < (long)volume.Anchor.Deck + volume.Size.Height;
    }
}
