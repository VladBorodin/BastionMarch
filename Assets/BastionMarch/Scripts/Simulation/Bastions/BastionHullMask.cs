using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Immutable constructive cell membership, independent of module occupancy.</summary>
    public sealed class BastionHullMask
    {
        // Null represents the entire rectangle without allocating every cell.
        private readonly HashSet<GridPosition> _cells;

        public int Width { get; }
        public int DeckCount { get; }
        public long CellCount => _cells == null ? (long)Width * DeckCount : _cells.Count;

        public BastionHullMask(int width, int deckCount, IEnumerable<GridPosition> cells = null)
        {
            if (width <= 0)
                throw new ArgumentOutOfRangeException(nameof(width));
            if (deckCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(deckCount));

            Width = width;
            DeckCount = deckCount;
            if (cells == null)
                return;

            _cells = new HashSet<GridPosition>();
            foreach (var cell in cells)
            {
                if (!IsWithinBounds(cell))
                    throw new ArgumentException("Hull cell lies outside the grid.", nameof(cells));
                if (!_cells.Add(cell))
                    throw new ArgumentException("Duplicate hull cell.", nameof(cells));
            }
            if (_cells.Count == 0)
                throw new ArgumentException("Hull must contain at least one cell.", nameof(cells));
        }

        public bool Contains(GridPosition position) => IsWithinBounds(position) &&
            (_cells == null || _cells.Contains(position));

        public IEnumerable<GridPosition> EnumerateCells()
        {
            if (_cells != null)
            {
                foreach (var cell in _cells.OrderBy(item => item.Deck).ThenBy(item => item.X))
                    yield return cell;
                yield break;
            }

            for (int deck = 0; deck < DeckCount; deck++)
                for (int x = 0; x < Width; x++)
                    yield return new GridPosition(x, deck);
        }

        public bool IsExteriorFace(BastionHullFace face) => Contains(face.Cell) &&
            !Contains(face.AdjacentCell);

        // A face on a cavity is exterior to a cell, but cannot carry a roof fixture
        // or a running unit. All columns in [firstX, endX) must be open to the same side.
        internal bool HasOpenHorizontalSpan(int firstX, int endX, int deck, GridDirection direction)
        {
            if (direction != GridDirection.Up && direction != GridDirection.Down)
                throw new ArgumentOutOfRangeException(nameof(direction));
            if (firstX < 0 || firstX >= endX || endX > Width || deck < 0 || deck >= DeckCount)
                return false;
            bool above = direction == GridDirection.Up;
            if (_cells == null)
                return deck == (above ? DeckCount - 1 : 0);

            int supported = 0;
            foreach (var cell in _cells)
            {
                if (cell.X < firstX || cell.X >= endX)
                    continue;
                if (above ? cell.Deck > deck : cell.Deck < deck)
                    return false;
                if (cell.Deck == deck)
                    supported++;
            }
            return supported == endX - firstX;
        }

        // Stable cell order (Deck, X), then Left, Right, Down, Up.
        // An edge into a hole is also a hull/non-hull boundary; this does not
        // certify that the hole communicates with the outside world.
        public IEnumerable<BastionHullFace> EnumerateExteriorFaces()
        {
            foreach (var cell in EnumerateBoundaryCandidates())
            {
                var left = new BastionHullFace(cell, GridDirection.Left);
                if (IsExteriorFace(left)) yield return left;
                var right = new BastionHullFace(cell, GridDirection.Right);
                if (IsExteriorFace(right)) yield return right;
                var down = new BastionHullFace(cell, GridDirection.Down);
                if (IsExteriorFace(down)) yield return down;
                var up = new BastionHullFace(cell, GridDirection.Up);
                if (IsExteriorFace(up)) yield return up;
            }
        }

        private IEnumerable<GridPosition> EnumerateBoundaryCandidates()
        {
            if (_cells != null)
            {
                foreach (var cell in EnumerateCells())
                    yield return cell;
                yield break;
            }

            // A full rectangle has no interior boundary candidates.
            for (int deck = 0; deck < DeckCount; deck++)
            {
                if (deck == 0 || deck == DeckCount - 1)
                {
                    for (int x = 0; x < Width; x++)
                        yield return new GridPosition(x, deck);
                }
                else
                {
                    yield return new GridPosition(0, deck);
                    if (Width > 1)
                        yield return new GridPosition(Width - 1, deck);
                }
            }
        }

        private bool IsWithinBounds(GridPosition position) => position.X >= 0 && position.X < Width &&
            position.Deck >= 0 && position.Deck < DeckCount;
    }
}
