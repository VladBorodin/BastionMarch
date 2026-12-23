using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Turns.Planning
{
    /// <summary>
    /// Session-owned progress along a captured addressed ladder route.
    /// The current position changes only after the matching phase commits.
    /// No public method can advance, cancel or unblock a retained plan.
    /// </summary>
    public sealed class BrigadeLadderRoutePlan
    {
        public Guid BrigadeId { get; }
        public CargoShaftLadderPhaseRoute Route { get; }
        public int CompletedStepCount { get; private set; }
        public int TotalStepCount => Route.PhaseCount;
        public int RemainingStepCount => TotalStepCount - CompletedStepCount;
        public bool IsCompleted => RemainingStepCount == 0;
        public bool IsBlocked { get; private set; }
        public bool IsCancelled { get; private set; }
        public bool IsActive => !IsCompleted && !IsBlocked && !IsCancelled;

        public BrigadeTraversalPosition CurrentPosition => CompletedStepCount == 0
            ? Route.Source : Route.Steps[CompletedStepCount - 1].To;
        public BrigadeTraversalPosition TargetPosition => Route.Target;
        public CargoShaftLadderPhaseStep NextStep => IsActive ? Route.Steps[CompletedStepCount] : null;

        internal BrigadeLadderRoutePlan(Guid brigadeId, CargoShaftLadderPhaseRoute route)
        {
            if (brigadeId == Guid.Empty)
                throw new ArgumentException("Brigade id cannot be empty.", nameof(brigadeId));
            Route = route ?? throw new ArgumentNullException(nameof(route));
            if (route.PhaseCount == 0)
                throw new ArgumentException("Route must contain at least one step.", nameof(route));
            BrigadeId = brigadeId;
        }

        internal bool TryAdvance(CargoShaftLadderPhaseStep step)
        {
            if (!IsActive || !ReferenceEquals(NextStep, step))
                return false;
            CompletedStepCount++;
            return true;
        }

        internal bool TryMarkBlocked()
        {
            if (!IsActive)
                return false;
            IsBlocked = true;
            return true;
        }

        internal bool TryCancel()
        {
            if (!IsActive)
                return false;
            IsCancelled = true;
            return true;
        }
    }
}
