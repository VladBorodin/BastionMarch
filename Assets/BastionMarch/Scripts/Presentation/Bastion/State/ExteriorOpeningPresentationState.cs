using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Installed exterior aperture and independent cover state.
    /// Null protection status is unresolved, not explicitly uncovered or open.
    /// The interval alone does not establish traversal or weapon readiness.
    /// </summary>
    public sealed class ExteriorOpeningPresentationState
    {
        public Guid OpeningId { get; }
        public BastionHullFace Face { get; }
        public BastionExteriorOpeningType Type { get; }
        public decimal StartOffset { get; }
        public decimal EndOffset { get; }
        public BastionExteriorOpeningProtectionStatus? ProtectionStatus { get; }
        public bool IsProtectionConfigured => ProtectionStatus.HasValue;
        public ArmorLayerPresentationState Cover { get; }
        public Guid? SocketModuleId { get; }
        public string SocketKey { get; }
        public bool HasSocketBinding => SocketModuleId.HasValue;

        internal ExteriorOpeningPresentationState(BastionExteriorOpening opening,
            BastionExteriorOpeningProtection protection)
        {
            if (opening == null)
                throw new ArgumentNullException(nameof(opening));
            if (protection != null && protection.Opening.Id != opening.Id)
                throw new ArgumentException("Protection belongs to another opening.", nameof(protection));

            OpeningId = opening.Id;
            Face = opening.Face;
            Type = opening.Type;
            StartOffset = opening.StartOffset;
            EndOffset = opening.EndOffset;
            ProtectionStatus = protection?.Status;
            Cover = ArmorLayerPresentationState.Capture(protection?.Cover);
            SocketModuleId = opening.SocketBinding?.ModuleId;
            SocketKey = opening.SocketBinding?.SocketKey;
        }
    }
}
