using System;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical topology overlay. It draws supplied hull faces only,
    /// not physical walls, armor, apertures or collision geometry.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionHullOutlineView : MonoBehaviour
    {
        private const float LineWidth = 0.12f;
        private const int SortingOrder = 8;
        private static readonly Color LineColor = new(0.7f, 0.82f, 0.9f, 1f);

        private TechnicalBoundaryLines<BastionHullFace> _lines;

        public int RenderedFaceCount => _lines?.Count ?? 0;

        public bool TryGetFaceRenderer(BastionHullFace face, out LineRenderer renderer)
        {
            renderer = null;
            return _lines != null && _lines.TryGet(face, out renderer);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));

            if (_lines == null)
                _lines = new TechnicalBoundaryLines<BastionHullFace>(transform, LineWidth, SortingOrder,
                    LineColor, "Runtime Bastion Hull Outline Material",
                    face => $"HullFace_{face.Cell.X}_{face.Cell.Deck}_{face.Direction}",
                    (BastionHullFace face, BastionGridLayout grid, out Vector3 start, out Vector3 end) =>
                        grid.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(face), out start, out end));
            _lines.Render(state.HullFaces, layout);
        }

        public void Clear() => _lines?.Clear();

        private void OnDestroy() => _lines?.Dispose();
    }
}
