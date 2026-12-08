using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Axis-aligned rectangle in bastion-local cell units, not world coordinates.
    /// Cell (X, Deck) spans [X, X + 1] and [Deck, Deck + 1].
    /// Negative coordinates and positions beyond the hull are permitted.
    /// </summary>
    public readonly struct BastionAttachmentLocalBounds
    {
        public decimal MinX { get; }
        public decimal MinDeck { get; }
        public decimal MaxX { get; }
        public decimal MaxDeck { get; }

        public bool IsValid => MaxX > MinX && MaxDeck > MinDeck;

        public BastionAttachmentLocalBounds(decimal minX, decimal minDeck, decimal maxX, decimal maxDeck)
        {
            if (maxX <= minX)
                throw new ArgumentOutOfRangeException(nameof(maxX));
            if (maxDeck <= minDeck)
                throw new ArgumentOutOfRangeException(nameof(maxDeck));

            MinX = minX;
            MinDeck = minDeck;
            MaxX = maxX;
            MaxDeck = maxDeck;
        }

        // Mounting reservations conflict only when their interiors overlap.
        // Touching edges or corners do not reserve the same area.
        public bool OverlapsArea(BastionAttachmentLocalBounds other) => IsValid && other.IsValid &&
            MinX < other.MaxX && MaxX > other.MinX &&
            MinDeck < other.MaxDeck && MaxDeck > other.MinDeck;

        // Boundaries are inclusive, consistent with battle envelope queries.
        public bool Contains(decimal x, decimal deck) => IsValid &&
            x >= MinX && x <= MaxX && deck >= MinDeck && deck <= MaxDeck;
    }
}
