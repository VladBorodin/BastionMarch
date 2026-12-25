using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// A read-only one-phase candidate through a cell-addressed door or a
    /// same-deck shaft corridor with an empty-compartment endpoint.
    /// </summary>
    public sealed class CompartmentPhaseStep
    {
        public BrigadeTraversalPosition From { get; }
        public BrigadeTraversalPosition To { get; }
        public IReadOnlyList<GridPosition> PathCells { get; }
        public Guid? DoorId { get; }
        public Guid? ShaftModuleId { get; }
        public int Deck => PathCells[0].Deck;

        private CompartmentPhaseStep(BrigadeTraversalPosition from, BrigadeTraversalPosition to,
            Guid? doorId, Guid? shaftModuleId, params GridPosition[] path)
        {
            From = from;
            To = to;
            DoorId = doorId;
            ShaftModuleId = shaftModuleId;
            PathCells = Array.AsReadOnly(path);
        }

        internal static bool TryCreateDoor(Bastion bastion, CompartmentDoor door,
            GridPosition fromCell, GridPosition toCell, out CompartmentPhaseStep step)
        {
            step = null;
            if (!door.AllowsTraversal(fromCell, toCell) ||
                !bastion.TryGetCompartmentRoutePosition(fromCell, out var from) ||
                !bastion.TryGetCompartmentRoutePosition(toCell, out var to) || from.Equals(to))
                return false;

            step = new CompartmentPhaseStep(from, to, door.Id, null, fromCell, toCell);
            return true;
        }

        internal static bool TryCreateCorridor(Bastion bastion, CargoShaftDeckSection section,
            bool leftToRight, out CompartmentPhaseStep step)
        {
            step = null;
            var fromCell = leftToRight ? section.LeftCell : section.RightCell;
            var toCell = leftToRight ? section.RightCell : section.LeftCell;
            if (!bastion.TryGetCompartmentRoutePosition(fromCell, out var from) ||
                !bastion.TryGetCompartmentRoutePosition(toCell, out var to) || from.Equals(to) ||
                (!from.EmptyCompartment.HasValue && !to.EmptyCompartment.HasValue))
                return false;

            // Both installed-module endpoints remain owned by the existing
            // corridor adapter, including its traversal state.
            step = new CompartmentPhaseStep(from, to, null, section.ShaftModuleId,
                fromCell, section.ShaftCell, toCell);
            return true;
        }

        internal bool IsCurrent(Bastion bastion)
        {
            CompartmentPhaseStep current;
            if (DoorId.HasValue)
            {
                if (!bastion.TryGetCompartmentDoor(DoorId.Value, out var door) ||
                    !TryCreateDoor(bastion, door, PathCells[0], PathCells[1], out current))
                    return false;
            }
            else
            {
                var section = CargoShaftDeckTopology.Capture(bastion)
                    .FirstOrDefault(deck => deck.ShaftModuleId == ShaftModuleId && deck.Deck == Deck);
                if (section == null || !TryCreateCorridor(bastion, section,
                        PathCells[0].X < PathCells[PathCells.Count - 1].X, out current))
                    return false;
            }

            return current.From.Equals(From) && current.To.Equals(To) &&
                current.PathCells.SequenceEqual(PathCells);
        }
    }
}
