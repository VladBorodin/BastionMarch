using System;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// An internal crew route address. Empty compartments and shaft landings
    /// have exact cell/deck addresses independent of installed equipment.
    /// The default value is invalid (not an undeployed position).
    /// </summary>
    public readonly struct BrigadeTraversalPosition : IEquatable<BrigadeTraversalPosition>
    {
        public Guid? ModuleId { get; }
        public CargoShaftLandingAddress? LadderLanding { get; }
        public GridPosition? EmptyCompartment { get; }
        public bool IsValid => (ModuleId.HasValue ? 1 : 0) +
            (LadderLanding.HasValue ? 1 : 0) + (EmptyCompartment.HasValue ? 1 : 0) == 1;

        private BrigadeTraversalPosition(Guid? moduleId, CargoShaftLandingAddress? ladderLanding,
            GridPosition? emptyCompartment)
        {
            ModuleId = moduleId;
            LadderLanding = ladderLanding;
            EmptyCompartment = emptyCompartment;
        }

        public static BrigadeTraversalPosition InModule(Guid moduleId)
        {
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id cannot be empty.", nameof(moduleId));
            return new BrigadeTraversalPosition(moduleId, null, null);
        }

        public static BrigadeTraversalPosition OnLadder(CargoShaftLandingAddress landing)
        {
            if (landing.ShaftModuleId == Guid.Empty)
                throw new ArgumentException("Landing must have a shaft id.", nameof(landing));
            return new BrigadeTraversalPosition(null, landing, null);
        }

        public static BrigadeTraversalPosition InEmptyCompartment(GridPosition cell)
        {
            if (cell.X < 0 || cell.Deck < 0)
                throw new ArgumentOutOfRangeException(nameof(cell));
            return new BrigadeTraversalPosition(null, null, cell);
        }

        public bool Equals(BrigadeTraversalPosition other) =>
            ModuleId == other.ModuleId && Nullable.Equals(LadderLanding, other.LadderLanding) &&
            Nullable.Equals(EmptyCompartment, other.EmptyCompartment);

        public override bool Equals(object obj) =>
            obj is BrigadeTraversalPosition other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((ModuleId.GetHashCode() * 397) ^ LadderLanding.GetHashCode()) * 397 ^
                    EmptyCompartment.GetHashCode();
            }
        }
    }
}
