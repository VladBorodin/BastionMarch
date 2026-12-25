using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    public enum CargoShaftSide
    {
        Left,
        Right
    }

    /// <summary>
    /// Structural address of one ladder landing. The two sides on a deck
    /// share a shaft cell but are distinct addresses, not module locations.
    /// </summary>
    public readonly struct CargoShaftLandingAddress : IEquatable<CargoShaftLandingAddress>
    {
        public Guid ShaftModuleId { get; }
        public int Deck { get; }
        public CargoShaftSide Side { get; }

        public CargoShaftLandingAddress(Guid shaftModuleId, int deck, CargoShaftSide side)
        {
            if (shaftModuleId == Guid.Empty)
                throw new ArgumentException("Shaft module id cannot be empty.", nameof(shaftModuleId));
            if (deck < 0)
                throw new ArgumentOutOfRangeException(nameof(deck));
            if (!Enum.IsDefined(typeof(CargoShaftSide), side))
                throw new ArgumentOutOfRangeException(nameof(side));
            ShaftModuleId = shaftModuleId;
            Deck = deck;
            Side = side;
        }

        public bool Equals(CargoShaftLandingAddress other) =>
            ShaftModuleId == other.ShaftModuleId && Deck == other.Deck && Side == other.Side;

        public override bool Equals(object obj) => obj is CargoShaftLandingAddress other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((ShaftModuleId.GetHashCode() * 397) ^ Deck) * 397 ^ (int)Side;
            }
        }
    }

    /// <summary>
    /// One actual stop on one side of the shaft. It exists even when the
    /// neighbor is an empty or exterior cell. That does not grant exit.
    /// </summary>
    public sealed class CargoShaftLanding
    {
        public CargoShaftLandingAddress Address { get; }
        public GridPosition ShaftCell { get; }
        public GridPosition AdjacentCell => new GridPosition(
            ShaftCell.X + (Address.Side == CargoShaftSide.Left ? -1 : 1), Address.Deck);
        public bool AdjacentIsHullCell { get; }
        public Guid? AdjacentModuleId { get; }
        // An empty internal compartment is not an exterior void. This is
        // geometry only; movement into it needs a cell-addressed contract.
        public bool HasEmptyCompartmentEndpoint => AdjacentIsHullCell && !AdjacentModuleId.HasValue;
        public bool HasOrdinaryModuleEndpoint { get; }
        public bool SupportsModuleOnlyEndpoint { get; }

        // Geometric side wall, not an installed opening or permission to exit.
        public GridBoundarySegment? SideBoundary => AdjacentIsHullCell
            ? new GridBoundarySegment(ShaftCell, AdjacentCell) : (GridBoundarySegment?)null;

        internal CargoShaftLanding(Guid shaftModuleId, GridPosition shaftCell, CargoShaftSide side,
            bool adjacentIsHullCell, ModuleInstance adjacent)
        {
            Address = new CargoShaftLandingAddress(shaftModuleId, shaftCell.Deck, side);
            ShaftCell = shaftCell;
            AdjacentIsHullCell = adjacentIsHullCell;
            AdjacentModuleId = adjacent?.Id;
            HasOrdinaryModuleEndpoint = adjacentIsHullCell && adjacent != null &&
                !adjacent.Definition.RequiresDeckAwareTraversal;
            SupportsModuleOnlyEndpoint = HasOrdinaryModuleEndpoint &&
                adjacent.Definition.Size.Height == 1 && adjacent.Position.Deck == Address.Deck;
        }
    }

    /// <summary>
    /// Exactly one deck of one of the two continuous ladders. It describes
    /// structural geometry and stops, not an installed passage or travel permission.
    /// </summary>
    public sealed class CargoShaftLadderSection
    {
        public CargoShaftLanding Lower { get; }
        public CargoShaftLanding Upper { get; }
        public Guid ShaftModuleId => Lower.Address.ShaftModuleId;
        public CargoShaftSide Side => Lower.Address.Side;

        // Inside one module footprint. Never register as armor or an opening.
        public GridBoundarySegment ClimbBoundary => new GridBoundarySegment(Lower.ShaftCell, Upper.ShaftCell);

        public bool SupportsModuleOnlyTransition => Lower.SupportsModuleOnlyEndpoint &&
            Upper.SupportsModuleOnlyEndpoint && Lower.AdjacentModuleId != Upper.AdjacentModuleId;

        internal CargoShaftLadderSection(CargoShaftLanding lower, CargoShaftLanding upper)
        {
            Lower = lower ?? throw new ArgumentNullException(nameof(lower));
            Upper = upper ?? throw new ArgumentNullException(nameof(upper));
            if (lower.Address.ShaftModuleId != upper.Address.ShaftModuleId ||
                lower.Address.Side != upper.Address.Side ||
                lower.ShaftCell.X != upper.ShaftCell.X ||
                upper.Address.Deck - lower.Address.Deck != 1)
                throw new ArgumentException("A ladder segment requires adjacent stops on the same side and shaft.");
        }

        /// <summary>
        /// Explicit geometry for a potential single-deck transition between
        /// unambiguous neighboring modules. Route scheduling evaluates
        /// availability and reserves the phase; this method does not move crew.
        /// </summary>
        public bool TryGetModuleEndpointPath(GridPosition from, GridPosition to,
            out IReadOnlyList<GridPosition> cells)
        {
            cells = Array.Empty<GridPosition>();
            if (!SupportsModuleOnlyTransition)
                return false;
            if (from.Equals(Lower.AdjacentCell) && to.Equals(Upper.AdjacentCell))
                cells = Array.AsReadOnly(new[] { from, Lower.ShaftCell, Upper.ShaftCell, to });
            else if (from.Equals(Upper.AdjacentCell) && to.Equals(Lower.AdjacentCell))
                cells = Array.AsReadOnly(new[] { from, Upper.ShaftCell, Lower.ShaftCell, to });
            return cells.Count != 0;
        }
    }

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
        public CargoShaftLanding LeftLanding { get; }
        public CargoShaftLanding RightLanding { get; }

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
            LeftLanding = new CargoShaftLanding(shaftModuleId, shaftCell,
                CargoShaftSide.Left, leftIsHullCell, left);
            RightLanding = new CargoShaftLanding(shaftModuleId, shaftCell,
                CargoShaftSide.Right, rightIsHullCell, right);
            LeftIsHullCell = leftIsHullCell;
            RightIsHullCell = rightIsHullCell;
            LeftModuleId = left?.Id;
            RightModuleId = right?.Id;
            HasOrdinaryModuleEndpoints = LeftLanding.HasOrdinaryModuleEndpoint &&
                RightLanding.HasOrdinaryModuleEndpoint && left.Id != right.Id;
            SupportsModuleOnlyBypass = HasOrdinaryModuleEndpoints &&
                LeftLanding.SupportsModuleOnlyEndpoint && RightLanding.SupportsModuleOnlyEndpoint;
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

        /// <summary>
        /// Two structural ladder runs per shaft, each divided into exact
        /// one-deck sections. The n-deck shaft always has 2*(n-1) segments,
        /// regardless of cabin condition or neighboring room availability.
        /// </summary>
        public static IReadOnlyList<CargoShaftLadderSection> CaptureLadders(Bastion bastion)
            => CaptureLadders(Capture(bastion));

        internal static IReadOnlyList<CargoShaftLadderSection> CaptureLadders(
            IReadOnlyList<CargoShaftDeckSection> decks)
        {
            var result = new List<CargoShaftLadderSection>();
            foreach (var shaft in decks.GroupBy(section => section.ShaftModuleId))
            {
                var ordered = shaft.OrderBy(section => section.Deck).ToArray();
                for (int i = 1; i < ordered.Length; i++)
                {
                    result.Add(new CargoShaftLadderSection(ordered[i - 1].LeftLanding, ordered[i].LeftLanding));
                    result.Add(new CargoShaftLadderSection(ordered[i - 1].RightLanding, ordered[i].RightLanding));
                }
            }
            return result.AsReadOnly();
        }

        /// <summary>
        /// Return every landing in order on one ladder, including both ends.
        /// Empty neighboring cells are not skipped. This is a geometric
        /// traversal description, not a phase plan or a route authorization.
        /// </summary>
        public static bool TryGetLadderPath(Bastion bastion, CargoShaftLandingAddress from,
            CargoShaftLandingAddress to, out IReadOnlyList<CargoShaftLanding> stops)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            stops = Array.Empty<CargoShaftLanding>();
            if (from.ShaftModuleId == Guid.Empty || from.ShaftModuleId != to.ShaftModuleId ||
                from.Side != to.Side)
                return false;

            int minDeck = Math.Min(from.Deck, to.Deck);
            int maxDeck = Math.Max(from.Deck, to.Deck);
            var ordered = Capture(bastion)
                .Where(section => section.ShaftModuleId == from.ShaftModuleId &&
                    section.Deck >= minDeck && section.Deck <= maxDeck)
                .OrderBy(section => section.Deck)
                .Select(section => from.Side == CargoShaftSide.Left ? section.LeftLanding : section.RightLanding)
                .ToArray();
            if (ordered.Length == 0 || ordered[0].Address.Deck != minDeck ||
                ordered[ordered.Length - 1].Address.Deck != maxDeck ||
                (long)ordered.Length != (long)maxDeck - minDeck + 1)
                return false;

            if (from.Deck > to.Deck)
                Array.Reverse(ordered);
            stops = Array.AsReadOnly(ordered);
            return true;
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
