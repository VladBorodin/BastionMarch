using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Frozen armor-stack assessment for a real exterior face. A declared
    /// opening has independent protection; stack status does not establish
    /// the passability or damage geometry of the entire face.
    /// </summary>
    public sealed class HullFaceProtectionPresentationState
    {
        public Guid BastionId { get; }
        public BastionHullFace Face { get; }
        public BastionArmorBreachStatus ArmorStatus { get; }
        public ArmorLayerPresentationState BaseLayer { get; }
        public ArmorLayerPresentationState AdditionalLayer { get; }
        public EmergencySealPresentationState EmergencySeal { get; }
        public bool IsEmergencySealed { get; }
        public bool IsBreached => ArmorStatus == BastionArmorBreachStatus.Breached;
        public IReadOnlyList<ExteriorOpeningPresentationState> Openings { get; }

        internal HullFaceProtectionPresentationState(BastionArmorBreachSnapshot armor,
            IEnumerable<ExteriorOpeningPresentationState> openings)
        {
            if (armor == null)
                throw new ArgumentNullException(nameof(armor));
            if (!armor.ExteriorFace.HasValue || armor.Status == BastionArmorBreachStatus.BoundaryUnavailable)
                throw new ArgumentException("Armor assessment must describe an existing exterior face.", nameof(armor));
            if (openings == null)
                throw new ArgumentNullException(nameof(openings));

            BastionId = armor.BastionId;
            Face = armor.ExteriorFace.Value;
            ArmorStatus = armor.Status;
            BaseLayer = ArmorLayerPresentationState.Capture(armor.BaseLayer);
            AdditionalLayer = ArmorLayerPresentationState.Capture(armor.AdditionalLayer);
            EmergencySeal = armor.EmergencySeal == null ? null : new EmergencySealPresentationState(armor.EmergencySeal);
            IsEmergencySealed = armor.IsEmergencySealed;

            var items = openings.ToArray();
            if (items.Any(item => item == null || item.Face != Face) ||
                items.Select(item => item.OpeningId).Distinct().Count() != items.Length ||
                armor.HasOpening != (items.Length != 0))
                throw new ArgumentException("Openings must match the exterior face assessment.", nameof(openings));
            Openings = Array.AsReadOnly(items);
        }
    }
}
