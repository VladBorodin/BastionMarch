using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>A frame of disclosed bounds in the common scene plane, not a new battle pose.</summary>
    public readonly struct TechnicalBattleCameraFrame
    {
        public Vector2 Center { get; }
        public Vector2 HalfSize { get; }

        private TechnicalBattleCameraFrame(Vector2 center, Vector2 halfSize)
        {
            Center = center;
            HalfSize = halfSize;
        }

        /// <summary>Fit half-height for the pane aspect, independent of display resolution.</summary>
        public float GetOrthographicSize(float viewportAspect, float zoom)
        {
            if (!Finite(viewportAspect) || viewportAspect <= 0f || !Finite(zoom) || zoom <= 0f ||
                HalfSize.x <= 0f || HalfSize.y <= 0f)
                throw new ArgumentOutOfRangeException(nameof(viewportAspect), "A valid frame, aspect and zoom are required.");
            float fit = Mathf.Max(HalfSize.y, HalfSize.x / Mathf.Max(0.01f, viewportAspect));
            return Mathf.Max(0.01f, fit * 1.18f * zoom);
        }

        public static bool TryCreate(BattleBounds bounds, BattleSceneCoordinateProjection projection,
            out TechnicalBattleCameraFrame frame)
        {
            frame = default;
            if (projection == null ||
                !projection.TryBattleToScene(bounds.Min, out var min) ||
                !projection.TryBattleToScene(bounds.Max, out var max))
                return false;

            var size = new Vector2(max.x - min.x, max.y - min.y);
            // Reject aliased or overflowing scene bounds, including enough
            // headroom for the temporary camera padding/zoom.
            if (size.x <= 0f || size.y <= 0f ||
                !Finite(size.x * 1024f) || !Finite(size.y * 1024f))
                return false;
            var center = new Vector2(min.x + size.x * 0.5f, min.y + size.y * 0.5f);
            if (!Finite(center.x) || !Finite(center.y))
                return false;
            frame = new TechnicalBattleCameraFrame(center, size * 0.5f);
            return true;
        }

        public static bool TryChooseObservedFrame(IReadOnlyList<TechnicalBattleIntelOutline> outlines,
            BattleSceneCoordinateProjection projection, TechnicalBattleIntelOutline? previous,
            out TechnicalBattleIntelOutline selected, out TechnicalBattleCameraFrame frame)
        {
            selected = default;
            frame = default;
            bool found = false;
            foreach (var outline in outlines)
            {
                if (!TryCreate(outline.Bounds, projection, out var candidate))
                    continue;

                // Preserve an extant observation, not its old bounds.
                if (previous.HasValue && SameObservation(previous.Value, outline))
                {
                    selected = outline;
                    frame = candidate;
                    return true;
                }

                // Deterministic technical default: a drawable contact first,
                // otherwise a disclosed area. Real target selection is later.
                if (!found || (selected.IsArea && !outline.IsArea) ||
                    (selected.IsArea == outline.IsArea && outline.ObservationId.CompareTo(selected.ObservationId) < 0))
                {
                    selected = outline;
                    frame = candidate;
                    found = true;
                }
            }
            return found;
        }

        public static bool SameObservation(TechnicalBattleIntelOutline first, TechnicalBattleIntelOutline second) =>
            first.IsArea == second.IsArea && first.ObservationId == second.ObservationId;

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
