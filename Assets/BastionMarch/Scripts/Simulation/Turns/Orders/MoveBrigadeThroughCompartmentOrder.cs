using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Turns.Orders
{
    /// <summary>
    /// One addressed phase through a compartment door or a shaft corridor.
    /// No fabricated equipment, passage ID or deployment outside the hull.
    /// </summary>
    public sealed class MoveBrigadeThroughCompartmentOrder : BrigadeTurnOrder
    {
        public CompartmentPhaseStep Step { get; }

        public MoveBrigadeThroughCompartmentOrder(Guid orderId, Guid brigadeId, CompartmentPhaseStep step)
            : base(orderId, 1, brigadeId)
        {
            Step = step ?? throw new ArgumentNullException(nameof(step));
        }
    }
}
