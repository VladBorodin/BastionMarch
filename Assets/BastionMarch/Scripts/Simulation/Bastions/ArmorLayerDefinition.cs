using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Shared, immutable game-space characteristics of a protective layer.
    /// Resistance is not integrity, physical thickness or a penetration result.
    /// A definition can be reused by many independent local layer states.</summary>
    public sealed class ArmorLayerDefinition
    {
        public string Id { get; }
        public long MaximumIntegrity { get; }
        public long KineticResistance { get; }
        public long ThermalResistance { get; }
        public int MassKg { get; }

        public ArmorLayerDefinition(string id, long maximumIntegrity,
            long kineticResistance, long thermalResistance, int massKg)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Armor definition id is required.", nameof(id));
            if (maximumIntegrity <= 0)
                throw new ArgumentOutOfRangeException(nameof(maximumIntegrity));
            if (kineticResistance < 0)
                throw new ArgumentOutOfRangeException(nameof(kineticResistance));
            if (thermalResistance < 0)
                throw new ArgumentOutOfRangeException(nameof(thermalResistance));
            if (massKg < 0)
                throw new ArgumentOutOfRangeException(nameof(massKg));

            Id = id;
            MaximumIntegrity = maximumIntegrity;
            KineticResistance = kineticResistance;
            ThermalResistance = thermalResistance;
            MassKg = massKg;
        }
    }
}
