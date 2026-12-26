using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Resolution;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// A reservation is a scheduled action, not an execution result.
    /// Only known movement orders expose a typed route address; other
    /// order types remain generic until their presentation contracts exist.
    /// </summary>
    public sealed class BrigadeScheduledActionState
    {
        public Guid OrderId { get; }
        public TurnPlanEntryKind Kind { get; }
        public BrigadeTraversalPosition? Source { get; }
        public BrigadeTraversalPosition? Target { get; }
        public Guid? PassageId { get; }
        public int RequiredPhases { get; }
        public int CompletedPhases { get; }
        public bool IsConfirmed { get; }
        public IReadOnlyList<int> ReservedPhases { get; }

        internal BrigadeScheduledActionState(ITurnOrder order, OrderExecutionState execution,
            bool isConfirmed, IEnumerable<int> reservedPhases)
        {
            OrderId = order.OrderId;
            RequiredPhases = execution?.RequiredPhases ?? order.RequiredPhases;
            CompletedPhases = execution?.CompletedPhases ?? 0;
            IsConfirmed = isConfirmed;
            ReservedPhases = Array.AsReadOnly(reservedPhases.OrderBy(phase => phase).ToArray());
            Kind = TurnPlanEntryKind.Move;
            if (order is MoveBrigadeOrder move)
            {
                Source = BrigadeTraversalPosition.InModule(move.SourceModuleId);
                Target = BrigadeTraversalPosition.InModule(move.TargetModuleId);
                PassageId = move.PassageId;
            }
            else if (order is MoveBrigadeOnLadderOrder ladder)
            {
                Source = ladder.Step.From;
                Target = ladder.Step.To;
            }
            else if (order is MoveBrigadeThroughCompartmentOrder compartment)
            {
                Source = compartment.Step.From;
                Target = compartment.Step.To;
            }
            else
                Kind = TurnPlanEntryKind.Other;
        }
    }

    /// <summary>
    /// Separates a brigade's actual work/location, reserved actions and its
    /// registered route. Old inactive plan records are not current tasks.
    /// </summary>
    public sealed class BrigadeTaskPresentationState
    {
        public BrigadePresentationState Brigade { get; }
        public Guid BrigadeId => Brigade.BrigadeId;
        public BrigadeTraversalPosition? ActualPosition { get; }
        public Guid? AssignedWorkModuleId => Brigade.IsWorking ? Brigade.CurrentModuleId : null;
        public bool CanPerformAssignedWork => Brigade.CanPerformAssignedWork;

        public BrigadeRouteProgressPresentationState ModuleRoute { get; }
        public BrigadeRouteProgressPresentationState TraversalRoute { get; }
        public BrigadeRouteProgressPresentationState RouteForDisplay =>
            ModuleRoute?.CanDisplayPath == true ? ModuleRoute :
                TraversalRoute?.CanDisplayPath == true ? TraversalRoute : null;
        public IReadOnlyList<BrigadeScheduledActionState> ScheduledActions { get; }

        internal BrigadeTaskPresentationState(BrigadePresentationState brigade,
            BrigadeTraversalPosition? actualPosition, BrigadeRouteProgressPresentationState moduleRoute,
            BrigadeRouteProgressPresentationState traversalRoute, IEnumerable<BrigadeScheduledActionState> actions)
        {
            Brigade = brigade;
            ActualPosition = actualPosition;
            ModuleRoute = moduleRoute;
            TraversalRoute = traversalRoute;
            ScheduledActions = Array.AsReadOnly(actions.ToArray());
        }
    }
}
