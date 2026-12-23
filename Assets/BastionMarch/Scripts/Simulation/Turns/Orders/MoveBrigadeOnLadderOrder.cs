using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Turns.Orders
{
    /// <summary>
    /// One addressed ladder phase. No fake module or physical passage ID.
    /// The reserved brigade must occupy Step.From when this order executes.
    /// </summary>
    public sealed class MoveBrigadeOnLadderOrder : BrigadeTurnOrder
    {
        public CargoShaftLadderPhaseStep Step { get; }

        public MoveBrigadeOnLadderOrder(Guid orderId, Guid brigadeId, CargoShaftLadderPhaseStep step)
            : base(orderId, 1, brigadeId)
        {
            Step = step ?? throw new ArgumentNullException(nameof(step));
        }
    }
}
