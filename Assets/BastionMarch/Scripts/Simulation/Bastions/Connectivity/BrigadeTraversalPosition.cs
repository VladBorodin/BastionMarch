using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// An internal crew position. A shaft landing is not a module position:
    /// its address retains both the deck and the side even in an empty corridor.
    /// The default value is invalid (not an undeployed position).
    /// </summary>
    public readonly struct BrigadeTraversalPosition : IEquatable<BrigadeTraversalPosition>
    {
        public Guid? ModuleId { get; }
        public CargoShaftLandingAddress? LadderLanding { get; }
        public bool IsValid => ModuleId.HasValue != LadderLanding.HasValue;

        private BrigadeTraversalPosition(Guid? moduleId, CargoShaftLandingAddress? ladderLanding)
        {
            ModuleId = moduleId;
            LadderLanding = ladderLanding;
        }

        public static BrigadeTraversalPosition InModule(Guid moduleId)
        {
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id cannot be empty.", nameof(moduleId));
            return new BrigadeTraversalPosition(moduleId, null);
        }

        public static BrigadeTraversalPosition OnLadder(CargoShaftLandingAddress landing)
        {
            if (landing.ShaftModuleId == Guid.Empty)
                throw new ArgumentException("Landing must have a shaft id.", nameof(landing));
            return new BrigadeTraversalPosition(null, landing);
        }

        public bool Equals(BrigadeTraversalPosition other) =>
            ModuleId == other.ModuleId && Nullable.Equals(LadderLanding, other.LadderLanding);

        public override bool Equals(object obj) =>
            obj is BrigadeTraversalPosition other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (ModuleId.GetHashCode() * 397) ^ LadderLanding.GetHashCode();
            }
        }
    }
}
