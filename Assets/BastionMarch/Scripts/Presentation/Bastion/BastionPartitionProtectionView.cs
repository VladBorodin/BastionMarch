using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Diagnostic layers on internal partitions. Offsets and damage glyphs are
    /// visual conventions, not physical thickness, impact geometry or a path.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionPartitionProtectionView : MonoBehaviour
    {
        public enum Channel
        {
            BaseArmor,
            Reinforcement,
            Breach,
            PassageCover,
            Isolation
        }

        // Positive normal points right on a wall and up on a floor.
        private const float BaseOffset = 0.06f;
        private const float ReinforcementOffset = -0.12f;
        private const float CoverOffset = 0.12f;
        private const float IsolationOffset = 0.22f;
        private static readonly Color BaseColor = new(0.65f, 0.77f, 0.86f);
        private static readonly Color ReinforcementColor = new(0.78f, 0.88f, 1f);
        private static readonly Color DamagedColor = new(1f, 0.70f, 0.24f);
        private static readonly Color DestroyedColor = new(0.73f, 0.40f, 0.37f);
        private static readonly Color BreachColor = new(1f, 0.27f, 0.22f);
        private static readonly Color CoverColor = new(0.74f, 0.69f, 0.92f);
        private static readonly Color OpenColor = new(0.33f, 0.80f, 0.95f);
        private static readonly Color UnknownColor = new(0.73f, 0.68f, 0.65f);
        private static readonly Color IsolatedColor = new(0.27f, 0.92f, 0.64f);
        private static readonly Color NotIsolatedColor = new(0.91f, 0.45f, 0.63f);

        private readonly struct SegmentKey : IEquatable<SegmentKey>
        {
            public readonly GridBoundarySegment Boundary;
            public readonly Channel Kind;
            public readonly decimal Start;
            public readonly decimal End;
            public readonly Guid PassageId;
            public readonly int Piece;

            public SegmentKey(GridBoundarySegment boundary, Channel kind, decimal start, decimal end,
                Guid passageId, int piece)
            {
                Boundary = boundary;
                Kind = kind;
                Start = start;
                End = end;
                PassageId = passageId;
                Piece = piece;
            }

            public bool Equals(SegmentKey other) => Boundary == other.Boundary && Kind == other.Kind &&
                Start == other.Start && End == other.End && PassageId == other.PassageId && Piece == other.Piece;
            public override bool Equals(object obj) => obj is SegmentKey other && Equals(other);
            public override int GetHashCode() => (Boundary, Kind, Start, End, PassageId, Piece).GetHashCode();
        }

        private readonly struct GlyphInterval
        {
            public readonly GridBoundarySegment Boundary;
            public readonly decimal Start;
            public readonly decimal End;
            public readonly Guid PassageId;
            public readonly Vector3 A;
            public readonly Vector3 B;
            public readonly Vector3 Normal;
            public readonly float Scale;

            public GlyphInterval(GridBoundarySegment boundary, decimal start, decimal end, Guid passageId,
                BastionGridLayout layout)
            {
                Boundary = boundary;
                Start = start;
                End = end;
                PassageId = passageId;
                layout.GetBoundaryIntervalLocal(boundary, start, end, out var a, out var b);
                A = a;
                B = b;
                Normal = boundary.IsHorizontalPassage ? Vector3.right : Vector3.up;
                Scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
            }

            public Vector3 Point(float fraction, float offset) =>
                Vector3.Lerp(A, B, fraction) + Normal * (Scale * offset);

            public float BoundedHalf(float maxFraction, float length) =>
                Mathf.Min(maxFraction, Scale * length / (B - A).magnitude);
        }

        private readonly struct GlyphLine
        {
            public readonly Vector3 Start;
            public readonly Vector3 End;
            public readonly Color Color;
            public readonly float Width;

            public GlyphLine(Vector3 start, Vector3 end, Color color, float width)
            {
                Start = start;
                End = end;
                Color = color;
                Width = width;
            }
        }

        private readonly Dictionary<SegmentKey, GlyphLine> _glyphs = new();
        private TechnicalBoundaryLines<SegmentKey> _lines;

        public int RenderedSegmentCount => _lines?.Count ?? 0;

        internal static bool HasRenderableData(BastionPresentationState state) =>
            state.HasPartitionProtectionSnapshot &&
            (state.PartitionProtection.Any(item => item.BaseLayer != null || item.Reinforcement != null ||
                item.DeclaredIsolation != BattleInteriorIsolationState.Unknown) ||
             state.Passages.Any(item => item.HasConfiguredOpening));

        public bool TryGetSegmentRenderer(GridBoundarySegment boundary, Channel channel, decimal start, decimal end,
            int piece, out LineRenderer line, Guid passageId = default)
        {
            line = null;
            return _lines != null && _lines.TryGet(new SegmentKey(boundary, channel, start, end, passageId, piece), out line);
        }

        public void Render(BastionPresentationState state, BastionGridLayout layout) =>
            Render(state, layout, true);

        public void Render(BastionPresentationState state, BastionGridLayout layout,
            bool showDiagnostics)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (layout == null)
                throw new ArgumentNullException(nameof(layout));

            _glyphs.Clear();
            if (state.HasPartitionProtectionSnapshot)
            {
                var passagesByBoundary = state.Passages.ToLookup(item => item.Boundary);
                foreach (var protection in state.PartitionProtection)
                {
                    var passages = passagesByBoundary[protection.Boundary];
                    var solid = PartitionBoundaryIntervals.Solid(passages).ToArray();
                    foreach (var interval in solid)
                        AddArmor(protection, new GlyphInterval(protection.Boundary, interval.Start, interval.End,
                            Guid.Empty, layout));

                    // Complete snapshots validate the unique passage association.
                    var passage = passages.SingleOrDefault();
                    if (passage != null && passage.HasConfiguredOpening)
                        AddCover(passage, new GlyphInterval(protection.Boundary, passage.StartOffset.Value,
                            passage.EndOffset.Value, passage.PassageId, layout));

                    // One isolation marker per explicit rule, never per solid piece.
                    // A fully occupied aperture still has an isolation rule.
                    if (protection.DeclaredIsolation != BattleInteriorIsolationState.Unknown)
                    {
                        var anchor = solid.Length == 0 ? (Start: 0m, End: 1m)
                            : solid.OrderByDescending(item => item.End - item.Start).First();
                        AddIsolation(protection, new GlyphInterval(protection.Boundary, anchor.Start, anchor.End,
                            Guid.Empty, layout));
                    }
                }
            }

            // The ordinary view retains actual openings/covers and breach
            // cues. Detailed armor layers and isolation glyphs are opt-in.
            var visibleKeys = _glyphs.Keys.Where(key => showDiagnostics ||
                key.Kind == Channel.PassageCover || key.Kind == Channel.Breach).ToArray();
            if (visibleKeys.Length == 0)
            {
                _lines?.Clear();
                return;
            }

            _lines ??= new TechnicalBoundaryLines<SegmentKey>(transform, 0.09f, 9, Color.white,
                "Runtime Partition Protection Material", NameFor, Project, capVertices: 0);
            _lines.Render(visibleKeys, layout);
            foreach (var pair in _glyphs)
            {
                if (!_lines.TryGet(pair.Key, out var line))
                    continue;
                line.widthMultiplier = pair.Value.Width;
                line.startColor = line.endColor = pair.Value.Color;
            }
        }

        private void AddArmor(PartitionProtectionPresentationState protection, GlyphInterval interval)
        {
            AddLayer(interval, Channel.BaseArmor, protection.BaseLayer, BaseOffset, BaseColor);
            AddLayer(interval, Channel.Reinforcement, protection.Reinforcement, ReinforcementOffset, ReinforcementColor);
            if (!protection.IsBreached)
                return;

            float half = interval.BoundedHalf(0.16f, 0.12f);
            AddLine(interval, Channel.Breach, 0, 0.5f - half, 0.5f + half,
                -0.09f, 0.09f, BreachColor, 0.045f);
            AddLine(interval, Channel.Breach, 1, 0.5f - half, 0.5f + half,
                0.09f, -0.09f, BreachColor, 0.045f);
        }

        private void AddLayer(GlyphInterval interval, Channel channel, ArmorLayerPresentationState layer,
            float offset, Color intactColor)
        {
            if (layer == null)
                return;
            if (layer.IsDestroyed)
            {
                AddBroken(interval, channel, offset, DestroyedColor);
                return;
            }

            Color color = layer.IsIntact ? intactColor : DamagedColor;
            AddLine(interval, channel, 0, 0f, 1f, offset, offset, color, 0.045f);
            if (!layer.IsIntact)
                AddTick(interval, channel, 1, offset, color);
        }

        private void AddCover(PassagePresentationState passage, GlyphInterval interval)
        {
            const Channel channel = Channel.PassageCover;
            // Do not infer a cover or new opening for legacy vertical transitions.
            if (!passage.HasConfiguredCover)
            {
                AddLine(interval, channel, 0, 0.38f, 0.62f, CoverOffset, CoverOffset, UnknownColor, 0.035f);
                return;
            }

            Color color = passage.Cover.IsIntact ? CoverColor : DamagedColor;
            switch (passage.State)
            {
                case ModulePassageState.Closed:
                case ModulePassageState.Locked:
                    AddLayer(interval, channel, passage.Cover, CoverOffset, CoverColor);
                    break;
                case ModulePassageState.Open:
                    // Retracted-cover indicator, not an animation or inferred pose.
                    AddLine(interval, channel, 0, 0.5f, 0.5f, CoverOffset, CoverOffset + 0.09f,
                        passage.Cover.IsIntact ? OpenColor : DamagedColor, 0.04f);
                    break;
                case ModulePassageState.Destroyed:
                    AddBroken(interval, channel, CoverOffset, BreachColor);
                    break;
                default:
                    AddLine(interval, channel, 0, 0.38f, 0.62f, CoverOffset, CoverOffset,
                        passage.Cover.IsIntact ? UnknownColor : color, 0.035f);
                    break;
            }
        }

        private void AddIsolation(PartitionProtectionPresentationState protection, GlyphInterval interval)
        {
            Color color = protection.EffectiveIsolation switch
            {
                BattleInteriorIsolationState.Isolated => IsolatedColor,
                BattleInteriorIsolationState.NotIsolated => NotIsolatedColor,
                _ => DamagedColor
            };
            float half = interval.BoundedHalf(0.18f, 0.13f);
            AddLine(interval, Channel.Isolation, 0, 0.5f - half, 0.5f + half,
                IsolationOffset, IsolationOffset, color, 0.045f);
        }

        private void AddBroken(GlyphInterval interval, Channel channel, float offset, Color color)
        {
            AddLine(interval, channel, 0, 0f, 0.2f, offset, offset, color, 0.045f);
            AddLine(interval, channel, 1, 0.8f, 1f, offset, offset, color, 0.045f);
        }

        private void AddTick(GlyphInterval interval, Channel channel, int piece, float offset, Color color) =>
            AddLine(interval, channel, piece, 0.5f, 0.5f, offset - 0.045f, offset + 0.045f, color, 0.035f);

        private void AddLine(GlyphInterval interval, Channel channel, int piece, float from, float to,
            float startOffset, float endOffset, Color color, float width)
        {
            var key = new SegmentKey(interval.Boundary, channel, interval.Start, interval.End, interval.PassageId, piece);
            _glyphs.Add(key, new GlyphLine(interval.Point(from, startOffset), interval.Point(to, endOffset),
                color, width * interval.Scale));
        }

        private void Project(SegmentKey key, BastionGridLayout layout, out Vector3 start, out Vector3 end)
        {
            var glyph = _glyphs[key];
            start = glyph.Start;
            end = glyph.End;
        }

        private static string NameFor(SegmentKey key) => FormattableString.Invariant(
            $"PartitionProtection_{key.Boundary.CellA.X}_{key.Boundary.CellA.Deck}_{key.Boundary.CellB.X}_{key.Boundary.CellB.Deck}_{key.Kind}_{key.Start:G29}_{key.End:G29}_{key.PassageId:N}_{key.Piece}");

        public void Clear()
        {
            _lines?.Clear();
            _glyphs.Clear();
        }

        private void OnDestroy() => _lines?.Dispose();
    }
}
