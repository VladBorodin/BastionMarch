using System;

namespace BastionMarch.Simulation.Bastions
{
    public enum BastionExteriorOpeningType
    {
        WeaponPort,
        Hatch,
        GarageGate
    }

    /// <summary>
    /// Immutable structural opening on part of one exterior face.
    /// Offsets run along the face in increasing X (Up/Down) or Deck (Left/Right).
    /// An opening does not imply free passage, zero armor or a usable weapon exit.
    /// </summary>
    public sealed class BastionExteriorOpening
    {
        public Guid Id { get; }
        public BastionHullFace Face { get; }
        public BastionExteriorSocketBinding SocketBinding { get; }
        public BastionExteriorOpeningType Type { get; }
        public decimal StartOffset { get; }
        public decimal EndOffset { get; }

        public BastionExteriorOpening(Guid id, BastionHullFace face,
            BastionExteriorOpeningType type, decimal startOffset, decimal endOffset)
            : this(id, face, type, startOffset, endOffset, null)
        {
        }

        public BastionExteriorOpening(Guid id, BastionHullFace face,
            BastionExteriorOpeningType type, decimal startOffset, decimal endOffset,
            BastionExteriorSocketBinding socketBinding)
        {
            if (id == Guid.Empty)
                throw new ArgumentException("Opening id cannot be empty.", nameof(id));
            if (!Enum.IsDefined(typeof(BastionExteriorOpeningType), type))
                throw new ArgumentOutOfRangeException(nameof(type));
            if (startOffset < 0m || startOffset >= 1m)
                throw new ArgumentOutOfRangeException(nameof(startOffset));
            if (endOffset <= startOffset || endOffset > 1m)
                throw new ArgumentOutOfRangeException(nameof(endOffset));

            Id = id;
            SocketBinding = socketBinding;
            Face = new BastionHullFace(face.Cell, face.Direction);
            Type = type;
            StartOffset = startOffset;
            EndOffset = endOffset;
        }

        /// <summary>Positive-length overlap on the same structural face.</summary>
        public bool Overlaps(BastionExteriorOpening other)
        {
            if (other == null)
                throw new ArgumentNullException(nameof(other));
            return Face == other.Face && StartOffset < other.EndOffset && other.StartOffset < EndOffset;
        }
    }
}
