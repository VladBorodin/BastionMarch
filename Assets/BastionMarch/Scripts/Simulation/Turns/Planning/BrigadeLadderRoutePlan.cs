using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Turns.Planning
{
    /// <summary>
    /// The specialized read-only view of a direct ladder route. Progress is
    /// owned by the same plan used to schedule mixed traversal, not duplicated.
    /// </summary>
    public sealed class BrigadeLadderRoutePlan
    {
        internal BrigadeTraversalRoutePlan TraversalPlan { get; }
        public Guid BrigadeId => TraversalPlan.BrigadeId;
        public CargoShaftLadderPhaseRoute Route { get; }
        public int CompletedStepCount => TraversalPlan.CompletedStepCount;
        public int TotalStepCount => TraversalPlan.TotalStepCount;
        public int RemainingStepCount => TraversalPlan.RemainingStepCount;
        public bool IsCompleted => TraversalPlan.IsCompleted;
        public bool IsBlocked => TraversalPlan.IsBlocked;
        public bool IsCancelled => TraversalPlan.IsCancelled;
        public bool IsActive => TraversalPlan.IsActive;
        public BrigadeTraversalPosition CurrentPosition => TraversalPlan.CurrentPosition;
        public BrigadeTraversalPosition TargetPosition => TraversalPlan.TargetPosition;
        public CargoShaftLadderPhaseStep NextStep => TraversalPlan.NextStep?.LadderStep;

        internal BrigadeLadderRoutePlan(Guid brigadeId, CargoShaftLadderPhaseRoute route)
        {
            Route = route ?? throw new ArgumentNullException(nameof(route));
            TraversalPlan = new BrigadeTraversalRoutePlan(brigadeId,
                new BrigadeTraversalRoute(route.Source, route.Target,
                    route.Steps.Select(step => new BrigadeTraversalRouteStep(step))));
        }
    }
}
