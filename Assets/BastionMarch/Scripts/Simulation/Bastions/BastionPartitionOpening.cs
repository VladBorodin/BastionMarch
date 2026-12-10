using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Frozen description of an existing passage in a structural partition.
    /// Does not own passage state or imply protection or traversal behavior.
    /// </summary>
    public sealed class BastionPartitionOpening
    {
        public Guid PassageId { get; }
        public GridBoundarySegment Boundary { get; }
        public Guid SourceModuleId { get; }
        public Guid TargetModuleId { get; }
        public ModulePassageType Type { get; }
        public ModulePassageState State { get; }

        public ArmorLayerState Cover { get; }
        public decimal? StartOffset { get; }
        public decimal? EndOffset { get; }

        internal BastionPartitionOpening(ModulePassage passage)
        {
            PassageId = passage.Id;
            Boundary = passage.Boundary;
            SourceModuleId = passage.SourceModuleId;
            TargetModuleId = passage.TargetModuleId;
            Type = passage.Type;
            State = passage.State;
            Cover = passage.Cover;
            StartOffset = passage.StartOffset;
            EndOffset = passage.EndOffset;
        }
    }

    /// <summary>
    /// Read-only projection of the existing passage registry for protection queries.
    /// A partition remains a structural boundary even when it contains an opening.
    /// </summary>
    public static class BastionPartitionOpeningTopology
    {
        public static bool TryGet(Bastion bastion, GridBoundarySegment boundary,
            out BastionPartitionOpening opening)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            opening = null;
            if (!BastionPartitionTopology.IsPartition(bastion, boundary) ||
                !bastion.TryGetPassageAtBoundary(boundary, out var passage))
                return false;

            opening = new BastionPartitionOpening(passage);
            return true;
        }

        public static IReadOnlyList<BastionPartitionOpening> Capture(Bastion bastion)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            // Enumerate installed passages rather than scanning the entire hull.
            // Match partition topology order: Deck, X, right before up.
            var openings = bastion.Passages
                .Where(passage => BastionPartitionTopology.IsPartition(bastion, passage.Boundary))
                .OrderBy(passage => passage.Boundary.CellA.Deck)
                .ThenBy(passage => passage.Boundary.CellA.X)
                .ThenBy(passage => passage.Boundary.CellB.Deck)
                .ThenBy(passage => passage.Boundary.CellB.X)
                .Select(passage => new BastionPartitionOpening(passage))
                .ToArray();
            return Array.AsReadOnly(openings);
        }
    }
}
