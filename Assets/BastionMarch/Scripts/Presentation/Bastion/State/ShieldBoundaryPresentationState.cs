using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Copied finite field edge in bastion-local CELL units, including coordinates
    /// outside the hull. Endpoint order and boundary index match the domain query.
    /// No world pose, physical thickness or collision is implied.
    /// </summary>
    public readonly struct ShieldBoundaryPresentationState
    {
        public decimal StartX { get; }
        public decimal StartDeck { get; }
        public decimal EndX { get; }
        public decimal EndDeck { get; }

        internal ShieldBoundaryPresentationState(BattleBoundarySegment boundary)
        {
            if (!boundary.IsValid)
                throw new ArgumentException("Field boundary must be nonempty and axis aligned.", nameof(boundary));
            StartX = boundary.Start.X;
            StartDeck = boundary.Start.Y;
            EndX = boundary.End.X;
            EndDeck = boundary.End.Y;
        }
    }
}
