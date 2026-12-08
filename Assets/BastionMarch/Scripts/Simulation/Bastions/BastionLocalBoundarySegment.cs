using System;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Axis-aligned segment in bastion-local cell units. Endpoints run in
    /// increasing X or Deck. Does not certify topology or protection state.
    /// </summary>
    public readonly struct BastionLocalBoundarySegment
    {
        public decimal StartX { get; }
        public decimal StartDeck { get; }
        public decimal EndX { get; }
        public decimal EndDeck { get; }

        public bool IsValid => (StartX == EndX && StartDeck < EndDeck) ||
            (StartDeck == EndDeck && StartX < EndX);

        private BastionLocalBoundarySegment(decimal startX, decimal startDeck,
            decimal endX, decimal endDeck)
        {
            StartX = startX;
            StartDeck = startDeck;
            EndX = endX;
            EndDeck = endDeck;
        }

        public static BastionLocalBoundarySegment FromFace(BastionHullFace face) =>
            FromFaceInterval(face, 0m, 1m);

        public static BastionLocalBoundarySegment FromOpening(BastionExteriorOpening opening)
        {
            if (opening == null)
                throw new ArgumentNullException(nameof(opening));
            var segment = FromFaceInterval(opening.Face, opening.StartOffset, opening.EndOffset);
            if (!segment.IsValid)
                throw new ArgumentException("Opening interval cannot be represented in local coordinates.", nameof(opening));
            return segment;
        }

        public static BastionLocalBoundarySegment FromPartition(GridBoundarySegment boundary)
        {
            var a = boundary.CellA;
            var b = boundary.CellB;
            long dx = (long)b.X - a.X;
            long dd = (long)b.Deck - a.Deck;
            if (Math.Abs(dx) + Math.Abs(dd) != 1L || a.X < 0 || a.Deck < 0 ||
                b.X < 0 || b.Deck < 0 || a.X == int.MaxValue || a.Deck == int.MaxValue ||
                b.X == int.MaxValue || b.Deck == int.MaxValue)
                throw new ArgumentException("Boundary must join two valid adjacent cells.", nameof(boundary));

            if (dx != 0)
            {
                decimal x = Math.Max(a.X, b.X);
                return new BastionLocalBoundarySegment(x, a.Deck, x, (decimal)a.Deck + 1m);
            }
            decimal deck = Math.Max(a.Deck, b.Deck);
            return new BastionLocalBoundarySegment(a.X, deck, (decimal)a.X + 1m, deck);
        }

        private static BastionLocalBoundarySegment FromFaceInterval(BastionHullFace face,
            decimal start, decimal end)
        {
            // Validate the key even when passed a default value type.
            var validated = new BastionHullFace(face.Cell, face.Direction);
            decimal x = validated.Cell.X;
            decimal deck = validated.Cell.Deck;
            switch (validated.Direction)
            {
                case GridDirection.Left:
                    return new BastionLocalBoundarySegment(x, deck + start, x, deck + end);
                case GridDirection.Right:
                    return new BastionLocalBoundarySegment(x + 1m, deck + start, x + 1m, deck + end);
                case GridDirection.Down:
                    return new BastionLocalBoundarySegment(x + start, deck, x + end, deck);
                case GridDirection.Up:
                    return new BastionLocalBoundarySegment(x + start, deck + 1m, x + end, deck + 1m);
                default:
                    throw new ArgumentOutOfRangeException(nameof(face));
            }
        }
    }
}
