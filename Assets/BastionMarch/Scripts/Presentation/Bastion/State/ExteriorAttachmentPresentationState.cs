using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Frozen exterior attachment geometry in bastion-local cell units.
    /// Mounting, contact, obstruction and occupied areas are independent.
    /// Explicit attachment kind is captured; geometry and equipment state
    /// are not inferred from mounting faces.
    /// </summary>
    public sealed class ExteriorAttachmentPresentationState
    {
        public Guid AttachmentId { get; }
        public BastionExteriorAttachmentKind Kind { get; }
        public ExteriorSocketFunction RequiredSocketFunction => Kind == BastionExteriorAttachmentKind.TrackedRunningGear
            ? ExteriorSocketFunction.RunningGearMount : ExteriorSocketFunction.WeaponMount;
        public IReadOnlyList<BastionHullFace> MountingFaces { get; }
        public IReadOnlyList<BastionAttachmentLocalBounds> ContactBounds { get; }
        public IReadOnlyList<BastionAttachmentLocalBounds> FireObstructionBounds { get; }
        public IReadOnlyList<BastionAttachmentLocalBounds> MountingZones { get; }

        public Guid? SocketModuleId { get; }
        public string SocketKey { get; }
        public BastionHullFace? SocketFace { get; }
        public bool HasSocketBinding => SocketModuleId.HasValue;

        public ExteriorAttachmentPresentationState(Guid attachmentId, IEnumerable<BastionHullFace> mountingFaces,
            IEnumerable<BastionAttachmentLocalBounds> contactBounds,
            IEnumerable<BastionAttachmentLocalBounds> fireObstructionBounds,
            IEnumerable<BastionAttachmentLocalBounds> mountingZones,
            Guid? socketModuleId = null, string socketKey = null, BastionHullFace? socketFace = null,
            BastionExteriorAttachmentKind kind = BastionExteriorAttachmentKind.General)
        {
            if (attachmentId == Guid.Empty)
                throw new ArgumentException("Attachment id cannot be empty.", nameof(attachmentId));
            if (mountingFaces == null)
                throw new ArgumentNullException(nameof(mountingFaces));

            var faces = mountingFaces.Select(face => new BastionHullFace(face.Cell, face.Direction)).ToArray();
            if (faces.Length == 0 || faces.Distinct().Count() != faces.Length)
                throw new ArgumentException("Mounting faces must be nonempty and unique.", nameof(mountingFaces));

            // Socket metadata is optional. A mount-only attachment is valid,
            // but an incomplete or detached named binding is not.
            bool hasAnySocketField = socketModuleId.HasValue || socketKey != null || socketFace.HasValue;
            if (hasAnySocketField &&
                (!socketModuleId.HasValue || socketModuleId.Value == Guid.Empty ||
                 string.IsNullOrWhiteSpace(socketKey) || !socketFace.HasValue || !faces.Contains(socketFace.Value)))
                throw new ArgumentException("A socket binding must have a module, key and one of the mounting faces.");

            if (!Enum.IsDefined(typeof(BastionExteriorAttachmentKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));

            AttachmentId = attachmentId;
            Kind = kind;
            MountingFaces = Array.AsReadOnly(faces);
            ContactBounds = CopyBounds(contactBounds, nameof(contactBounds));
            FireObstructionBounds = CopyBounds(fireObstructionBounds, nameof(fireObstructionBounds));
            MountingZones = CopyBounds(mountingZones, nameof(mountingZones));
            SocketModuleId = socketModuleId;
            SocketKey = socketKey;
            SocketFace = socketFace;
            if (kind == BastionExteriorAttachmentKind.TrackedRunningGear)
                BastionExteriorAttachment.ValidateTrackedRunningGearGeometry(MountingFaces, SocketFace,
                    ContactBounds, FireObstructionBounds, MountingZones);
        }

        private static IReadOnlyList<BastionAttachmentLocalBounds> CopyBounds(
            IEnumerable<BastionAttachmentLocalBounds> bounds, string parameterName)
        {
            if (bounds == null)
                throw new ArgumentNullException(parameterName);

            var copy = bounds.ToArray();
            if (copy.Any(item => !item.IsValid))
                throw new ArgumentException("Geometry bounds must have positive dimensions.", parameterName);
            return Array.AsReadOnly(copy);
        }
    }
}
