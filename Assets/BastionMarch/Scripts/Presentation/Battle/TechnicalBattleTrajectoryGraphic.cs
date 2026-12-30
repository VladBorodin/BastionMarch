using System;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>One non-interactive mesh per orthographic pane. Clipping is for
    /// drawing only. The supplied forecast and observed phase are never changed.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TechnicalBattleTrajectoryGraphic : MaskableGraphic
    {
        private TechnicalBattleTrajectoryPrediction _prediction;
        private TechnicalBattleDeliveryFrame _frame;
        private BattleBounds _bounds;
        private bool _overview;
        private TechnicalBattleContactEffects _effects;
        private float _pulseProgress = 1f;

        internal void ShowContactEffects(TechnicalBattleContactEffects effects)
        {
            _effects = effects;
            if (_pulseProgress == effects.Progress)
                return;
            _pulseProgress = effects.Progress;
            SetVerticesDirty();
        }

        // A step can lie entirely between the cameras. Give that same step a
        // compact, independent frame based only on disclosed coordinates.
        internal void ShowOverview(TechnicalBattleDeliveryFrame frame, BattleBounds own, BattleBounds observed)
        {
            decimal left = Math.Min(own.Min.X, observed.Min.X), right = Math.Max(own.Max.X, observed.Max.X);
            decimal floor = Math.Min(own.Min.Y, observed.Min.Y), top = Math.Max(own.Max.Y, observed.Max.Y);
            void Include(BattlePosition p)
            {
                left = Math.Min(left, p.X);
                right = Math.Max(right, p.X);
                floor = Math.Min(floor, p.Y);
                top = Math.Max(top, p.Y);
            }
            foreach (var trace in frame.Traces)
            {
                Include(trace.Start);
                if (trace.End.HasValue) Include(trace.End.Value);
            }
            _overview = true;
            _bounds = new BattleBounds(new BattlePosition(left, floor), new BattlePosition(right, top));
            _frame = frame;
            SetVerticesDirty();
        }

        internal void Show(Camera camera, BattleSceneCoordinateProjection projection,
            TechnicalBattleTrajectoryPrediction prediction, TechnicalBattleDeliveryFrame frame)
        {
            var pane = (RectTransform)transform.parent;
            var center = (Vector2)camera.transform.position;
            var half = new Vector2(camera.aspect, 1f) * camera.orthographicSize;
            if (!projection.TrySceneToBattle(center - half, out var min) ||
                !projection.TrySceneToBattle(center + half, out var max) || min.X >= max.X || min.Y >= max.Y)
            {
                pane.gameObject.SetActive(false);
                return;
            }

            var viewport = camera.rect;
            if (pane.anchorMin != viewport.min) pane.anchorMin = viewport.min;
            if (pane.anchorMax != viewport.max) pane.anchorMax = viewport.max;
            if (!pane.gameObject.activeSelf) pane.gameObject.SetActive(true);
            if (ReferenceEquals(_prediction, prediction) && ReferenceEquals(_frame, frame) &&
                min == _bounds.Min && max == _bounds.Max)
                return;
            _prediction = prediction;
            _frame = frame;
            _bounds = new BattleBounds(min, max);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_prediction != null)
                foreach (var span in _prediction.Spans)
                    if (Clip(span.Start, span.End, out var start, out var end))
                        Forecast(mesh, start, end, span.Kind);

            if (_frame == null)
                return;
            foreach (var trace in _frame.Traces)
            {
                bool beam = trace.Mode == WeaponDeliveryMode.InstantBeam;
                Color ink = beam ? new Color(1f, 0.53f, 0.82f) : new Color(0.42f, 0.91f, 1f);
                if (trace.End.HasValue)
                {
                    if (Clip(trace.Start, trace.End.Value, out var a, out var b))
                    {
                        Stroke(mesh, a, b, beam ? 5f : 3f, ink);
                        if (beam) Stroke(mesh, a, b, 1.5f, Color.white);
                    }
                    if (_bounds.Contains(trace.End.Value))
                    {
                        var point = Project(trace.End.Value);
                        if (trace.Status == TechnicalBattleDeliveryStatus.InFlight)
                        {
                            var direction = (point - Project(trace.Start)).normalized;
                            var side = new Vector2(-direction.y, direction.x) * 5f;
                            Stroke(mesh, point - direction * 8f + side, point, 3f, ink);
                            Stroke(mesh, point - direction * 8f - side, point, 3f, ink);
                        }
                        else if (trace.Status != TechnicalBattleDeliveryStatus.Completed)
                        {
                            Stroke(mesh, point + Vector2.left * 9f, point + Vector2.right * 9f, 3f, ink);
                            Stroke(mesh, point + Vector2.down * 9f, point + Vector2.up * 9f, 3f, ink);
                        }
                    }
                }
            }
            foreach (var contact in _frame.Contacts)
            {
                if (!_bounds.Contains(contact.Point))
                    continue;
                var p = Project(contact.Point);
                var x = Vector2.right * 6f;
                var y = Vector2.up * 6f;
                Stroke(mesh, p - x - y, p + x - y, 2f, Color.white);
                Stroke(mesh, p + x - y, p + x + y, 2f, Color.white);
                Stroke(mesh, p + x + y, p - x + y, 2f, Color.white);
                Stroke(mesh, p - x + y, p - x - y, 2f, Color.white);
            }

            if (_effects == null || !ReferenceEquals(_effects.Active, _frame.Contacts))
                return;
            foreach (var contact in _effects.Active)
                if (_bounds.Contains(contact.Point))
                    Pulse(mesh, Project(contact.Point), contact.Id, _pulseProgress);
        }

        private static void Pulse(VertexHelper mesh, Vector2 center, TechnicalBattleContactId id, float t)
        {
            // Offset spokes for coincident rounds without moving the contact.
            float angle = id.Delivery.IndividualIndex * 0.52f + id.Occurrence * 0.29f;
            float radius = 9f + 20f * t;
            var amber = new Color(1f, 0.79f, 0.28f, 1f - t * t);
            for (int i = 0; i < 6; i++)
            {
                float a = angle + i * (Mathf.PI / 3f);
                var direction = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Stroke(mesh, center + radius * direction, center + (radius + 9f - 6f * t) * direction, 2f, amber);
            }
        }

        // Clip BEFORE spacing marks. A distant aim or an extreme zoom must never
        // allocate a string of dashes for the entire off-screen battlefield.
        private bool Clip(BattlePosition start, BattlePosition end, out Vector2 a, out Vector2 b)
        {
            a = b = default;
            // Screen clipping needs relative precision for fractions as small as
            // viewport width / decimal.MaxValue. Never round them to fixed scale.
            double entry = 0d, exit = 1d;
            bool ClipAxis(double from, double to, double min, double max)
            {
                if (from == to)
                    return from >= min && from <= max;
                double first = (min - from) / (to - from);
                double last = (max - from) / (to - from);
                entry = Math.Max(entry, Math.Min(first, last));
                exit = Math.Min(exit, Math.Max(first, last));
                return entry < exit;
            }
            if (!ClipAxis((double)start.X, (double)end.X, (double)_bounds.Min.X, (double)_bounds.Max.X) ||
                !ClipAxis((double)start.Y, (double)end.Y, (double)_bounds.Min.Y, (double)_bounds.Max.Y))
                return false;

            a = Project(start, end, entry);
            b = Project(start, end, exit);
            return true;
        }

        private Vector2 Project(BattlePosition point) => Project(point, point, 0d);

        private Vector2 Project(BattlePosition a, BattlePosition b, double fraction)
        {
            var rect = rectTransform.rect;
            float Unit(decimal start, decimal end, decimal min, decimal max)
            {
                double offset = ((double)start - (double)min) * (1d - fraction) +
                    ((double)end - (double)min) * fraction;
                return Mathf.Clamp01((float)(offset / ((double)max - (double)min)));
            }
            var size = new Vector2(rect.width, rect.height);
            if (_overview)
            {
                var span = new Vector2((float)((double)_bounds.Max.X - (double)_bounds.Min.X),
                    (float)((double)_bounds.Max.Y - (double)_bounds.Min.Y));
                size = span * Mathf.Max(0f, Mathf.Min((rect.width - 20f) / span.x, (rect.height - 20f) / span.y));
            }
            return rect.center + new Vector2(size.x * (Unit(a.X, b.X, _bounds.Min.X, _bounds.Max.X) - 0.5f),
                size.y * (Unit(a.Y, b.Y, _bounds.Min.Y, _bounds.Max.Y) - 0.5f));
        }

        private static void Forecast(VertexHelper mesh, Vector2 start, Vector2 end, TechnicalBattleForecastKind kind)
        {
            var length = (end - start).magnitude;
            if (length <= 0f)
                return;
            var direction = (end - start) / length;
            // Dots, long dashes, pairs and crosses remain distinct without color.
            float stride = kind == TechnicalBattleForecastKind.Unknown ? 9f : 20f;
            int count = Mathf.Clamp(Mathf.CeilToInt(length / stride), 1, 512);
            float step = length / count;
            for (int i = 0; i < count; i++)
            {
                var p = start + direction * (step * (i + 0.5f));
                var d = direction * (step * 0.34f);
                switch (kind)
                {
                    case TechnicalBattleForecastKind.WithinLimits:
                        Stroke(mesh, p - d, p + d, 2.5f, new Color(0.38f, 1f, 0.62f));
                        break;
                    case TechnicalBattleForecastKind.PossibleProtection:
                        var amber = new Color(1f, 0.74f, 0.22f);
                        Stroke(mesh, p - d, p - d * 0.24f, 3f, amber);
                        Stroke(mesh, p + d * 0.24f, p + d, 3f, amber);
                        break;
                    case TechnicalBattleForecastKind.Blocked:
                        Cross(mesh, p, 4f, new Color(1f, 0.36f, 0.32f));
                        break;
                    default:
                        Stroke(mesh, p - d * 0.45f, p + d * 0.45f, 3f, new Color(0.77f, 0.8f, 0.85f));
                        break;
                }
            }
        }

        private static void Cross(VertexHelper mesh, Vector2 p, float radius, Color ink)
        {
            var up = new Vector2(radius, radius);
            var down = new Vector2(radius, -radius);
            Stroke(mesh, p - up, p + up, 2f, ink);
            Stroke(mesh, p - down, p + down, 2f, ink);
        }

        private static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color ink)
        {
            int index = mesh.currentVertCount;
            if (index >= 64000 || a == b)
                return;
            var d = (b - a).normalized;
            var n = new Vector2(-d.y, d.x) * (0.5f * width);
            mesh.AddVert(a - n, ink, Vector2.zero);
            mesh.AddVert(a + n, ink, Vector2.zero);
            mesh.AddVert(b + n, ink, Vector2.zero);
            mesh.AddVert(b - n, ink, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
