using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Bastions
{
    public enum BastionExteriorAttachmentKind
    {
        General,
        TrackedRunningGear,
        WheeledRunningGear,
        WalkingRunningGear,
        GravityRunningGear
    }

    public static class BastionExteriorAttachmentKinds
    {
        public static bool IsRunningGear(this BastionExteriorAttachmentKind kind) =>
            kind == BastionExteriorAttachmentKind.TrackedRunningGear ||
            kind == BastionExteriorAttachmentKind.WheeledRunningGear ||
            kind == BastionExteriorAttachmentKind.WalkingRunningGear ||
            kind == BastionExteriorAttachmentKind.GravityRunningGear;
    }

    /// <summary>
    /// Immutable identity and mounting faces of equipment outside the hull mask.
    /// Mounting does not imply contact geometry, obstruction or a hull cell.
    /// Explicit local geometry is independent of mounting and presentation.
    /// </summary>
    public sealed class BastionExteriorAttachment
    {
        public Guid Id { get; }
        public BastionExteriorAttachmentKind Kind { get; }
        public ExteriorSocketFunction RequiredSocketFunction => Kind.IsRunningGear()
            ? ExteriorSocketFunction.RunningGearMount : ExteriorSocketFunction.WeaponMount;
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
            BastionExteriorSocketBinding socketBinding,
            BastionExteriorAttachmentKind kind = BastionExteriorAttachmentKind.General)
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

            if (!Enum.IsDefined(typeof(BastionExteriorAttachmentKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));

            Id = id;
            Kind = kind;
            SocketBinding = socketBinding;
            MountingFaces = Array.AsReadOnly(faces.ToArray());
            ContactBounds = CopyBounds(contactBounds, nameof(contactBounds));
            FireObstructionBounds = CopyBounds(fireObstructionBounds, nameof(fireObstructionBounds));
            MountingZones = CopyBounds(mountingZones, nameof(mountingZones));
            if (kind.IsRunningGear())
                ValidateRunningGearGeometry(MountingFaces, SocketBinding?.Face,
                    ContactBounds, FireObstructionBounds, MountingZones);
        }

        // Shared by construction and the immutable Presentation snapshot.
        // The hull/drive compatibility checks are performed by Bastion at install.
        public static void ValidateTrackedRunningGearGeometry(IReadOnlyList<BastionHullFace> faces,
            BastionHullFace? socketFace, IReadOnlyList<BastionAttachmentLocalBounds> contacts,
            IReadOnlyList<BastionAttachmentLocalBounds> obstructions,
            IReadOnlyList<BastionAttachmentLocalBounds> zones) =>
            ValidateRunningGearGeometry(faces, socketFace, contacts, obstructions, zones);

        public static void ValidateRunningGearGeometry(IReadOnlyList<BastionHullFace> faces,
            BastionHullFace? socketFace, IReadOnlyList<BastionAttachmentLocalBounds> contacts,
            IReadOnlyList<BastionAttachmentLocalBounds> obstructions,
            IReadOnlyList<BastionAttachmentLocalBounds> zones)
        {
            if (faces == null || faces.Count == 0 || contacts == null || obstructions == null || zones == null)
                throw new ArgumentException("Running gear requires mounting and geometry.");

            int deck = faces[0].Cell.Deck;
            int minX = faces.Min(face => face.Cell.X);
            int maxX = faces.Max(face => face.Cell.X);
            if (!socketFace.HasValue || !faces.Contains(socketFace.Value) ||
                faces.Distinct().Count() != faces.Count ||
                faces.Any(face => face.Direction != GridDirection.Down || face.Cell.Deck != deck) ||
                maxX - (long)minX + 1 != faces.Count ||
                contacts.Count != 1 ||
                !zones.Any(zone => zone.Contains(contacts[0].MinX, contacts[0].MinDeck) &&
                    zone.Contains(contacts[0].MaxX, contacts[0].MaxDeck)) ||
                contacts.Concat(zones).Concat(obstructions).Any(bounds =>
                    !bounds.IsValid || bounds.MinX < minX || bounds.MaxX > (decimal)maxX + 1m ||
                    bounds.MaxDeck > deck))
                throw new ArgumentException("Running gear requires a drive socket and exterior under-hull geometry.");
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
