using System;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// A horizontal door addressed by a real internal partition rather than
    /// by two mandatory equipment IDs. It is not an exterior opening or
    /// a module-only passage. Its state is used by the compartment router;
    /// armor cover and presentation integration are separate contracts.
    /// </summary>
    public sealed class CompartmentDoor
    {
        public Guid Id { get; }
        public bool IsStandard { get; }
        public GridPosition SourceCell { get; }
        public GridPosition TargetCell { get; }
        public GridBoundarySegment Boundary { get; }
        public ModulePassageTraversalMode TraversalMode { get; }
        public ModulePassageState State { get; private set; }

        internal CompartmentDoor(GridPosition source, GridPosition target,
            ModulePassageTraversalMode traversalMode, bool isStandard)
        {
            if (source.Deck != target.Deck || Math.Abs((long)source.X - target.X) != 1L)
                throw new ArgumentException("A compartment door joins adjacent cells on the same deck.");
            if (!Enum.IsDefined(typeof(ModulePassageTraversalMode), traversalMode))
                throw new ArgumentOutOfRangeException(nameof(traversalMode));
            Id = Guid.NewGuid();
            IsStandard = isStandard;
            SourceCell = source;
            TargetCell = target;
            Boundary = new GridBoundarySegment(source, target);
            TraversalMode = traversalMode;
            State = ModulePassageState.Open;
        }

        public void SetState(ModulePassageState state)
        {
            if (!Enum.IsDefined(typeof(ModulePassageState), state))
                throw new ArgumentOutOfRangeException(nameof(state));
            State = state;
        }

        public bool AllowsTraversal(GridPosition from, GridPosition to)
        {
            // Until the door's cover is integrated, only an explicitly open
            // door grants travel. Destroyed geometry is not a fabricated breach.
            if (State != ModulePassageState.Open)
                return false;
            if (from.Equals(SourceCell) && to.Equals(TargetCell))
                return TraversalMode != ModulePassageTraversalMode.TargetToSourceOnly;
            if (from.Equals(TargetCell) && to.Equals(SourceCell))
                return TraversalMode != ModulePassageTraversalMode.SourceToTargetOnly;
            return false;
        }
    }
}
