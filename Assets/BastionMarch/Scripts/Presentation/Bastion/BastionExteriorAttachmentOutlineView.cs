using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;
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
        private TechnicalBoundaryLines<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)> _runningGear;

        public int RenderedMountingFaceCount => _mounts?.Count ?? 0;
        public int RenderedContactRegionCount => _contacts?.Count ?? 0;
        public int RenderedObstructionRegionCount => _obstructions?.Count ?? 0;
        public int RenderedMountingZoneCount => _zones?.Count ?? 0;
        public int RenderedRunningGearLineCount => _runningGear?.Count ?? 0;

        public bool TryGetRunningGearRenderer(Guid attachmentId, int part,
            BastionAttachmentLocalBounds bounds, out LineRenderer renderer)
        {
            renderer = null;
            return _runningGear != null && _runningGear.TryGet((attachmentId, part, bounds), out renderer);
        }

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
            RenderRunningGear(state, layout);
        }

        private void RenderRunningGear(BastionPresentationState state, BastionGridLayout layout)
        {
            var keys = new List<(Guid Id, int Index, BastionAttachmentLocalBounds Bounds)>();
            foreach (var attachment in state.ExteriorAttachments)
            {
                bool isTrack = attachment.Kind == BastionExteriorAttachmentKind.TrackedRunningGear;
                // Keep the rectangular diagnostic geometry projected, but dim
                // it behind the actual rounded track shape. Reset styles for
                // ordinary attachments as well when a snapshot is replaced.
                var muted = new Color(0.30f, 0.38f, 0.45f, 0.25f);
                for (int i = 0; i < attachment.ContactBounds.Count; i++)
                    if (_contacts.TryGet((attachment.AttachmentId, i, attachment.ContactBounds[i]), out var contact))
                        contact.startColor = contact.endColor = isTrack ? muted : new Color(0.35f, 0.79f, 1f);
                for (int i = 0; i < attachment.MountingZones.Count; i++)
                    if (_zones.TryGet((attachment.AttachmentId, i, attachment.MountingZones[i]), out var zone))
                        zone.startColor = zone.endColor = isTrack ? muted : new Color(0.45f, 1f, 0.58f);

                if (!isTrack)
                    continue;
                var bounds = attachment.ContactBounds[0];
                int wheels = WheelCount(bounds);
                for (int part = 0; part <= wheels; part++)
                    keys.Add((attachment.AttachmentId, part, bounds));
            }

            _runningGear.Render(keys, layout);
            foreach (var attachment in state.ExteriorAttachments)
            {
                if (attachment.Kind != BastionExteriorAttachmentKind.TrackedRunningGear)
                    continue;
                var bounds = attachment.ContactBounds[0];
                var tint = new Color(0.67f, 0.73f, 0.77f, 1f);
                if (state.TryGetModule(attachment.SocketModuleId.Value, out var drive))
                    tint = drive.TechnicalState switch
                    {
                        ModuleTechnicalState.Damaged => new Color(0.76f, 0.60f, 0.31f),
                        ModuleTechnicalState.Critical => new Color(0.82f, 0.29f, 0.22f),
                        ModuleTechnicalState.Destroyed => new Color(0.36f, 0.25f, 0.25f),
                        _ => tint
                    };
                layout.GetAttachmentBoundsLocal(bounds, out var min, out var max);
                int wheels = WheelCount(bounds);
                for (int part = 0; part <= wheels; part++)
                {
                    if (!_runningGear.TryGet((attachment.AttachmentId, part, bounds), out var line))
                        continue;
                    SetTrackPath(line, layout, min, max, part, wheels);
                    line.startColor = line.endColor = tint;
                }
            }
        }

        private static int WheelCount(BastionAttachmentLocalBounds bounds) =>
            Mathf.Clamp(Mathf.RoundToInt((float)(bounds.MaxX - bounds.MinX) * 2f), 2, 16);

        private static void SetTrackPath(LineRenderer line, BastionGridLayout layout,
            Vector3 min, Vector3 max, int part, int wheelCount)
        {
            float radius = Mathf.Min((max.y - min.y) * 0.44f, (max.x - min.x) * 0.24f);
            float centerY = (min.y + max.y) * 0.5f;
            float leftX = min.x + radius;
            float rightX = max.x - radius;
            const int segments = 16;
            var points = new List<Vector3>(part == 0 ? 2 * (segments + 1) : segments);
            void Add(float x, float y) => points.Add(line.transform.InverseTransformPoint(
                layout.transform.TransformPoint(new Vector3(x, y, min.z))));

            if (part == 0)
            {
                // A single continuous belt below the hull, not a row of cells.
                for (int side = 0; side < 2; side++)
                    for (int i = 0; i <= segments; i++)
                    {
                        float angle = (-0.5f + side + i / (float)segments) * Mathf.PI;
                        Add((side == 0 ? rightX : leftX) + radius * Mathf.Cos(angle),
                            centerY + radius * Mathf.Sin(angle));
                    }
            }
            else
            {
                float spacing = (rightX - leftX) / (wheelCount - 1);
                float centerX = leftX + (part - 1) * spacing;
                float wheelRadius = Mathf.Min(radius * (part == 1 || part == wheelCount ? 0.76f : 0.60f),
                    spacing * 0.44f);
                for (int i = 0; i < segments; i++)
                {
                    float angle = 2f * Mathf.PI * i / segments;
                    Add(centerX + wheelRadius * Mathf.Cos(angle), centerY + wheelRadius * Mathf.Sin(angle));
                }
            }

            line.positionCount = points.Count;
            line.SetPositions(points.ToArray());
            line.loop = true;
            line.widthMultiplier = Mathf.Min(layout.CellWidth, layout.DeckHeight) * (part == 0 ? 0.075f : 0.035f);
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
            _runningGear = CreateRegionStore("RunningGear", 0.075f, 12, Color.white);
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
            _runningGear?.Clear();
        }

        private void OnDestroy()
        {
            _mounts?.Dispose();
            _contacts?.Dispose();
            _obstructions?.Dispose();
            _zones?.Dispose();
            _runningGear?.Dispose();
        }
    }
}
