using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    // Abstract game-space channels, not a physical weapon model. A caller
    // must establish that an effect is directed and eligible for transmission.
    public enum ArmorDirectedImpactKind
    {
        Kinetic,
        Thermal
    }

    public enum ArmorDirectedContactOutcome
    {
        NoImpact,
        Stopped,
        Penetrated,
        PassedDestroyedLayer
    }

    /// <summary>Immutable proposal for one layer and one directed channel.
    /// A positive residual is not yet a hit on any subsequent object.</summary>
    public sealed class ArmorDirectedContactResult
    {
        public ArmorLayerState Before { get; }
        public ArmorLayerState After { get; }
        public ArmorDirectedImpactKind Kind { get; }
        public ArmorDirectedContactOutcome Outcome { get; }
        public ArmorIncidenceContext Incidence { get; }
        public long IncomingUnits { get; }
        public long EffectiveResistance { get; }
        public long AbsorbedUnits { get; }
        public long ResidualUnits => IncomingUnits - AbsorbedUnits;
        public long IntegrityLoss => Before.CurrentIntegrity - After.CurrentIntegrity;
        public bool DestroyedByContact => !Before.IsDestroyed && After.IsDestroyed;

        internal ArmorDirectedContactResult(ArmorLayerState before, ArmorLayerState after,
            ArmorDirectedImpactKind kind, ArmorDirectedContactOutcome outcome, long incomingUnits,
            long effectiveResistance, long absorbedUnits, ArmorIncidenceContext incidence = null)
        {
            Before = before;
            After = after;
            Kind = kind;
            Incidence = incidence;
            Outcome = outcome;
            IncomingUnits = incomingUnits;
            EffectiveResistance = effectiveResistance;
            AbsorbedUnits = absorbedUnits;
        }
    }

    /// <summary>Prototype single-layer game rule, without geometry inference,
    /// random sampling, area effects, ammunition conversion or world mutation.
    /// Only the residual may be offered to the next eligible layer.</summary>
    public static class ArmorDirectedContactCalculator
    {
        public static ArmorDirectedContactResult Assess(ArmorLayerState layer,
            ArmorDirectedImpactKind kind, long incomingUnits) => Assess(layer, kind, incomingUnits, null);

        public static ArmorDirectedContactResult Assess(ArmorLayerState layer,
            ArmorDirectedImpactKind kind, long incomingUnits, ArmorIncidenceContext incidence)
        {
            if (layer == null)
                throw new ArgumentNullException(nameof(layer));
            if (incomingUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingUnits));

            long resistance;
            switch (kind)
            {
                case ArmorDirectedImpactKind.Kinetic:
                    resistance = layer.Definition.KineticResistance;
                    break;
                case ArmorDirectedImpactKind.Thermal:
                    resistance = layer.Definition.ThermalResistance;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }

            incidence?.ValidateKind(kind);
            // The nominal resistance does not degrade until the layer is destroyed. No
            // proportional degradation or retroactive refund on destruction.
            if (layer.IsDestroyed)
                resistance = 0;
            else if (incidence != null)
                resistance = incidence.ModifyResistance(resistance);
            long absorbed = Math.Min(incomingUnits, resistance);
            var after = layer.WithIntegrityDamage(absorbed);
            var outcome = incomingUnits == 0 ? ArmorDirectedContactOutcome.NoImpact
                : layer.IsDestroyed ? ArmorDirectedContactOutcome.PassedDestroyedLayer
                : absorbed == incomingUnits ? ArmorDirectedContactOutcome.Stopped
                : ArmorDirectedContactOutcome.Penetrated;
            return new ArmorDirectedContactResult(layer, after, kind, outcome,
                incomingUnits, resistance, absorbed, incidence);
        }
    }
}
