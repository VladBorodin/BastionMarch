using System;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Local identity of one oriented cell face. Membership in the exterior
    /// is decided by the hull mask, not by this value or module occupancy.
    /// </summary>
    public readonly struct BastionHullFace : IEquatable<BastionHullFace>
    {
        public GridPosition Cell { get; }
        public GridDirection Direction { get; }

        public BastionHullFace(GridPosition cell, GridDirection direction)
        {
            // Valid grid indices never reach int.MaxValue. A neighbor of
            // an edge cell may be outside the grid but remains representable.
            if (cell.X < 0 || cell.Deck < 0 || cell.X == int.MaxValue || cell.Deck == int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(cell));
            if (direction != GridDirection.Left && direction != GridDirection.Right &&
                direction != GridDirection.Down && direction != GridDirection.Up)
                throw new ArgumentOutOfRangeException(nameof(direction));
            Cell = cell;
            Direction = direction;
        }

        public GridPosition AdjacentCell
        {
            get
            {
                switch (Direction)
                {
                    case GridDirection.Left: return new GridPosition(Cell.X - 1, Cell.Deck);
                    case GridDirection.Right: return new GridPosition(Cell.X + 1, Cell.Deck);
                    case GridDirection.Down: return new GridPosition(Cell.X, Cell.Deck - 1);
                    case GridDirection.Up: return new GridPosition(Cell.X, Cell.Deck + 1);
                    default: throw new InvalidOperationException("Invalid face direction.");
                }
            }
        }

        public bool Equals(BastionHullFace other) => Cell == other.Cell && Direction == other.Direction;
        public override bool Equals(object obj) => obj is BastionHullFace other && Equals(other);
        public override int GetHashCode() => unchecked((Cell.GetHashCode() * 397) ^ (int)Direction);
        public static bool operator ==(BastionHullFace left, BastionHullFace right) => left.Equals(right);
        public static bool operator !=(BastionHullFace left, BastionHullFace right) => !left.Equals(right);
    }
}
