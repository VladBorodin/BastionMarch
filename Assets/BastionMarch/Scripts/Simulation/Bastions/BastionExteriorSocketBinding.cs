using System;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Immutable reference to an installed module's named exterior socket.</summary>
    public sealed class BastionExteriorSocketBinding
    {
        public Guid ModuleId { get; }
        public string SocketKey { get; }
        public BastionHullFace Face { get; }

        public BastionExteriorSocketBinding(Guid moduleId, string socketKey, BastionHullFace face)
        {
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id is required.", nameof(moduleId));
            if (string.IsNullOrWhiteSpace(socketKey))
                throw new ArgumentException("Socket key is required.", nameof(socketKey));
            ModuleId = moduleId;
            SocketKey = socketKey;
            Face = new BastionHullFace(face.Cell, face.Direction);
        }

        internal bool Matches(Guid moduleId, string socketKey) => ModuleId == moduleId &&
            string.Equals(SocketKey, socketKey, StringComparison.Ordinal);
    }

    internal static class BastionExteriorOpeningSocketFunctions
    {
        internal static ExteriorSocketFunction ToSocketFunction(this BastionExteriorOpeningType type)
        {
            switch (type)
            {
                case BastionExteriorOpeningType.WeaponPort: return ExteriorSocketFunction.WeaponPort;
                case BastionExteriorOpeningType.Hatch: return ExteriorSocketFunction.InfantryHatch;
                case BastionExteriorOpeningType.GarageGate: return ExteriorSocketFunction.GarageGate;
                default: throw new ArgumentOutOfRangeException(nameof(type));
            }
        }
    }
}
