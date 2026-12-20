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

        // The current crew placement stores a module ID, not an arbitrary
        // deck within a tall room. A single-deck room is an unambiguous endpoint.
        public bool SupportsModuleOnlyBypass { get; }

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
            SupportsModuleOnlyBypass = HasOrdinaryModuleEndpoints &&
                left.Definition.Size.Height == 1 && right.Definition.Size.Height == 1 &&
                left.Position.Deck == Deck && right.Position.Deck == Deck;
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

            return Capture(bastion.Modules, bastion.IsHullCell,
                cell => bastion.TryGetModuleAt(cell, out var module) ? module : null);
        }

        internal static IReadOnlyList<CargoShaftDeckSection> Capture(BastionGrid grid) =>
            Capture(grid.Modules, grid.IsHullCell,
                cell => grid.TryGetModuleAt(cell, out var module) ? module : null);

        private static IReadOnlyList<CargoShaftDeckSection> Capture(IEnumerable<ModuleInstance> modules,
            Func<GridPosition, bool> isHullCell, Func<GridPosition, ModuleInstance> moduleAt)
        {
            var sections = new List<CargoShaftDeckSection>();
            foreach (var shaft in modules
                .Where(module => module.Definition.Type == ModuleType.CargoShaft)
                .OrderBy(module => module.Position.X)
                .ThenBy(module => module.Position.Deck))
            {
                for (int offset = 0; offset < shaft.Definition.Size.Height; offset++)
                {
                    var cell = new GridPosition(shaft.Position.X, shaft.Position.Deck + offset);
                    var leftCell = new GridPosition(cell.X - 1, cell.Deck);
                    var rightCell = new GridPosition(cell.X + 1, cell.Deck);
                    bool leftIsHull = isHullCell(leftCell);
                    bool rightIsHull = isHullCell(rightCell);
                    ModuleInstance left = leftIsHull ? moduleAt(leftCell) : null;
                    ModuleInstance right = rightIsHull ? moduleAt(rightCell) : null;

                    sections.Add(new CargoShaftDeckSection(shaft.Id, cell,
                        leftIsHull, rightIsHull, left, right));
                }
            }

            return sections.AsReadOnly();
        }
    }
}
