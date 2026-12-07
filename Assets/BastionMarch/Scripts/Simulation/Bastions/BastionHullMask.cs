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

        private bool IsWithinBounds(GridPosition position) => position.X >= 0 && position.X < Width &&
            position.Deck >= 0 && position.Deck < DeckCount;
    }
}
