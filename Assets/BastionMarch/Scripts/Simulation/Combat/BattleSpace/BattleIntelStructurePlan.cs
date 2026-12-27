using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleIntelStructuralCellKnowledge
    {
        Unknown,
        EmptyCompartment,
        ObservedModule,
        OutsideHull
    }

    /// <summary>
    /// A disclosed entire footprint, with optional equipment identification.
    /// No actual module instance id, health, power, crew or work state.
    /// A cell believed occupied without a known footprint is not an invented 1x1 module.
    /// </summary>
    public sealed class BattleIntelModuleFootprint
    {
        public GridPosition Position { get; }
        public GridSize Size { get; }
        public string DefinitionId { get; }

        public BattleIntelModuleFootprint(GridPosition position, GridSize size, string definitionId = null)
        {
            if (position.X < 0 || position.Deck < 0)
                throw new ArgumentOutOfRangeException(nameof(position));
            if (size.Width <= 0 || size.Height <= 0)
                throw new ArgumentOutOfRangeException(nameof(size));
            if (definitionId != null && string.IsNullOrWhiteSpace(definitionId))
                throw new ArgumentException("A disclosed definition id cannot be blank.", nameof(definitionId));

            Position = position;
            Size = size;
            DefinitionId = definitionId;
        }

        internal long EndX => (long)Position.X + Size.Width;
        internal long EndDeck => (long)Position.Deck + Size.Height;

        public bool Contains(GridPosition cell) =>
            cell.X >= Position.X && cell.X < EndX &&
            cell.Deck >= Position.Deck && cell.Deck < EndDeck;
    }

    /// <summary>
    /// Explicitly disclosed internal grid and partial structural evidence in
    /// rear-to-front local coordinates. Absence of evidence is unknown, not
    /// empty or outside hull. The plan supplies neither world pose nor authority.
    /// </summary>
    public sealed class BattleIntelStructurePlan
    {
        private readonly HashSet<GridPosition> _empty;
        private readonly HashSet<GridPosition> _outside;

        public int Width { get; }
        public int DeckCount { get; }
        public decimal CellWidth { get; }
        public decimal DeckHeight { get; }
        public BattlePosition LocalGridOrigin { get; }
        public BattleBounds LocalGridBounds { get; }
        public IReadOnlyList<BattleIntelModuleFootprint> Modules { get; }
        public IReadOnlyList<GridPosition> EmptyCompartments { get; }
        public IReadOnlyList<GridPosition> OutsideHullCells { get; }
        public long KnownCellCount { get; }
        public bool HasCompleteCellCoverage => KnownCellCount == (long)Width * DeckCount;

        public BattleIntelStructurePlan(int width, int deckCount, decimal cellWidth, decimal deckHeight,
            BattlePosition localGridOrigin, IEnumerable<BattleIntelModuleFootprint> modules,
            IEnumerable<GridPosition> emptyCompartments, IEnumerable<GridPosition> outsideHullCells)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (deckCount <= 0) throw new ArgumentOutOfRangeException(nameof(deckCount));
            if (cellWidth <= 0m) throw new ArgumentOutOfRangeException(nameof(cellWidth));
            if (deckHeight <= 0m) throw new ArgumentOutOfRangeException(nameof(deckHeight));
            if (localGridOrigin.X < 0m || localGridOrigin.Y < 0m)
                throw new ArgumentOutOfRangeException(nameof(localGridOrigin));
            if (modules == null) throw new ArgumentNullException(nameof(modules));
            if (emptyCompartments == null) throw new ArgumentNullException(nameof(emptyCompartments));
            if (outsideHullCells == null) throw new ArgumentNullException(nameof(outsideHullCells));

            Width = width;
            DeckCount = deckCount;
            CellWidth = cellWidth;
            DeckHeight = deckHeight;
            LocalGridOrigin = localGridOrigin;
            var max = new BattlePosition(localGridOrigin.X + width * cellWidth,
                localGridOrigin.Y + deckCount * deckHeight);
            if (max.X <= localGridOrigin.X || max.Y <= localGridOrigin.Y)
                throw new ArgumentException("Grid dimensions exceed available coordinate precision.", nameof(localGridOrigin));
            LocalGridBounds = new BattleBounds(localGridOrigin, max);

            var footprints = new List<BattleIntelModuleFootprint>();
            long occupied = 0;
            foreach (var module in modules)
            {
                if (module == null || module.EndX > width || module.EndDeck > deckCount)
                    throw new ArgumentException("Disclosed module must be inside the grid.", nameof(modules));
                // No expansion to every cell, even for large footprints.
                foreach (var other in footprints)
                    if (module.Position.X < other.EndX && other.Position.X < module.EndX &&
                        module.Position.Deck < other.EndDeck && other.Position.Deck < module.EndDeck)
                        throw new ArgumentException("Disclosed module footprints overlap.", nameof(modules));

                footprints.Add(module);
                occupied += (long)module.Size.Width * module.Size.Height;
            }
            Modules = Array.AsReadOnly(footprints.OrderBy(module => module.Position.Deck)
                .ThenBy(module => module.Position.X).ToArray());

            _empty = CaptureCells(emptyCompartments, nameof(emptyCompartments));
            _outside = CaptureCells(outsideHullCells, nameof(outsideHullCells));
            if (_empty.Overlaps(_outside))
                throw new ArgumentException("A cell cannot be both an empty compartment and outside hull.", nameof(outsideHullCells));

            EmptyCompartments = Array.AsReadOnly(Ordered(_empty));
            OutsideHullCells = Array.AsReadOnly(Ordered(_outside));
            KnownCellCount = occupied + _empty.Count + _outside.Count;
        }

        private HashSet<GridPosition> CaptureCells(IEnumerable<GridPosition> cells, string parameter)
        {
            var result = new HashSet<GridPosition>();
            foreach (var cell in cells)
            {
                if (!Contains(cell) || !result.Add(cell) || TryGetModuleAt(cell, out _))
                    throw new ArgumentException("Disclosed cell is duplicated, outside the grid or occupied by a disclosed module.", parameter);
            }
            return result;
        }

        private static GridPosition[] Ordered(IEnumerable<GridPosition> cells) =>
            cells.OrderBy(cell => cell.Deck).ThenBy(cell => cell.X).ToArray();

        public bool Contains(GridPosition cell) =>
            cell.X >= 0 && cell.X < Width && cell.Deck >= 0 && cell.Deck < DeckCount;

        public bool TryGetModuleAt(GridPosition cell, out BattleIntelModuleFootprint module)
        {
            module = null;
            if (!Contains(cell))
                return false;
            foreach (var footprint in Modules)
            {
                if (!footprint.Contains(cell))
                    continue;
                module = footprint;
                return true;
            }
            return false;
        }

        public BattleIntelStructuralCellKnowledge GetCellKnowledge(GridPosition cell)
        {
            if (!Contains(cell))
                throw new ArgumentOutOfRangeException(nameof(cell));
            if (TryGetModuleAt(cell, out _))
                return BattleIntelStructuralCellKnowledge.ObservedModule;
            if (_empty.Contains(cell))
                return BattleIntelStructuralCellKnowledge.EmptyCompartment;
            if (_outside.Contains(cell))
                return BattleIntelStructuralCellKnowledge.OutsideHull;
            return BattleIntelStructuralCellKnowledge.Unknown;
        }
    }
}
