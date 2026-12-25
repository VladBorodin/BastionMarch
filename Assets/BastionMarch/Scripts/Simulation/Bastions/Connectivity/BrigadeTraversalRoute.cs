using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Exactly one proposed phase using an existing module passage or an
    /// addressed ladder step or a cell-addressed compartment step. No variant commits a phase.
    /// </summary>
    public sealed class BrigadeTraversalRouteStep
    {
        public BrigadeTraversalPosition From { get; }
        public BrigadeTraversalPosition To { get; }
        public ModuleRouteStep ModuleStep { get; }
        public CargoShaftLadderPhaseStep LadderStep { get; }
        public CompartmentPhaseStep CompartmentStep { get; }

        internal BrigadeTraversalRouteStep(ModuleTraversalEdge edge)
        {
            ModuleStep = new ModuleRouteStep(edge);
            From = BrigadeTraversalPosition.InModule(ModuleStep.FromModuleId);
            To = BrigadeTraversalPosition.InModule(ModuleStep.ToModuleId);
        }

        internal BrigadeTraversalRouteStep(CargoShaftLadderPhaseStep step)
        {
            LadderStep = step ?? throw new ArgumentNullException(nameof(step));
            From = step.From;
            To = step.To;
        }

        internal BrigadeTraversalRouteStep(CompartmentPhaseStep step)
        {
            CompartmentStep = step ?? throw new ArgumentNullException(nameof(step));
            From = step.From;
            To = step.To;
        }
    }

    /// <summary>A continuous, immutable candidate route in phase units.</summary>
    public sealed class BrigadeTraversalRoute
    {
        public BrigadeTraversalPosition Source { get; }
        public BrigadeTraversalPosition Target { get; }
        public IReadOnlyList<BrigadeTraversalRouteStep> Steps { get; }
        public int PhaseCount => Steps.Count;

        internal BrigadeTraversalRoute(BrigadeTraversalPosition source, BrigadeTraversalPosition target,
            IEnumerable<BrigadeTraversalRouteStep> steps)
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
    /// Search ordinary modules and both addressed landings of every shaft
    /// in a single directed graph. A graph edge costs one phase under the
    /// existing movement contracts. No crew placement or orders are changed.
    /// </summary>
    public static class BrigadeTraversalRouteFinder
    {
        public static bool TryFind(Bastion bastion, BrigadeTraversalPosition from,
            BrigadeTraversalPosition to, out BrigadeTraversalRoute route) =>
            TryFindCore(bastion, from, to, false, out route);

        /// <summary>
        /// Full graph including real empty compartments. It remains read-only;
        /// explicit standalone phase planning can reserve and execute its steps.
        /// Module-target movement can fall back to this graph; a separate
        /// empty-cell target picker is still required.
        /// </summary>
        public static bool TryFindWithCompartments(Bastion bastion, BrigadeTraversalPosition from,
            BrigadeTraversalPosition to, out BrigadeTraversalRoute route) =>
            TryFindCore(bastion, from, to, true, out route);

        /// <summary>
        /// Standalone player movement preserves an existing module/ladder route
        /// when available; the complete graph supplies routes through ordinary
        /// compartment doors when the legacy graph has no connection.
        /// </summary>
        public static bool TryFindForMovement(Bastion bastion, BrigadeTraversalPosition from,
            BrigadeTraversalPosition to, out BrigadeTraversalRoute route) =>
            TryFind(bastion, from, to, out route) ||
            TryFindWithCompartments(bastion, from, to, out route);

        private static bool TryFindCore(Bastion bastion, BrigadeTraversalPosition from,
            BrigadeTraversalPosition to, bool includeCompartments, out BrigadeTraversalRoute route)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            route = null;
            if (!from.IsValid || !to.IsValid)
                return false;

            var outgoing = CaptureGraph(bastion, includeCompartments);
            if (!outgoing.ContainsKey(from) || !outgoing.ContainsKey(to))
                return false;

            var visited = new HashSet<BrigadeTraversalPosition> { from };
            var pending = new Queue<BrigadeTraversalPosition>();
            var predecessor = new Dictionary<BrigadeTraversalPosition, BrigadeTraversalRouteStep>();
            pending.Enqueue(from);
            while (pending.Count != 0 && !visited.Contains(to))
            {
                var current = pending.Dequeue();
                foreach (var step in outgoing[current])
                {
                    if (!visited.Add(step.To))
                        continue;
                    predecessor.Add(step.To, step);
                    pending.Enqueue(step.To);
                }
            }
            if (!visited.Contains(to))
                return false;

            var reversed = new List<BrigadeTraversalRouteStep>();
            for (var current = to; !current.Equals(from);)
            {
                var step = predecessor[current];
                reversed.Add(step);
                current = step.From;
            }
            reversed.Reverse();
            route = new BrigadeTraversalRoute(from, to, reversed);
            return true;
        }

        /// <summary>Recheck the captured step, not a replacement route.</summary>
        public static bool IsStepCurrent(Bastion bastion, BrigadeTraversalRouteStep step)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (step == null)
                return false;
            if (step.LadderStep != null)
                return CargoShaftLadderPhaseRouter.IsStepCurrent(bastion, step.LadderStep);

            if (step.CompartmentStep != null)
                return step.CompartmentStep.IsCurrent(bastion);

            var module = step.ModuleStep;
            return bastion.TryGetPassage(module.PassageId, out var passage) &&
                passage.Type == module.PassageType && passage.Boundary.Equals(module.Boundary) &&
                bastion.AssessPassageTraversal(module.PassageId, module.FromModuleId, module.ToModuleId).IsAllowed;
        }

        private static Dictionary<BrigadeTraversalPosition, List<BrigadeTraversalRouteStep>> CaptureGraph(Bastion bastion, bool includeCompartments)
        {
            var outgoing = bastion.Modules
                .Where(module => !module.Definition.RequiresDeckAwareTraversal)
                .ToDictionary(module => BrigadeTraversalPosition.InModule(module.Id),
                    module => new List<BrigadeTraversalRouteStep>());
            var decks = CargoShaftDeckTopology.Capture(bastion);
            var adapters = CargoShaftLadderPhaseRouter.CaptureAdapters(bastion);

            foreach (var deck in decks)
            {
                outgoing.Add(BrigadeTraversalPosition.OnLadder(deck.LeftLanding.Address),
                    new List<BrigadeTraversalRouteStep>());
                outgoing.Add(BrigadeTraversalPosition.OnLadder(deck.RightLanding.Address),
                    new List<BrigadeTraversalRouteStep>());
            }

            // Preserve each directed edge and its original passage ID.
            foreach (var edge in bastion.BuildTraversalGraph().Edges)
            {
                var step = new BrigadeTraversalRouteStep(edge);
                if (outgoing.ContainsKey(step.From) && outgoing.ContainsKey(step.To))
                    outgoing[step.From].Add(step);
            }

            if (includeCompartments)
            {
                foreach (var compartment in bastion.CaptureCompartments().Where(item => item.IsEmpty))
                    outgoing.Add(BrigadeTraversalPosition.InEmptyCompartment(compartment.Cell),
                        new List<BrigadeTraversalRouteStep>());

                foreach (var door in bastion.CompartmentDoors)
                {
                    if (CompartmentPhaseStep.TryCreateDoor(bastion, door, door.SourceCell, door.TargetCell,
                            out var forward))
                        outgoing[forward.From].Add(new BrigadeTraversalRouteStep(forward));
                    if (CompartmentPhaseStep.TryCreateDoor(bastion, door, door.TargetCell, door.SourceCell,
                            out var reverse))
                        outgoing[reverse.From].Add(new BrigadeTraversalRouteStep(reverse));
                }

                foreach (var deck in decks)
                {
                    if (CompartmentPhaseStep.TryCreateCorridor(bastion, deck, true, out var forward))
                        outgoing[forward.From].Add(new BrigadeTraversalRouteStep(forward));
                    if (CompartmentPhaseStep.TryCreateCorridor(bastion, deck, false, out var reverse))
                        outgoing[reverse.From].Add(new BrigadeTraversalRouteStep(reverse));
                }
            }

            void AddLadderStep(BrigadeTraversalPosition from, BrigadeTraversalPosition to,
                CargoShaftLanding entry, CargoShaftLanding exit)
            {
                if (CargoShaftLadderPhaseRouter.TryCreateStep(from, to, entry, exit, adapters, out var step))
                    outgoing[from].Add(new BrigadeTraversalRouteStep(step));
            }

            foreach (var deck in decks)
            {
                foreach (var landing in new[] { deck.LeftLanding, deck.RightLanding })
                {
                    var positions = PositionsAt(landing, includeCompartments);
                    if (positions.Length == 2)
                    {
                        AddLadderStep(positions[0], positions[1], landing, landing);
                        AddLadderStep(positions[1], positions[0], landing, landing);
                    }
                }
            }
            foreach (var section in CargoShaftDeckTopology.CaptureLadders(decks))
            {
                // Access and exit may be included in the adjacent-deck
                // phase, just as in an explicitly addressed ladder route.
                foreach (var lower in PositionsAt(section.Lower, includeCompartments))
                foreach (var upper in PositionsAt(section.Upper, includeCompartments))
                {
                    AddLadderStep(lower, upper, section.Lower, section.Upper);
                    AddLadderStep(upper, lower, section.Upper, section.Lower);
                }
            }

            // Deterministic equal-cost choices; prefer existing module
            // passages to addressed steps to the same destination.
            foreach (var position in outgoing.Keys.ToArray())
            {
                outgoing[position] = outgoing[position]
                    .OrderBy(step => step.ModuleStep != null ? 0 : step.CompartmentStep != null ? 1 : 2)
                    .ThenBy(step => step.To.ModuleId ?? step.To.LadderLanding?.ShaftModuleId ?? Guid.Empty)
                    .ThenBy(step => step.To.EmptyCompartment?.Deck ?? step.To.LadderLanding?.Deck ?? -1)
                    .ThenBy(step => step.To.EmptyCompartment?.X ?? -1)
                    .ThenBy(step => step.To.LadderLanding?.Side ?? CargoShaftSide.Left)
                    .ThenBy(step => step.ModuleStep?.PassageId ?? step.CompartmentStep?.DoorId ??
                        step.CompartmentStep?.ShaftModuleId ?? step.LadderStep?.Entry.Address.ShaftModuleId ?? Guid.Empty)
                    .ThenBy(step => step.LadderStep?.Entry.Address.Side ?? CargoShaftSide.Left)
                    .ToList();
            }
            return outgoing;
        }

        private static BrigadeTraversalPosition[] PositionsAt(CargoShaftLanding landing, bool includeCompartments)
        {
            var position = BrigadeTraversalPosition.OnLadder(landing.Address);
            if (includeCompartments && landing.HasEmptyCompartmentEndpoint)
                return new[] { position, BrigadeTraversalPosition.InEmptyCompartment(landing.AdjacentCell) };
            return landing.SupportsModuleOnlyEndpoint
                ? new[] { position, BrigadeTraversalPosition.InModule(landing.AdjacentModuleId.Value) }
                : new[] { position };
        }
    }
}
