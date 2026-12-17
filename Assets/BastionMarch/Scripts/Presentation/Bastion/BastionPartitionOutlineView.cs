using System;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical internal compartment boundaries. A line marks constructive
    /// topology, not a solid wall or the current condition of an opening.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionPartitionOutlineView : MonoBehaviour
    {
        private const float LineWidth = 0.075f;
        private const int SortingOrder = 6;
        private static readonly Color LineColor = new(0.58f, 0.59f, 0.62f, 1f);

        private TechnicalBoundaryLines<GridBoundarySegment> _lines;

        public int RenderedBoundaryCount => _lines?.Count ?? 0;

        public bool TryGetBoundaryRenderer(GridBoundarySegment boundary, out LineRenderer renderer)
        {
            renderer = null;
            return _lines != null && _lines.TryGet(boundary, out renderer);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));

            if (_lines == null)
                _lines = new TechnicalBoundaryLines<GridBoundarySegment>(transform, LineWidth, SortingOrder,
                    LineColor, "Runtime Bastion Partition Outline Material",
                    boundary => $"Partition_{boundary.CellA.X}_{boundary.CellA.Deck}_{boundary.CellB.X}_{boundary.CellB.Deck}",
                    BastionLocalBoundarySegment.FromPartition);
            _lines.Render(state.PartitionBoundaries, layout);
        }

        public void Clear() => _lines?.Clear();

        private void OnDestroy() => _lines?.Dispose();
    }
}
