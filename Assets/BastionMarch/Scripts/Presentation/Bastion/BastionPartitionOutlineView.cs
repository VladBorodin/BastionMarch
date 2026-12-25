using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical internal compartment boundaries. Draws the portions outside
    /// configured openings, regardless of the current passage state.
    /// Does not create collision or protection geometry.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionPartitionOutlineView : MonoBehaviour
    {
        private const float LineWidth = 0.075f;
        private const int SortingOrder = 6;
        private const float ReferenceWidth = 0.035f;
        private static readonly Color ReferenceColor = new(0.39f, 0.43f, 0.48f, 1f);
        private static readonly Color LineColor = new(0.58f, 0.59f, 0.62f, 1f);

        private TechnicalBoundaryLines<(GridBoundarySegment Boundary, decimal Start, decimal End)> _lines;

        /// <summary>Number of topology boundaries with at least one visible segment.</summary>
        public int RenderedBoundaryCount { get; private set; }

        /// <summary>Number of visible line renderers; a partition may have zero, one or several.</summary>
        public int RenderedSegmentCount => _lines?.Count ?? 0;

        /// <summary>Returns the renderer only when the entire boundary remains continuous.</summary>
        public bool TryGetBoundaryRenderer(GridBoundarySegment boundary, out LineRenderer renderer) =>
            TryGetSegmentRenderer(boundary, 0m, 1m, out renderer);

        /// <summary>Looks up a visible canonical interval, excluding the opening itself.</summary>
        public bool TryGetSegmentRenderer(GridBoundarySegment boundary, decimal startOffset, decimal endOffset,
            out LineRenderer renderer)
        {
            renderer = null;
            return _lines != null && _lines.TryGet((boundary, startOffset, endOffset), out renderer);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));

            if (_lines == null)
                _lines = new TechnicalBoundaryLines<(GridBoundarySegment Boundary, decimal Start, decimal End)>(
                    transform, LineWidth, SortingOrder, LineColor, "Runtime Bastion Partition Outline Material",
                    NameFor, ProjectSegment, capVertices: 0);

            // Topology remains the authoritative source of boundaries. Unknown
            // openings do not cut holes. Merge any overlapping configured intervals
            // before drawing their complement, in canonical offset order.
            var openings = state.Passages.ToLookup(passage => passage.Boundary);
            var compartmentDoors = new HashSet<GridBoundarySegment>(state.CompartmentDoors.Select(door => door.Boundary));
            var segments = new List<(GridBoundarySegment Boundary, decimal Start, decimal End)>();
            int visibleBoundaries = 0;

            foreach (var boundary in state.PartitionBoundaries)
            {
                int initialCount = segments.Count;
                // A structural door occupies a floor-level visual aperture.
                // Its routing/visual state does not establish an armor breach.
                if (compartmentDoors.Contains(boundary))
                    segments.Add((boundary, CompartmentDoorPresentationState.ApertureEnd, 1m));
                else
                    foreach (var interval in PartitionBoundaryIntervals.Solid(openings[boundary]))
                        segments.Add((boundary, interval.Start, interval.End));
                if (segments.Count != initialCount)
                    visibleBoundaries++;
            }

            _lines.Render(segments, layout);
            RenderedBoundaryCount = visibleBoundaries;

            var represented = new HashSet<GridBoundarySegment>(state.PartitionProtection
                .Where(item => item.BaseLayer != null || item.Reinforcement != null)
                .Select(item => item.Boundary));
            foreach (var segment in segments)
            {
                if (!_lines.TryGet(segment, out var line))
                    continue;
                bool reference = represented.Contains(segment.Boundary);
                line.widthMultiplier = reference ? ReferenceWidth : LineWidth;
                line.startColor = line.endColor = reference ? ReferenceColor : LineColor;
            }
        }

        private static string NameFor((GridBoundarySegment Boundary, decimal Start, decimal End) key)
        {
            var boundary = key.Boundary;
            string name = $"Partition_{boundary.CellA.X}_{boundary.CellA.Deck}_{boundary.CellB.X}_{boundary.CellB.Deck}";
            return key.Start == 0m && key.End == 1m
                ? name
                : FormattableString.Invariant($"{name}_Solid_{key.Start:G29}_{key.End:G29}");
        }

        private static void ProjectSegment((GridBoundarySegment Boundary, decimal Start, decimal End) key,
            BastionGridLayout layout, out Vector3 start, out Vector3 end) =>
            layout.GetBoundaryIntervalLocal(key.Boundary, key.Start, key.End, out start, out end);

        public void Clear()
        {
            _lines?.Clear();
            RenderedBoundaryCount = 0;
        }

        private void OnDestroy() => _lines?.Dispose();
    }
}
