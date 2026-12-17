using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical overlay of captured exterior geometry. Each geometry channel
    /// is independent: a mounting face alone does not imply a contact region.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionExteriorAttachmentOutlineView : MonoBehaviour
    {
        public enum RegionKind
        {
            Contact,
            FireObstruction,
            MountingZone
        }

        private TechnicalBoundaryLines<(Guid Id, BastionHullFace Face)> _mounts;
        private TechnicalBoundaryLines<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)> _contacts;
        private TechnicalBoundaryLines<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)> _obstructions;
        private TechnicalBoundaryLines<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)> _zones;

        public int RenderedMountingFaceCount => _mounts?.Count ?? 0;
        public int RenderedContactRegionCount => _contacts?.Count ?? 0;
        public int RenderedObstructionRegionCount => _obstructions?.Count ?? 0;
        public int RenderedMountingZoneCount => _zones?.Count ?? 0;

        public bool TryGetMountingFaceRenderer(Guid attachmentId, BastionHullFace face, out LineRenderer renderer)
        {
            renderer = null;
            return _mounts != null && _mounts.TryGet((attachmentId, face), out renderer);
        }

        public bool TryGetRegionRenderer(Guid attachmentId, RegionKind kind, int index,
            BastionAttachmentLocalBounds bounds, out LineRenderer renderer)
        {
            var lines = kind switch
            {
                RegionKind.Contact => _contacts,
                RegionKind.FireObstruction => _obstructions,
                RegionKind.MountingZone => _zones,
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            renderer = null;
            return lines != null && lines.TryGet((attachmentId, index, bounds), out renderer);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));
            if (state.ExteriorAttachmentCount == 0)
            {
                Clear();
                return;
            }

            EnsureStores();

            var mounts = new List<(Guid Id, BastionHullFace Face)>();
            var contacts = new List<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)>();
            var obstructions = new List<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)>();
            var zones = new List<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)>();
            foreach (var attachment in state.ExteriorAttachments)
            {
                foreach (var face in attachment.MountingFaces)
                    mounts.Add((attachment.AttachmentId, face));
                AppendRegions(contacts, attachment.AttachmentId, attachment.ContactBounds);
                AppendRegions(obstructions, attachment.AttachmentId, attachment.FireObstructionBounds);
                AppendRegions(zones, attachment.AttachmentId, attachment.MountingZones);
            }

            _contacts.Render(contacts, layout);
            _obstructions.Render(obstructions, layout);
            _zones.Render(zones, layout);
            _mounts.Render(mounts, layout);
        }

        private static void AppendRegions(List<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)> keys,
            Guid id, IReadOnlyList<BastionAttachmentLocalBounds> bounds)
        {
            for (int i = 0; i < bounds.Count; i++)
                keys.Add((id, i, bounds[i]));
        }

        private void EnsureStores()
        {
            if (_mounts != null)
                return;

            // Above hull/partition overlays, below passage and route markers.
            // Narrower strokes preserve visibility when explicit channels coincide.
            _mounts = new TechnicalBoundaryLines<(Guid Id, BastionHullFace Face)>(
                transform, 0.08f, 13, new Color(1f, 0.92f, 0.56f), "Runtime Exterior Mounts",
                key => $"Mount_{key.Id:N}_{key.Face.Cell.X}_{key.Face.Cell.Deck}_{key.Face.Direction}",
                ProjectMount);
            _contacts = CreateRegionStore("Contact", 0.10f, 10, new Color(0.35f, 0.79f, 1f));
            _obstructions = CreateRegionStore("Obstruction", 0.055f, 11, new Color(1f, 0.56f, 0.24f));
            _zones = CreateRegionStore("MountingZone", 0.03f, 12, new Color(0.45f, 1f, 0.58f));
        }

        private TechnicalBoundaryLines<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)> CreateRegionStore(
            string name, float width, int sortingOrder, Color color)
        {
            return new TechnicalBoundaryLines<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)>(
                transform, width, sortingOrder, color, $"Runtime Exterior {name}",
                key => $"{name}_{key.Id:N}_{key.Index}", ProjectRegion, capVertices: 0, closedRectangle: true);
        }

        private static void ProjectMount((Guid Id, BastionHullFace Face) key, BastionGridLayout layout,
            out Vector3 start, out Vector3 end) =>
            layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(key.Face), out start, out end);

        private static void ProjectRegion((Guid Id, int Index, BastionAttachmentLocalBounds Bounds) key,
            BastionGridLayout layout, out Vector3 min, out Vector3 max) =>
            layout.GetAttachmentBoundsLocal(key.Bounds, out min, out max);

        public void Clear()
        {
            _mounts?.Clear();
            _contacts?.Clear();
            _obstructions?.Clear();
            _zones?.Clear();
        }

        private void OnDestroy()
        {
            _mounts?.Dispose();
            _contacts?.Dispose();
            _obstructions?.Dispose();
            _zones?.Dispose();
        }
    }
}
