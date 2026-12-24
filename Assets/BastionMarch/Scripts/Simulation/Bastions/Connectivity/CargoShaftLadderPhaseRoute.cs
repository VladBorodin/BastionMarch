using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;
using System.Linq;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// One proposed phase on one ladder. A climb always changes exactly one
    /// deck; access without climbing changes room/landing position on one deck.
    /// Neither variant is an installed passage or a committed crew action.
    /// </summary>
    public sealed class CargoShaftLadderPhaseStep
    {
        public BrigadeTraversalPosition From { get; }
        public BrigadeTraversalPosition To { get; }
        public CargoShaftLanding Entry { get; }
        public CargoShaftLanding Exit { get; }
        public CargoShaftLadderSection ClimbSection { get; }
        public bool IsClimb => ClimbSection != null;
        public IReadOnlyList<GridPosition> PathCells { get; }

        internal CargoShaftLadderPhaseStep(BrigadeTraversalPosition from, BrigadeTraversalPosition to,
            CargoShaftLanding entry, CargoShaftLanding exit)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            Exit = exit ?? throw new ArgumentNullException(nameof(exit));
            if (!Matches(from, entry) || !Matches(to, exit) || from.Equals(to))
                throw new ArgumentException("Step positions must match distinct endpoints of the ladder.");
            if (entry.Address.Equals(exit.Address) && from.ModuleId.HasValue == to.ModuleId.HasValue)
                throw new ArgumentException("Same-deck access must connect a room and its landing.");

            From = from;
            To = to;
            if (!entry.Address.Equals(exit.Address))
                ClimbSection = entry.Address.Deck < exit.Address.Deck
                    ? new CargoShaftLadderSection(entry, exit)
                    : new CargoShaftLadderSection(exit, entry);

            var cells = new List<GridPosition>();
            if (from.ModuleId.HasValue)
                cells.Add(entry.AdjacentCell);
            cells.Add(entry.ShaftCell);
            if (IsClimb)
                cells.Add(exit.ShaftCell);
            if (to.ModuleId.HasValue)
                cells.Add(exit.AdjacentCell);
            PathCells = cells.AsReadOnly();
        }

        internal static bool Matches(BrigadeTraversalPosition position, CargoShaftLanding landing) =>
            position.IsValid && (position.LadderLanding.HasValue
                ? position.LadderLanding.Value.Equals(landing.Address)
                : landing.SupportsModuleOnlyEndpoint && position.ModuleId == landing.AdjacentModuleId);
    }

    /// <summary>
    /// Read-only candidate route through one explicitly selected ladder.
    /// A step is one phase, but this object does not reserve a phase/order.
    /// </summary>
    public sealed class CargoShaftLadderPhaseRoute
    {
        public BrigadeTraversalPosition Source { get; }
        public BrigadeTraversalPosition Target { get; }
        public IReadOnlyList<CargoShaftLadderPhaseStep> Steps { get; }
        public int PhaseCount => Steps.Count;

        internal CargoShaftLadderPhaseRoute(BrigadeTraversalPosition source, BrigadeTraversalPosition target,
            IEnumerable<CargoShaftLadderPhaseStep> steps)
        {
            if (!source.IsValid || !target.IsValid)
                throw new ArgumentException("Route positions must be valid.");
            if (steps == null)
                throw new ArgumentNullException(nameof(steps));

            var captured = steps.ToArray();
            var current = source;
            foreach (var step in captured)
            {
                if (step == null || !step.From.Equals(current))
                    throw new ArgumentException("Route steps must be continuous.", nameof(steps));
                current = step.To;
            }
            if (!current.Equals(target))
                throw new ArgumentException("Route must end at its requested target.", nameof(steps));

            Source = source;
            Target = target;
            Steps = Array.AsReadOnly(captured);
        }
    }

    /// <summary>
    /// Address-aware candidate builder for the future phase scheduler.
    /// Intermediate positions are real ladder landings even on empty decks;
    /// only the explicitly requested endpoints can be neighboring rooms.
    /// </summary>
    public static class CargoShaftLadderPhaseRouter
    {
        public static bool TryFind(Bastion bastion, Guid shaftModuleId, CargoShaftSide side,
            BrigadeTraversalPosition from, BrigadeTraversalPosition to, out CargoShaftLadderPhaseRoute route)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            route = null;
            if (shaftModuleId == Guid.Empty || !Enum.IsDefined(typeof(CargoShaftSide), side) ||
                !from.IsValid || !to.IsValid)
                return false;

            var landings = CargoShaftDeckTopology.Capture(bastion)
                .Where(deck => deck.ShaftModuleId == shaftModuleId)
                .OrderBy(deck => deck.Deck)
                .Select(deck => side == CargoShaftSide.Left ? deck.LeftLanding : deck.RightLanding)
                .ToArray();

            int Resolve(BrigadeTraversalPosition position)
            {
                int found = -1;
                for (int i = 0; i < landings.Length; i++)
                {
                    var landing = landings[i];
                    if (!CargoShaftLadderPhaseStep.Matches(position, landing))
                        continue;
                    if (found >= 0)
                        return -1; // Never guess a deck for an ambiguous room.
                    found = i;
                }
                return found;
            }

            int start = Resolve(from);
            int finish = Resolve(to);
            if (start < 0 || finish < 0)
                return false;

            var steps = new List<CargoShaftLadderPhaseStep>();
            if (start == finish)
            {
                // A standalone room/landing transfer is one phase. A
                // stationary request does not generate an empty move order.
                if (!from.Equals(to))
                    steps.Add(new CargoShaftLadderPhaseStep(from, to, landings[start], landings[finish]));
            }
            else
            {
                // Where an existing module-only adapter represents a section,
                // honor its traversal state without inventing a second open route.
                var adapters = bastion.CargoShaftLadderPassages
                    .Where(passage => passage.LadderSection.ShaftModuleId == shaftModuleId &&
                        passage.LadderSection.Side == side)
                    .ToDictionary(passage => passage.LadderSection.Lower.Address);
                int direction = start < finish ? 1 : -1;
                var current = from;
                for (int i = start; i != finish; i += direction)
                {
                    int next = i + direction;
                    var entry = landings[i];
                    var exit = landings[next];
                    if (exit.Address.Deck - entry.Address.Deck != direction)
                        return false;
                    var lower = landings[Math.Min(i, next)].Address;
                    if (adapters.TryGetValue(lower, out var adapter) && adapter.State != ModulePassageState.Open)
                        return false;

                    var destination = next == finish ? to : BrigadeTraversalPosition.OnLadder(exit.Address);
                    steps.Add(new CargoShaftLadderPhaseStep(current, destination, entry, exit));
                    current = destination;
                }
            }

            route = new CargoShaftLadderPhaseRoute(from, to, steps);
            return true;
        }

        /// <summary>
        /// Find a direct addressed route to an ordinary room on one ladder.
        /// Not a mixed room/ladder graph: ambiguous room or opposite-side
        /// endpoints are deliberately rejected by the same address router.
        /// </summary>
        public static bool TryFindToModule(Bastion bastion, BrigadeTraversalPosition source,
            Guid targetModuleId, out CargoShaftLadderPhaseRoute route)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            route = null;
            if (!source.IsValid || targetModuleId == Guid.Empty || source.ModuleId == targetModuleId)
                return false;

            var target = BrigadeTraversalPosition.InModule(targetModuleId);
            var landings = CargoShaftDeckTopology.Capture(bastion)
                .SelectMany(deck => new[] { deck.LeftLanding, deck.RightLanding })
                .Where(landing => CargoShaftLadderPhaseStep.Matches(target, landing))
                .OrderBy(landing => landing.Address.ShaftModuleId)
                .ThenBy(landing => landing.Address.Side);
            foreach (var landing in landings)
            {
                if (TryFind(bastion, landing.Address.ShaftModuleId, landing.Address.Side,
                        source, target, out var candidate) && candidate.PhaseCount > 0 &&
                    (route == null || candidate.PhaseCount < route.PhaseCount))
                    route = candidate;
            }
            return route != null;
        }

        /// <summary>
        /// Recheck a proposed phase against the current topology and existing
        /// logical passage state. No occupancy, order, or phase is changed.
        /// </summary>
        public static bool IsStepCurrent(Bastion bastion, CargoShaftLadderPhaseStep step)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (step == null)
                return false;
            if (!TryFind(bastion, step.Entry.Address.ShaftModuleId, step.Entry.Address.Side,
                    step.From, step.To, out var route) || route.PhaseCount != 1)
                return false;

            var current = route.Steps[0];
            return current.Entry.Address.Equals(step.Entry.Address) &&
                current.Exit.Address.Equals(step.Exit.Address) &&
                current.IsClimb == step.IsClimb &&
                current.PathCells.SequenceEqual(step.PathCells);
        }
    }
}
