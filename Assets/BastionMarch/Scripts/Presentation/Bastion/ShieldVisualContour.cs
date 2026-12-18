using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Display geometry in layout-local units. The simulation owns the original
    /// boundaries, contacts and charge. Only the rendered contour bows out.
    /// </summary>
    internal sealed class ShieldVisualContour
    {
        private const int RingSteps = 192;
        private const int ArcSteps = 32;
        private const float Exponent = 2.6f;
        private static readonly Vector3[] UnitRing = BuildUnitRing();
        private readonly float[] _distance;

        public Vector3[] Points { get; }
        public bool Closed { get; }
        public Vector3 Normal { get; }
        private float Length => _distance[_distance.Length - 1];

        // Four visual sectors follow the original bottom/right/top/left order.
        public float SectorStart(int index) => _distance[index * (Closed ? RingSteps / 4 : ArcSteps)];

        private ShieldVisualContour(Vector3[] points, bool closed, Vector3 normal)
        {
            Points = points;
            Closed = closed;
            Normal = normal;
            _distance = new float[points.Length + (closed ? 1 : 0)];
            for (int i = 1; i < _distance.Length; i++)
                _distance[i] = _distance[i - 1] + Vector3.Distance(points[i - 1], points[i % points.Length]);
        }

        public static Dictionary<Guid, ShieldVisualContour> Build(BastionPresentationState state, BastionGridLayout layout)
        {
            var result = new Dictionary<Guid, ShieldVisualContour>();
            if (state.ShieldCount == 0)
                return result;

            float scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
            var equipment = new List<Bounds>();
            foreach (var attachment in state.ExteriorAttachments)
            {
                Include(attachment.ContactBounds);
                Include(attachment.FireObstructionBounds);
                Include(attachment.MountingZones);
            }

            void Include(IReadOnlyList<BastionAttachmentLocalBounds> regions)
            {
                foreach (var region in regions)
                {
                    layout.GetAttachmentBoundsLocal(region, out var min, out var max);
                    var box = new Bounds();
                    box.SetMinMax(min, max);
                    equipment.Add(box);
                }
            }

            // Build all local arcs before fitting the global field. Their order
            // in the snapshot must not affect the outer envelope.
            foreach (var shield in state.Shields)
            {
                if (shield.Mode == ShieldCoverageMode.Local &&
                    shield.GeometryStatus == BattleShieldGeometryStatus.Captured && shield.Boundaries.Count == 1)
                    result.Add(shield.ModuleId, LocalArc(shield, layout, equipment, scale));
            }

            foreach (var arc in result.Values)
            {
                var bounds = new Bounds(arc.Points[0], Vector3.zero);
                foreach (var point in arc.Points)
                    bounds.Encapsulate(point);
                bounds.Expand(0.22f * scale); // Include endpoint ticks.
                equipment.Add(bounds);
            }

            foreach (var shield in state.Shields)
            {
                if (shield.Mode == ShieldCoverageMode.Global &&
                    shield.GeometryStatus == BattleShieldGeometryStatus.Captured && shield.Boundaries.Count == 4)
                    result.Add(shield.ModuleId, GlobalRing(shield, layout, equipment, scale));
            }
            return result;
        }

        private static ShieldVisualContour LocalArc(ShieldPresentationState shield, BastionGridLayout layout,
            List<Bounds> equipment, float scale)
        {
            var edge = shield.Boundaries[0];
            var a = layout.GetBoundaryPointLocal(edge.StartX, edge.StartDeck);
            var b = layout.GetBoundaryPointLocal(edge.EndX, edge.EndDeck);
            Vector3 normal = shield.Direction switch
            {
                GridDirection.Up => Vector3.up,
                GridDirection.Down => Vector3.down,
                GridDirection.Left => Vector3.left,
                GridDirection.Right => Vector3.right,
                _ => throw new ArgumentException("Local shield requires a direction.", nameof(shield))
            };

            // Preserve the projected three-cell span. Only lift along the
            // outward normal, and only for equipment overlapping that span.
            bool horizontal = edge.StartDeck == edge.EndDeck;
            float lift = 0f;
            foreach (var box in equipment)
            {
                if (horizontal ? box.max.x < a.x || box.min.x > b.x : box.max.y < a.y || box.min.y > b.y)
                    continue;
                float reach = Vector3.Dot(box.center - a, normal) +
                    (horizontal ? box.extents.y : box.extents.x);
                lift = Mathf.Max(lift, reach + 0.30f * scale);
            }

            var points = new Vector3[ArcSteps + 1];
            for (int i = 0; i <= ArcSteps; i++)
            {
                float t = (float)i / ArcSteps;
                points[i] = Vector3.Lerp(a, b, t) + normal * (lift + 4f * t * (1f - t) * 0.26f * scale);
            }
            return new ShieldVisualContour(points, false, normal);
        }

        private static ShieldVisualContour GlobalRing(ShieldPresentationState shield, BastionGridLayout layout,
            List<Bounds> equipment, float scale)
        {
            var first = shield.Boundaries[0];
            var frame = new Bounds(layout.GetBoundaryPointLocal(first.StartX, first.StartDeck), Vector3.zero);
            foreach (var edge in shield.Boundaries)
            {
                frame.Encapsulate(layout.GetBoundaryPointLocal(edge.StartX, edge.StartDeck));
                frame.Encapsulate(layout.GetBoundaryPointLocal(edge.EndX, edge.EndDeck));
            }

            var envelope = frame;
            foreach (var box in equipment)
                envelope.Encapsulate(box);
            var center = envelope.center;
            var axes = new Vector3(1f, 1f, 0f);
            var padding = axes * (0.20f * scale);
            // Give the short axis proportionally more space to avoid long
            // empty tips on wide bastions. The corner fit below sets the size.
            var half = envelope.extents;
            var radii = half + axes * (0.4f * Mathf.Min(half.x, half.y));

            // Fit each padded rectangle, including its corners. Using just the
            // four axis extrema would let a tall off-centre attachment pierce
            // the curved side. Empty corners of the union need no extra space.
            float growth = RequiredScale(frame);
            foreach (var box in equipment)
                growth = Mathf.Max(growth, RequiredScale(box));

            float RequiredScale(Bounds box)
            {
                var delta = box.center - center;
                var extent = box.extents + padding;
                return Radius((Mathf.Abs(delta.x) + extent.x) / radii.x,
                    (Mathf.Abs(delta.y) + extent.y) / radii.y);
            }

            // Small allowance for the chords between sampled points.
            var size = radii * (growth * 1.002f);
            var points = new Vector3[RingSteps];
            for (int i = 0; i < points.Length; i++)
                points[i] = center + Vector3.Scale(UnitRing[i], size);
            return new ShieldVisualContour(points, true, Vector3.zero);
        }

        // A slightly fuller ellipse keeps the ends rounded on wide bastions.
        private static float Radius(float x, float y) =>
            Mathf.Pow(Mathf.Pow(Mathf.Abs(x), Exponent) + Mathf.Pow(Mathf.Abs(y), Exponent), 1f / Exponent);

        private static Vector3[] BuildUnitRing()
        {
            var points = new Vector3[RingSteps];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = Mathf.PI * (2f * i / RingSteps - 0.75f);
                float x = Mathf.Cos(angle);
                float y = Mathf.Sin(angle);
                points[i] = new Vector3(x, y, 0f) / Radius(x, y);
            }
            return points;
        }

        // Split by distance along the curve. Preserve all interior vertices so
        // dashes follow the rim even at the tightly curved ends of a long hull.
        public Vector3[] Slice(float from, float to)
        {
            float start = Mathf.Clamp(from, 0f, Length);
            float end = Mathf.Clamp(to, start, Length);
            int i = Array.BinarySearch(_distance, start);
            int j = Array.BinarySearch(_distance, end);
            int first = i < 0 ? ~i : i + 1;
            int stop = j < 0 ? ~j : j;
            var points = new Vector3[Math.Max(0, stop - first) + 2];
            points[0] = PointAt(start, i);
            for (int k = first; k < stop; k++)
                points[k - first + 1] = Points[k];
            points[points.Length - 1] = PointAt(end, j);
            return points;
        }

        private Vector3 PointAt(float distance, int index)
        {
            if (index >= 0)
                return Points[index % Points.Length];
            int upper = ~index;
            float t = Mathf.InverseLerp(_distance[upper - 1], _distance[upper], distance);
            return Vector3.Lerp(Points[upper - 1], Points[upper % Points.Length], t);
        }
    }
}
