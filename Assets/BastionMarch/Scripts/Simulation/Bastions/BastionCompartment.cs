using System;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// A captured structural cell inside one bastion. Equipment occupancy
    /// is optional and is never the identity of the compartment itself.
    /// No mutable module or crew state is retained.
    /// </summary>
    public sealed class BastionCompartment
    {
        public GridPosition Cell { get; }
        public Guid? ModuleId { get; }
        public bool IsEmpty => !ModuleId.HasValue;
        public bool RequiresDeckAwareTraversal { get; }

        internal BastionCompartment(GridPosition cell, ModuleInstance module)
        {
            Cell = cell;
            ModuleId = module?.Id;
            RequiresDeckAwareTraversal = module != null && module.Definition.RequiresDeckAwareTraversal;
        }
    }
}
