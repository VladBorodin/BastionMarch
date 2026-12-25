using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Copied routing-door state, independent of module passages and exterior
    /// armor. The aperture fraction is a technical presentation convention.
    /// </summary>
    public sealed class CompartmentDoorPresentationState
    {
        public const decimal ApertureEnd = 0.55m;
        public Guid DoorId { get; }
        public bool IsStandard { get; }
        public GridPosition SourceCell { get; }
        public GridPosition TargetCell { get; }
        public GridBoundarySegment Boundary { get; }
        public ModulePassageTraversalMode TraversalMode { get; }
        public ModulePassageState State { get; }
        public bool IsOpen => State == ModulePassageState.Open;

        public CompartmentDoorPresentationState(CompartmentDoor door)
        {
            if (door == null)
                throw new ArgumentNullException(nameof(door));
            DoorId = door.Id;
            IsStandard = door.IsStandard;
            SourceCell = door.SourceCell;
            TargetCell = door.TargetCell;
            Boundary = door.Boundary;
            TraversalMode = door.TraversalMode;
            State = door.State;
        }

        public bool AllowsTraversal(GridPosition from, GridPosition to)
        {
            if (!IsOpen)
                return false;
            if (from.Equals(SourceCell) && to.Equals(TargetCell))
                return TraversalMode != ModulePassageTraversalMode.TargetToSourceOnly;
            if (from.Equals(TargetCell) && to.Equals(SourceCell))
                return TraversalMode != ModulePassageTraversalMode.SourceToTargetOnly;
            return false;
        }
    }
}
