using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Presentation.Battle
{
    public enum BrigadeRouteProgressStatus
    {
        Active,
        Completed,
        Blocked,
        Cancelled
    }

    /// <summary>One exact registered phase, without an order or live passage reference.</summary>
    public sealed class BrigadeRegisteredRouteStep
    {
        public BrigadeTraversalPosition From { get; }
        public BrigadeTraversalPosition To { get; }
        public RouteStepPresentationState ModuleStep { get; }
        public Guid? CompartmentDoorId { get; }
        public Guid? CorridorShaftId { get; }
        public CargoShaftLandingAddress? LadderEntry { get; }
        public CargoShaftLandingAddress? LadderExit { get; }
        public IReadOnlyList<GridPosition> PathCells { get; }

        internal BrigadeRegisteredRouteStep(ModuleRouteStep step)
        {
            From = BrigadeTraversalPosition.InModule(step.FromModuleId);
            To = BrigadeTraversalPosition.InModule(step.ToModuleId);
            ModuleStep = new RouteStepPresentationState(step.PassageId, step.FromModuleId,
                step.ToModuleId, step.PassageType, step.Boundary, step.CorridorSection, step.LadderSection);
            PathCells = Array.Empty<GridPosition>();
        }

        private BrigadeRegisteredRouteStep(BrigadeTraversalRouteStep step)
        {
            From = step.From;
            To = step.To;
            if (step.CompartmentStep != null)
            {
                CompartmentDoorId = step.CompartmentStep.DoorId;
                CorridorShaftId = step.CompartmentStep.ShaftModuleId;
                PathCells = Array.AsReadOnly(step.CompartmentStep.PathCells.ToArray());
            }
            else
            {
                LadderEntry = step.LadderStep.Entry.Address;
                LadderExit = step.LadderStep.Exit.Address;
                PathCells = Array.AsReadOnly(step.LadderStep.PathCells.ToArray());
            }
        }

        internal static BrigadeRegisteredRouteStep Capture(BrigadeTraversalRouteStep step) =>
            step.ModuleStep != null ? new BrigadeRegisteredRouteStep(step.ModuleStep) :
                new BrigadeRegisteredRouteStep(step);
    }

    /// <summary>
    /// Progress of a plan already registered with the owning session. An
    /// active plan is not a guarantee of future traversability. Inactive or
    /// position-mismatched plans never supply a line to the route overlay.
    /// </summary>
    public sealed class BrigadeRouteProgressPresentationState
    {
        public BrigadeRouteProgressStatus Status { get; }
        public BrigadeTraversalPosition ExpectedPosition { get; }
        public BrigadeTraversalPosition Target { get; }
        public int TotalStepCount { get; }
        public int CompletedStepCount { get; }
        public int UnexecutedStepCount => TotalStepCount - CompletedStepCount;
        public bool CanDisplayPath { get; }
        public IReadOnlyList<BrigadeRegisteredRouteStep> RemainingPath { get; }

        private BrigadeRouteProgressPresentationState(BrigadeRouteProgressStatus status,
            BrigadeTraversalPosition expectedPosition, BrigadeTraversalPosition target,
            int total, int completed, BrigadeTraversalPosition? actualPosition,
            bool available, IEnumerable<BrigadeRegisteredRouteStep> remaining)
        {
            Status = status;
            ExpectedPosition = expectedPosition;
            Target = target;
            TotalStepCount = total;
            CompletedStepCount = completed;
            CanDisplayPath = status == BrigadeRouteProgressStatus.Active && available &&
                actualPosition.HasValue && actualPosition.Value.Equals(expectedPosition);
            RemainingPath = CanDisplayPath
                ? Array.AsReadOnly(remaining.ToArray())
                : (IReadOnlyList<BrigadeRegisteredRouteStep>)Array.Empty<BrigadeRegisteredRouteStep>();
        }

        internal static BrigadeRouteProgressPresentationState Capture(BrigadeRoutePlan plan,
            BrigadeTraversalPosition? actualPosition, bool available) =>
            new BrigadeRouteProgressPresentationState(
                plan.IsCompleted ? BrigadeRouteProgressStatus.Completed :
                plan.IsBlocked ? BrigadeRouteProgressStatus.Blocked : BrigadeRouteProgressStatus.Active,
                BrigadeTraversalPosition.InModule(plan.CurrentModuleId),
                BrigadeTraversalPosition.InModule(plan.TargetModuleId),
                plan.TotalStepCount, plan.CompletedStepCount, actualPosition, available,
                plan.Route.Steps.Skip(plan.CompletedStepCount).Select(step => new BrigadeRegisteredRouteStep(step)));

        internal static BrigadeRouteProgressPresentationState Capture(BrigadeTraversalRoutePlan plan,
            BrigadeTraversalPosition? actualPosition, bool available) =>
            new BrigadeRouteProgressPresentationState(
                plan.IsCompleted ? BrigadeRouteProgressStatus.Completed :
                plan.IsBlocked ? BrigadeRouteProgressStatus.Blocked :
                plan.IsCancelled ? BrigadeRouteProgressStatus.Cancelled : BrigadeRouteProgressStatus.Active,
                plan.CurrentPosition, plan.TargetPosition, plan.TotalStepCount, plan.CompletedStepCount,
                actualPosition, available,
                plan.Route.Steps.Skip(plan.CompletedStepCount).Select(BrigadeRegisteredRouteStep.Capture));
    }
}
