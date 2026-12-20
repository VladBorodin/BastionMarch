using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Structural address of one landing and its same-deck corridor.
    /// The corridor occupies the depth of the shaft cell, not a second grid cell.
    /// This describes geometry, not an installed passage or permission to move.
    /// </summary>
    public sealed class CargoShaftDeckSection
    {
        public Guid ShaftModuleId { get; }
        public GridPosition ShaftCell { get; }
        public int Deck => ShaftCell.Deck;

        public GridPosition LeftCell => new GridPosition(ShaftCell.X - 1, Deck);
        public GridPosition RightCell => new GridPosition(ShaftCell.X + 1, Deck);

        // A hull cell may be empty; neither case creates a passage automatically.
        public bool LeftIsHullCell { get; }
        public bool RightIsHullCell { get; }
        public Guid? LeftModuleId { get; }
        public Guid? RightModuleId { get; }
        public bool HasOrdinaryModuleEndpoints { get; }

        public GridBoundarySegment? LeftBoundary => LeftIsHullCell
            ? new GridBoundarySegment(LeftCell, ShaftCell) : (GridBoundarySegment?)null;
        public GridBoundarySegment? RightBoundary => RightIsHullCell
            ? new GridBoundarySegment(ShaftCell, RightCell) : (GridBoundarySegment?)null;

        internal CargoShaftDeckSection(Guid shaftModuleId, GridPosition shaftCell,
            bool leftIsHullCell, bool rightIsHullCell, ModuleInstance left, ModuleInstance right)
        {
            ShaftModuleId = shaftModuleId;
            ShaftCell = shaftCell;
            LeftIsHullCell = leftIsHullCell;
            RightIsHullCell = rightIsHullCell;
            LeftModuleId = left?.Id;
            RightModuleId = right?.Id;
            HasOrdinaryModuleEndpoints = leftIsHullCell && rightIsHullCell &&
                left != null && right != null && left.Id != right.Id &&
                !left.Definition.RequiresDeckAwareTraversal && !right.Definition.RequiresDeckAwareTraversal;
        }

        /// <summary>
        /// Exact structural path through this deck only. Never enters the
        /// shaft as a module-level crew location, never changes deck.
        /// Permission, travel time and corridor damage are evaluated separately.
        /// </summary>
        public bool TryGetHorizontalBypass(GridPosition from, GridPosition to,
            out IReadOnlyList<GridPosition> cells)
        {
            cells = Array.Empty<GridPosition>();
            if (!HasOrdinaryModuleEndpoints)
                return false;

            if (!(from.Equals(LeftCell) && to.Equals(RightCell)) &&
                !(from.Equals(RightCell) && to.Equals(LeftCell)))
                return false;

            cells = Array.AsReadOnly(new[] { from, ShaftCell, to });
            return true;
        }
    }

    /// <summary>
    /// Rebuilds the per-deck corridor addresses from current module footprints.
    /// Intentionally independent of cabin power, position and technical state.
    /// Does not install legacy ModulePassage entries or alter armor topology.
    /// </summary>
    public static class CargoShaftDeckTopology
    {
        public static IReadOnlyList<CargoShaftDeckSection> Capture(Bastion bastion)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            var sections = new List<CargoShaftDeckSection>();
            foreach (var shaft in bastion.Modules
                .Where(module => module.Definition.Type == ModuleType.CargoShaft)
                .OrderBy(module => module.Position.X)
                .ThenBy(module => module.Position.Deck))
            {
                for (int offset = 0; offset < shaft.Definition.Size.Height; offset++)
                {
                    var cell = new GridPosition(shaft.Position.X, shaft.Position.Deck + offset);
                    var leftCell = new GridPosition(cell.X - 1, cell.Deck);
                    var rightCell = new GridPosition(cell.X + 1, cell.Deck);
                    bool leftIsHull = bastion.IsHullCell(leftCell);
                    bool rightIsHull = bastion.IsHullCell(rightCell);
                    ModuleInstance left = null;
                    ModuleInstance right = null;
                    if (leftIsHull)
                        bastion.TryGetModuleAt(leftCell, out left);
                    if (rightIsHull)
                        bastion.TryGetModuleAt(rightCell, out right);

                    sections.Add(new CargoShaftDeckSection(shaft.Id, cell,
                        leftIsHull, rightIsHull, left, right));
                }
            }

            return sections.AsReadOnly();
        }
    }
}
