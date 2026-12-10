using System;

namespace BastionMarch.Simulation.Bastions
{
    public enum BastionExteriorOpeningProtectionStatus
    {
        Uncovered,
        Open,
        Closed,
        Destroyed
    }

    /// <summary>Frozen protection state for one installed exterior opening.
    /// Clear of a cover does not imply a valid trajectory or crew passage.</summary>
    public sealed class BastionExteriorOpeningProtection
    {
        public BastionExteriorOpening Opening { get; }
        public ArmorLayerState Cover { get; }
        public bool IsOpen { get; }
        public BastionExteriorOpeningProtectionStatus Status => Cover == null
            ? BastionExteriorOpeningProtectionStatus.Uncovered
            : Cover.IsDestroyed ? BastionExteriorOpeningProtectionStatus.Destroyed
            : IsOpen ? BastionExteriorOpeningProtectionStatus.Open
            : BastionExteriorOpeningProtectionStatus.Closed;

        internal BastionExteriorOpeningProtection(BastionExteriorOpening opening,
            ArmorLayerState cover, bool isOpen)
        {
            Opening = opening ?? throw new ArgumentNullException(nameof(opening));
            if (cover == null && !isOpen)
                throw new ArgumentException("An uncovered opening cannot be closed.", nameof(isOpen));
            Cover = cover;
            IsOpen = isOpen;
        }

        internal BastionExteriorOpeningProtection WithOpen(bool isOpen) =>
            IsOpen == isOpen ? this : new BastionExteriorOpeningProtection(Opening, Cover, isOpen);

        internal BastionExteriorOpeningProtection WithDamage(long amount)
        {
            var after = Cover.WithIntegrityDamage(amount);
            return ReferenceEquals(after, Cover) ? this :
                new BastionExteriorOpeningProtection(Opening, after, IsOpen);
        }
    }
}
