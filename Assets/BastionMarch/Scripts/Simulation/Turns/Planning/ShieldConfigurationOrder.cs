using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Simulation.Turns.Planning
{
    /// <summary>Immutable module-scoped intention. No brigade reservation,
    /// live configuration change or phase execution is implied by registration.</summary>
    public sealed class ShieldConfigurationOrder
    {
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public Guid ModuleId { get; }
        public ShieldCoverageMode Mode { get; }
        public GridDirection? Direction { get; }

        internal ShieldConfigurationOrder(int turnNumber, int actionPhase, Guid moduleId,
            ShieldCoverageMode mode, GridDirection? direction)
        {
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;
            ModuleId = moduleId;
            Mode = mode;
            Direction = direction;
        }
    }
}
