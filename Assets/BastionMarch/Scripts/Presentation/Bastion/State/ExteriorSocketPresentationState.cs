using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Frozen structural socket capability. Unreserved is not a placement,
    /// traversal or weapon-readiness assessment.
    /// </summary>
    public sealed class ExteriorSocketPresentationState
    {
        public Guid ModuleId { get; }
        public string SocketKey { get; }
        public ExteriorSocketFunction Function { get; }
        public BastionHullFace Face { get; }
        public bool IsReserved { get; }

        public ExteriorSocketPresentationState(Guid moduleId, string socketKey, ExteriorSocketFunction function,
            BastionHullFace face, bool isReserved)
        {
            if (moduleId == Guid.Empty)
                throw new ArgumentException("Module id is required.", nameof(moduleId));
            if (string.IsNullOrWhiteSpace(socketKey))
                throw new ArgumentException("Socket key is required.", nameof(socketKey));
            if (!Enum.IsDefined(typeof(ExteriorSocketFunction), function))
                throw new ArgumentOutOfRangeException(nameof(function));

            ModuleId = moduleId;
            SocketKey = socketKey;
            Function = function;
            Face = new BastionHullFace(face.Cell, face.Direction);
            IsReserved = isReserved;
        }
    }
}
