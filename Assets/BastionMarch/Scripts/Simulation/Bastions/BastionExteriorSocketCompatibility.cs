using System;
using System.Linq;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    public enum BastionExteriorSocketCompatibilityResult
    {
        Compatible,
        NotExteriorFace,
        ModuleNotAtFace,
        SocketNotFound,
        FunctionMismatch,
        FaceMismatch
    }

    /// <summary>
    /// Structural compatibility of one requested connection. Does not reserve
    /// a socket, install equipment, assess traversal or require powered modules.
    /// </summary>
    public static class BastionExteriorSocketCompatibility
    {
        public static BastionExteriorSocketCompatibilityResult Assess(Bastion bastion,
            Guid moduleId, string socketKey, ExteriorSocketFunction function, BastionHullFace face)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id is required.", nameof(moduleId));
            if (string.IsNullOrWhiteSpace(socketKey))
                throw new ArgumentException("Socket key is required.", nameof(socketKey));
            if (!Enum.IsDefined(typeof(ExteriorSocketFunction), function))
                throw new ArgumentOutOfRangeException(nameof(function));
            if (!bastion.HullMask.IsExteriorFace(face))
                return BastionExteriorSocketCompatibilityResult.NotExteriorFace;
            if (!bastion.TryGetModuleAt(face.Cell, out var module) || module.Id != moduleId)
                return BastionExteriorSocketCompatibilityResult.ModuleNotAtFace;

            var socket = module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>()
                .SingleOrDefault(item => string.Equals(item.SocketKey, socketKey, StringComparison.Ordinal));
            if (socket == null)
                return BastionExteriorSocketCompatibilityResult.SocketNotFound;
            if (socket.Function != function)
                return BastionExteriorSocketCompatibilityResult.FunctionMismatch;

            var localCell = new GridPosition(face.Cell.X - module.Position.X,
                face.Cell.Deck - module.Position.Deck);
            if (socket.LocalCell != localCell || socket.Direction != face.Direction)
                return BastionExteriorSocketCompatibilityResult.FaceMismatch;

            return BastionExteriorSocketCompatibilityResult.Compatible;
        }
    }
}
