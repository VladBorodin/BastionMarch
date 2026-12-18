using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Copied integrity of one layer; definition id is not a physical thickness,
    /// material, penetration result or an instruction to apply damage.
    /// </summary>
    public sealed class ArmorLayerPresentationState
    {
        public string DefinitionId { get; }
        public long MaximumIntegrity { get; }
        public long CurrentIntegrity { get; }
        public bool IsDestroyed => CurrentIntegrity == 0;
        public bool IsIntact => CurrentIntegrity == MaximumIntegrity;

        internal ArmorLayerPresentationState(ArmorLayerState layer)
        {
            if (layer == null)
                throw new ArgumentNullException(nameof(layer));
            DefinitionId = layer.Definition.Id;
            MaximumIntegrity = layer.Definition.MaximumIntegrity;
            CurrentIntegrity = layer.CurrentIntegrity;
        }

        internal static ArmorLayerPresentationState Capture(ArmorLayerState layer) =>
            layer == null ? null : new ArmorLayerPresentationState(layer);
    }
}
