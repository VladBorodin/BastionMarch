using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>A finite, axis-aligned boundary in battle-space units.
    /// Endpoint order preserves the local segment's direction after mirroring.</summary>
    public readonly struct BattleBoundarySegment
    {
        public BattlePosition Start { get; }
        public BattlePosition End { get; }

        public bool IsValid => (Start.X == End.X && Start.Y != End.Y) ||
            (Start.Y == End.Y && Start.X != End.X);

        internal BattleBoundarySegment(BattlePosition start, BattlePosition end)
        {
            Start = start;
            End = end;
            if (!IsValid)
                throw new ArgumentException("Boundary collapsed or is not axis aligned.", nameof(end));
        }
    }

    /// <summary>
    /// Converts cell-space geometry using the existing immutable battle pose.
    /// The grid rectangle maps to the participant's base envelope; external
    /// coordinates are permitted and never clamped to that envelope.
    /// No topology, protection, collision or visibility policy is applied.
    /// </summary>
    public sealed class BattleBastionGeometryTransform
    {
        private readonly BattleParticipant _participant;
        private readonly int _width;
        private readonly int _decks;

        public BattleBastionGeometryTransform(BattleParticipant participant)
        {
            _participant = participant ?? throw new ArgumentNullException(nameof(participant));
            if (participant.Bastion == null || !participant.HasGeometry)
                throw new ArgumentException("A bastion with battle geometry is required.", nameof(participant));
            _width = participant.Bastion.Width;
            _decks = participant.Bastion.DeckCount;
        }

        public BattlePosition ToBattlePoint(decimal x, decimal deck)
        {
            // Use each envelope dimension independently. Grid endpoints map
            // exactly to the base envelope, even for nonintegral cell scales.
            var local = new BattlePosition(Scale(x, _width, _participant.Geometry.Width),
                Scale(deck, _decks, _participant.Geometry.Height));
            return _participant.ToBattlePosition(local);
        }

        public BattleBoundarySegment ToBattleSegment(BastionLocalBoundarySegment segment)
        {
            if (!segment.IsValid)
                throw new ArgumentException("Invalid local segment.", nameof(segment));
            return new BattleBoundarySegment(ToBattlePoint(segment.StartX, segment.StartDeck),
                ToBattlePoint(segment.EndX, segment.EndDeck));
        }

        public BattleBounds ToBattleBounds(BastionAttachmentLocalBounds bounds)
        {
            if (!bounds.IsValid)
                throw new ArgumentException("Invalid local bounds.", nameof(bounds));
            var a = ToBattlePoint(bounds.MinX, bounds.MinDeck);
            var b = ToBattlePoint(bounds.MaxX, bounds.MaxDeck);
            // Facing Left reverses X but BattleBounds requires ordered corners.
            return new BattleBounds(new BattlePosition(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
                new BattlePosition(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
        }

        private static decimal Scale(decimal coordinate, int cells, decimal extent)
        {
            if (coordinate == 0m || coordinate == cells)
                return coordinate == 0m ? 0m : extent;
            try
            {
                return (coordinate * extent) / cells;
            }
            catch (OverflowException)
            {
                return (coordinate / cells) * extent;
            }
        }
    }
}
