using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Construction-space candidates only, not active fields or world contacts.</summary>
    public static class BastionLocalShieldCoverage
    {
        public static bool TryGetFaces(BastionHullMask hull, GridPosition emitter,
            GridDirection direction, out IReadOnlyList<BastionHullFace> faces)
        {
            if (hull == null)
                throw new ArgumentNullException(nameof(hull));
            if (direction != GridDirection.Left && direction != GridDirection.Right &&
                direction != GridDirection.Up && direction != GridDirection.Down)
                throw new ArgumentOutOfRangeException(nameof(direction));
            faces = Array.Empty<BastionHullFace>();
            if (!hull.Contains(emitter))
                return false;
            var center = new BastionHullFace(emitter, direction).AdjacentCell;
            bool horizontal = direction == GridDirection.Up || direction == GridDirection.Down;
            var result = new BastionHullFace[3];
            for (int i = -1; i <= 1; i++)
            {
                var cell = new GridPosition(center.X + (horizontal ? i : 0),
                    center.Deck + (horizontal ? 0 : i));
                if (!hull.Contains(cell))
                    return false;
                var face = new BastionHullFace(cell, direction);
                if (!hull.IsExteriorFace(face) || !HasClearOutwardRay(hull, face))
                    return false;
                result[i + 1] = face;
            }
            faces = Array.AsReadOnly(result);
            return true;
        }

        public static bool HasAnyDirection(BastionHullMask hull, GridPosition emitter) =>
            TryGetFaces(hull, emitter, GridDirection.Left, out _) ||
            TryGetFaces(hull, emitter, GridDirection.Right, out _) ||
            TryGetFaces(hull, emitter, GridDirection.Up, out _) ||
            TryGetFaces(hull, emitter, GridDirection.Down, out _);

        // An edge into an enclosed hole is not an outward shield position.
        private static bool HasClearOutwardRay(BastionHullMask hull, BastionHullFace face)
        {
            var next = face.AdjacentCell;
            while (next.X >= 0 && next.X < hull.Width && next.Deck >= 0 && next.Deck < hull.DeckCount)
            {
                if (hull.Contains(next))
                    return false;
                next = new BastionHullFace(next, face.Direction).AdjacentCell;
            }
            return true;
        }
    }
}
