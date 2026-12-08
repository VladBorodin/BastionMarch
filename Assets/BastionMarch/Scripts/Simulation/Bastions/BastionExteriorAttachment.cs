using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Immutable identity and mounting faces of equipment outside the hull mask.
    /// Mounting does not imply contact geometry, obstruction or a hull cell.
    /// </summary>
    public sealed class BastionExteriorAttachment
    {
        public Guid Id { get; }
        public IReadOnlyList<BastionHullFace> MountingFaces { get; }

        public BastionExteriorAttachment(Guid id, IEnumerable<BastionHullFace> mountingFaces)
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
            MountingFaces = Array.AsReadOnly(faces.ToArray());
        }
    }
}
