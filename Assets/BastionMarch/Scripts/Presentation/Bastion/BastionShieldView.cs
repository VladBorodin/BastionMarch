using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Diagnostic shield contours and per-module gauges. Drawing a configured
    /// boundary never authorizes interception. No phase clock, power or Physics.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionShieldView : MonoBehaviour
    {
        public enum Channel
        {
            FieldBoundary,
            LocalEndpoint,
            ChargeTrack,
            ChargeFill,
            ActivationThreshold,
            SetupRemaining,
            FieldRim
        }

        private const int GlobalSortingOrder = 10;
        private const int LocalSortingOrder = 11;
        private const int GaugeSortingOrder = 25;
        private static readonly Color UnconfiguredColor = new(0.65f, 0.67f, 0.73f);
        private static readonly Color SetupColor = new(1f, 0.72f, 0.22f);
        private static readonly Color ChargingColor = new(0.69f, 0.57f, 1f);
        private static readonly Color ReadyColor = new(0.32f, 0.83f, 1f);
        private static readonly Color ActiveColor = new(0.27f, 0.92f, 0.64f);

        private readonly struct GlyphLine
        {
            public readonly Vector3 Start;
            public readonly Vector3 End;
            public readonly Color Color;
            public readonly float Width;
            public readonly int SortingOrder;
            public readonly Vector3[] Path;
            public readonly bool Closed;

            public GlyphLine(Vector3 start, Vector3 end, Color color, float width, int sortingOrder,
                Vector3[] path = null, bool closed = false)
            {
                Start = start;
                End = end;
                Color = color;
                Width = width;
                SortingOrder = sortingOrder;
                Path = path;
                Closed = closed;
            }
        }

        // Stable key per module, visual sector and diagnostic piece.
        private readonly Dictionary<(Guid ModuleId, Channel Kind, int Boundary, int Piece), GlyphLine> _glyphs = new();
        private TechnicalBoundaryLines<(Guid ModuleId, Channel Kind, int Boundary, int Piece)> _lines;

        public int RenderedShieldCount { get; private set; }
        public int RenderedSegmentCount => _lines?.Count ?? 0;

        public bool TryGetLine(Guid moduleId, Channel channel, int boundaryIndex, int piece, out LineRenderer line)
        {
            line = null;
            return _lines != null && _lines.TryGet((moduleId, channel, boundaryIndex, piece), out line);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));

            _glyphs.Clear();
            RenderedShieldCount = 0;
            if (state.HasShieldSnapshot)
            {
                var modules = state.Modules.ToDictionary(module => module.ModuleId);
                var contours = ShieldVisualContour.Build(state, layout);
                foreach (var shield in state.Shields)
                {
                    Color color = StatusColor(shield);
                    AddGauge(shield, modules[shield.ModuleId], layout, color);
                    if (contours.TryGetValue(shield.ModuleId, out var contour))
                        AddContour(shield, contour, layout, color);
                    RenderedShieldCount++;
                }
            }

            if (_glyphs.Count == 0)
            {
                _lines?.Clear();
                return;
            }

            _lines ??= new TechnicalBoundaryLines<(Guid ModuleId, Channel Kind, int Boundary, int Piece)>(
                transform, 0.06f, GlobalSortingOrder, Color.white, "Runtime Bastion Shield Material",
                key => $"Shield_{key.ModuleId:N}_{key.Kind}_{key.Boundary}_{key.Piece}", Project, capVertices: 0);
            _lines.Render(_glyphs.Keys.ToArray(), layout);
            foreach (var pair in _glyphs)
            {
                if (!_lines.TryGet(pair.Key, out var line))
                    continue;
                line.startColor = line.endColor = pair.Value.Color;
                line.widthMultiplier = pair.Value.Width;
                line.sortingOrder = pair.Value.SortingOrder;

                // TechnicalBoundaryLines owns lifetime and projects straight
                // gauges/ticks. Curves also need their intermediate vertices.
                var path = pair.Value.Path;
                line.loop = pair.Value.Closed;
                line.positionCount = path?.Length ?? 2;
                if (path == null)
                    continue;
                var projection = line.transform.worldToLocalMatrix * layout.transform.localToWorldMatrix;
                for (int i = 0; i < path.Length; i++)
                    line.SetPosition(i, projection.MultiplyPoint3x4(path[i]));
            }
        }

        private static Color StatusColor(ShieldPresentationState shield)
        {
            if (shield.IsFieldActive == true)
                return ActiveColor;
            return shield.Stage switch
            {
                ShieldSetupStage.SettingUp => SetupColor,
                ShieldSetupStage.Charging => ChargingColor,
                ShieldSetupStage.Ready => ReadyColor,
                _ => UnconfiguredColor
            };
        }

        private void AddContour(ShieldPresentationState shield, ShieldVisualContour contour,
            BastionGridLayout layout, Color color)
        {
            float scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
            bool local = !contour.Closed;
            float width = scale * (local ? 0.075f : 0.045f);
            int order = local ? LocalSortingOrder : GlobalSortingOrder;

            void Stroke(Channel kind, int sector, int piece, Vector3[] path, Color tint,
                float thickness, int layer, bool closed = false)
            {
                _glyphs.Add((shield.ModuleId, kind, sector, piece),
                    new GlyphLine(path[0], path[path.Length - 1], tint, thickness, layer, path, closed));
            }

            // A faint rim connects the dashes without filling the interior.
            var rim = color;
            rim.a = 0.12f;
            Stroke(Channel.FieldRim, -1, 0, contour.Points, rim, 0.13f * scale, order - 1, contour.Closed);
            float duty = shield.Stage switch
            {
                ShieldSetupStage.SettingUp => 0.45f,
                ShieldSetupStage.Charging => 0.24f,
                ShieldSetupStage.Ready => 0.70f,
                _ => 0.35f
            };
            for (int index = 0; index < shield.Boundaries.Count; index++)
            {
                float start = contour.SectorStart(index);
                float end = contour.SectorStart(index + 1);
                // Only confirmed activity gets a continuous, full-strength line.
                if (shield.IsFieldActive == true)
                {
                    Stroke(Channel.FieldBoundary, index, 0, contour.Slice(start, end), color, width, order);
                    continue;
                }

                // Leave half a gap at either end of each closed sector. Open
                // arcs keep the first and last dashes flush with the ticks.
                float length = end - start;
                int count = local ? 6 : Mathf.Clamp(Mathf.RoundToInt(length / (scale * 0.56f)), 2, 96);
                float period = length / (local ? count - 1 + duty : count);
                float offset = local ? 0f : (1f - duty) * 0.5f;
                for (int piece = 0; piece < count; piece++)
                {
                    float from = start + (piece + offset) * period;
                    float to = local && piece == count - 1 ? end : from + duty * period;
                    Stroke(Channel.FieldBoundary, index, piece, contour.Slice(from, to), color, width, order);
                }
            }

            if (local)
            {
                var a = contour.Points[0];
                var b = contour.Points[contour.Points.Length - 1];
                var tick = contour.Normal * (scale * 0.105f);
                Add(shield.ModuleId, Channel.LocalEndpoint, 0, 0, a - tick, a + tick, color, width, order);
                Add(shield.ModuleId, Channel.LocalEndpoint, 0, 1, b - tick, b + tick, color, width, order);
            }
        }

        private void AddGauge(ShieldPresentationState shield, ModulePresentationState module,
            BastionGridLayout layout, Color color)
        {
            // One gauge per module, not per boundary. Position near its upper
            // edge, away from the central crew/route markers.
            decimal x = module.Position.X + module.Size.Width / 2m;
            decimal deck = module.Position.Deck + module.Size.Height - 0.20m;
            var a = layout.GetBoundaryPointLocal(x - 0.34m, deck);
            var b = layout.GetBoundaryPointLocal(x + 0.34m, deck);
            float scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
            Color track = Color.Lerp(color, new Color(0.13f, 0.16f, 0.20f), 0.66f);
            Add(shield.ModuleId, Channel.ChargeTrack, -1, 0, a, b, track, scale * 0.075f, GaugeSortingOrder);
            if (shield.CurrentCharge > 0L)
            {
                float fraction = (float)((decimal)shield.CurrentCharge / shield.MaximumCharge);
                Add(shield.ModuleId, Channel.ChargeFill, -1, 0, a, Vector3.Lerp(a, b, fraction),
                    color, scale * 0.075f, GaugeSortingOrder + 1);
            }

            var threshold = Vector3.Lerp(a, b, (float)((decimal)shield.ActivationCharge / shield.MaximumCharge));
            var tick = Vector3.up * scale * 0.065f;
            Add(shield.ModuleId, Channel.ActivationThreshold, -1, 0, threshold - tick, threshold + tick,
                new Color(0.88f, 0.89f, 0.92f), scale * 0.025f, GaugeSortingOrder + 2);

            if (shield.Stage == ShieldSetupStage.SettingUp && shield.SetupPhasesRemaining > 0)
            {
                var offset = Vector3.down * layout.DeckHeight * 0.14f;
                float fraction = (float)shield.SetupPhasesRemaining / shield.SetupActionPhases;
                Add(shield.ModuleId, Channel.SetupRemaining, -1, 0, a + offset,
                    Vector3.Lerp(a, b, fraction) + offset, SetupColor, scale * 0.04f, GaugeSortingOrder);
            }
        }

        private void Add(Guid moduleId, Channel channel, int boundary, int piece,
            Vector3 a, Vector3 b, Color color, float width, int order) =>
            _glyphs.Add((moduleId, channel, boundary, piece), new GlyphLine(a, b, color, width, order));

        private void Project((Guid ModuleId, Channel Kind, int Boundary, int Piece) key,
            BastionGridLayout layout, out Vector3 start, out Vector3 end)
        {
            var glyph = _glyphs[key];
            start = glyph.Start;
            end = glyph.End;
        }

        public void Clear()
        {
            _lines?.Clear();
            _glyphs.Clear();
            RenderedShieldCount = 0;
        }

        private void OnDestroy() => _lines?.Dispose();
    }
}
