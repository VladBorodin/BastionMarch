using System;
using System.Collections.Generic;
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
        private const float ReferenceWidth = 0.045f;
        private static readonly Color ReferenceColor = new(0.39f, 0.47f, 0.54f, 1f);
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

            // Retain every topology key, but de-emphasize the diagnostic
            // reference where the independent protection overlay has data.
            var represented = new HashSet<BastionHullFace>();
            foreach (var protection in state.HullFaceProtection)
            {
                if (protection.BaseLayer != null || protection.AdditionalLayer != null ||
                    protection.EmergencySeal != null || protection.Openings.Count != 0)
                    represented.Add(protection.Face);
            }

            foreach (var face in state.HullFaces)
            {
                if (!_lines.TryGet(face, out var line))
                    continue;
                bool reference = represented.Contains(face);
                line.widthMultiplier = reference ? ReferenceWidth : LineWidth;
                line.startColor = line.endColor = reference ? ReferenceColor : LineColor;
            }
        }

        public void Clear() => _lines?.Clear();

        private void OnDestroy() => _lines?.Dispose();
    }
}
