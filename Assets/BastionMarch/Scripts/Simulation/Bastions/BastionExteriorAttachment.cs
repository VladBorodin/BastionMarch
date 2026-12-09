using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Immutable identity and mounting faces of equipment outside the hull mask.
    /// Mounting does not imply contact geometry, obstruction or a hull cell.
    /// Explicit local geometry is independent of mounting and presentation.
    /// </summary>
    public sealed class BastionExteriorAttachment
    {
        public Guid Id { get; }
        public IReadOnlyList<BastionHullFace> MountingFaces { get; }
        public BastionExteriorSocketBinding SocketBinding { get; }

        public IReadOnlyList<BastionAttachmentLocalBounds> ContactBounds { get; }
        public IReadOnlyList<BastionAttachmentLocalBounds> FireObstructionBounds { get; }
        public IReadOnlyList<BastionAttachmentLocalBounds> MountingZones { get; }

        public BastionExteriorAttachment(Guid id, IEnumerable<BastionHullFace> mountingFaces)
            : this(id, mountingFaces, Array.Empty<BastionAttachmentLocalBounds>(),
                Array.Empty<BastionAttachmentLocalBounds>())
        {
        }

        public BastionExteriorAttachment(Guid id, IEnumerable<BastionHullFace> mountingFaces,
            IEnumerable<BastionAttachmentLocalBounds> contactBounds,
            IEnumerable<BastionAttachmentLocalBounds> fireObstructionBounds)
            : this(id, mountingFaces, contactBounds, fireObstructionBounds,
                Array.Empty<BastionAttachmentLocalBounds>())
        {
        }

        public BastionExteriorAttachment(Guid id, IEnumerable<BastionHullFace> mountingFaces,
            IEnumerable<BastionAttachmentLocalBounds> contactBounds,
            IEnumerable<BastionAttachmentLocalBounds> fireObstructionBounds,
            IEnumerable<BastionAttachmentLocalBounds> mountingZones)
            : this(id, mountingFaces, contactBounds, fireObstructionBounds, mountingZones, null)
        {
        }

        public BastionExteriorAttachment(Guid id, IEnumerable<BastionHullFace> mountingFaces,
            IEnumerable<BastionAttachmentLocalBounds> contactBounds,
            IEnumerable<BastionAttachmentLocalBounds> fireObstructionBounds,
            IEnumerable<BastionAttachmentLocalBounds> mountingZones,
            BastionExteriorSocketBinding socketBinding)
        {
            if (id == Guid.Empty)
                throw new ArgumentException("Attachment id cannot be empty.", nameof(id));
            if (mountingFaces == null)
                throw new ArgumentNullException(nameof(mountingFaces));

            var faces = new List<BastionHullFace>();
            var unique = new HashSet<BastionHullFace>();
            foreach (var face in mountingFaces)
            {
                // Revalidate value types, including a potentially default face.
                var validated = new BastionHullFace(face.Cell, face.Direction);
                if (!unique.Add(validated))
                    throw new ArgumentException("Duplicate mounting face.", nameof(mountingFaces));
                faces.Add(validated);
            }
            if (faces.Count == 0)
                throw new ArgumentException("At least one mounting face is required.", nameof(mountingFaces));

            Id = id;
            SocketBinding = socketBinding;
            MountingFaces = Array.AsReadOnly(faces.ToArray());
            ContactBounds = CopyBounds(contactBounds, nameof(contactBounds));
            FireObstructionBounds = CopyBounds(fireObstructionBounds, nameof(fireObstructionBounds));
            MountingZones = CopyBounds(mountingZones, nameof(mountingZones));
        }

        private static IReadOnlyList<BastionAttachmentLocalBounds> CopyBounds(
            IEnumerable<BastionAttachmentLocalBounds> bounds, string parameterName)
        {
            if (bounds == null)
                throw new ArgumentNullException(parameterName);

            var copy = new List<BastionAttachmentLocalBounds>();
            foreach (var item in bounds)
            {
                // Default structs bypass the validating constructor.
                if (!item.IsValid)
                    throw new ArgumentException("Geometry bounds must have positive dimensions.", parameterName);
                copy.Add(item);
            }
            return Array.AsReadOnly(copy.ToArray());
        }
    }
}
