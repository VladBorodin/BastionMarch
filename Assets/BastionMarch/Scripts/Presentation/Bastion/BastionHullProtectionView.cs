using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Diagnostic protection glyphs on the outside of recorded hull faces.
    /// Offsets, strokes and broken glyphs are not physical armor thickness,
    /// localized impact positions, colliders or traversal assessment.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionHullProtectionView : MonoBehaviour
    {
        public enum Channel
        {
            BaseArmor,
            AdditionalArmor,
            Breach,
            EmergencySeal,
            OpeningCover
        }

        private const float BaseOffset = 0.09f;
        private const float PlateOffset = 0.22f;
        private const float BreachOffset = 0.15f;
        private const float SealOffset = 0.32f;
        private static readonly Color BaseColor = new(0.65f, 0.77f, 0.86f);
        private static readonly Color PlateColor = new(0.78f, 0.88f, 1f);
        private static readonly Color DamagedColor = new(1f, 0.70f, 0.24f);
        private static readonly Color DestroyedColor = new(0.73f, 0.40f, 0.37f);
        private static readonly Color BreachColor = new(1f, 0.27f, 0.22f);
        private static readonly Color SealColor = new(0.27f, 0.92f, 0.64f);
        private static readonly Color FailedSealColor = new(0.32f, 0.59f, 0.49f);
        private static readonly Color CoverColor = new(0.74f, 0.69f, 0.92f);
        private static readonly Color OpeningColor = new(0.33f, 0.80f, 0.95f);
        private static readonly Color UnresolvedColor = new(0.73f, 0.68f, 0.65f);

        private readonly struct SegmentKey : IEquatable<SegmentKey>
        {
            public readonly BastionHullFace Face;
            public readonly Channel Kind;
            public readonly decimal Start;
            public readonly decimal End;
            public readonly Guid OpeningId;
            public readonly int Piece;

            public SegmentKey(BastionHullFace face, Channel kind, decimal start, decimal end, Guid openingId, int piece)
            {
                Face = face;
                Kind = kind;
                Start = start;
                End = end;
                OpeningId = openingId;
                Piece = piece;
            }

            public bool Equals(SegmentKey other) => Face == other.Face && Kind == other.Kind &&
                Start == other.Start && End == other.End && OpeningId == other.OpeningId && Piece == other.Piece;
            public override bool Equals(object obj) => obj is SegmentKey other && Equals(other);
            public override int GetHashCode() => (Face, Kind, Start, End, OpeningId, Piece).GetHashCode();
        }

        private readonly struct GlyphInterval
        {
            public readonly BastionHullFace Face;
            public readonly decimal Start;
            public readonly decimal End;
            public readonly Guid OpeningId;
            public readonly Vector3 A;
            public readonly Vector3 B;
            public readonly Vector3 Normal;
            public readonly float Scale;

            public GlyphInterval(BastionHullFace face, decimal start, decimal end, Guid openingId, BastionGridLayout layout)
            {
                Face = face;
                Start = start;
                End = end;
                OpeningId = openingId;
                layout.GetBoundarySegmentLocal(BastionLocalBoundarySegment.FromFace(face), out var a, out var b);
                A = Vector3.Lerp(a, b, (float)start);
                B = Vector3.Lerp(a, b, (float)end);
                Scale = Mathf.Min(layout.CellWidth, layout.DeckHeight);
                Normal = face.Direction switch
                {
                    GridDirection.Left => Vector3.left,
                    GridDirection.Right => Vector3.right,
                    GridDirection.Down => Vector3.down,
                    GridDirection.Up => Vector3.up,
                    _ => throw new ArgumentOutOfRangeException(nameof(face))
                };
            }

            public Vector3 Point(float fraction, float normalOffset) =>
                Vector3.Lerp(A, B, fraction) + Normal * (Scale * normalOffset);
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

        public bool TryGetSegmentRenderer(BastionHullFace face, Channel channel, decimal start, decimal end,
            int piece, out LineRenderer line, Guid openingId = default)
        {
            line = null;
            return _lines != null && _lines.TryGet(new SegmentKey(face, channel, start, end, openingId, piece), out line);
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
            if (state.HasHullProtectionSnapshot)
            {
                foreach (var face in state.HullFaceProtection)
                {
                    // Draw only the complement of installed aperture intervals.
                    // An opening never becomes armor merely because it has a cover.
                    decimal cursor = 0m;
                    foreach (var opening in face.Openings.OrderBy(item => item.StartOffset))
                    {
                        if (cursor < opening.StartOffset)
                            AddArmorInterval(face, cursor, opening.StartOffset, layout);
                        cursor = Math.Max(cursor, opening.EndOffset);
                        AddOpening(opening, layout);
                    }
                    if (cursor < 1m)
                        AddArmorInterval(face, cursor, 1m, layout);
                }
            }

            // The ordinary view retains actual openings/covers and breach
            // cues. Detailed armor layers and isolation glyphs are opt-in.
            var visibleKeys = _glyphs.Keys.Where(key => showDiagnostics ||
                key.Kind == Channel.OpeningCover || key.Kind == Channel.Breach ||
                key.Kind == Channel.EmergencySeal).ToArray();
            if (visibleKeys.Length == 0)
            {
                _lines?.Clear();
                return;
            }

            _lines ??= new TechnicalBoundaryLines<SegmentKey>(
                transform, 0.1f, 9, Color.white, "Runtime Hull Protection Material",
                NameFor, Project, capVertices: 0);
            _lines.Render(visibleKeys, layout);
            foreach (var pair in _glyphs)
            {
                if (!_lines.TryGet(pair.Key, out var line))
                    continue;
                line.widthMultiplier = pair.Value.Width;
                line.startColor = line.endColor = pair.Value.Color;
            }
        }

        private void AddArmorInterval(HullFaceProtectionPresentationState face, decimal start, decimal end,
            BastionGridLayout layout)
        {
            var interval = new GlyphInterval(face.Face, start, end, Guid.Empty, layout);
            AddLayer(interval, Channel.BaseArmor, face.BaseLayer, BaseOffset, BaseColor);
            AddLayer(interval, Channel.AdditionalArmor, face.AdditionalLayer, PlateOffset, PlateColor);

            // The domain reports a stack breach; a destroyed base behind a
            // surviving plate does not get this glyph.
            if (face.IsBreached)
            {
                float half = Mathf.Min(0.16f, interval.Scale * 0.12f / (interval.B - interval.A).magnitude);
                AddLine(interval, Channel.Breach, 0, 0.5f - half, 0.5f + half,
                    BreachOffset - 0.09f, BreachOffset + 0.09f, BreachColor, 0.045f);
                AddLine(interval, Channel.Breach, 1, 0.5f - half, 0.5f + half,
                    BreachOffset + 0.09f, BreachOffset - 0.09f, BreachColor, 0.045f);
            }

            if (face.EmergencySeal == null)
                return;
            if (face.EmergencySeal.IsDestroyed)
                AddBroken(interval, Channel.EmergencySeal, 0, SealOffset, FailedSealColor);
            else if (face.IsEmergencySealed)
            {
                AddLine(interval, Channel.EmergencySeal, 0, 0f, 1f, SealOffset, SealOffset, SealColor, 0.05f);
                if (face.EmergencySeal.CurrentIntegrity < face.EmergencySeal.MaximumIntegrity)
                    AddTick(interval, Channel.EmergencySeal, 1, SealOffset, SealColor);
            }
        }

        private void AddLayer(GlyphInterval interval, Channel channel, ArmorLayerPresentationState layer,
            float offset, Color intactColor)
        {
            if (layer == null)
                return;
            if (layer.IsDestroyed)
            {
                AddBroken(interval, channel, 0, offset, DestroyedColor);
                return;
            }

            Color color = layer.IsIntact ? intactColor : DamagedColor;
            AddLine(interval, channel, 0, 0f, 1f, offset, offset, color, 0.05f);
            if (!layer.IsIntact)
                AddTick(interval, channel, 1, offset, color);
        }

        private void AddOpening(ExteriorOpeningPresentationState opening, BastionGridLayout layout)
        {
            var interval = new GlyphInterval(opening.Face, opening.StartOffset, opening.EndOffset, opening.OpeningId, layout);
            const Channel channel = Channel.OpeningCover;
            Color color = opening.ProtectionStatus switch
            {
                BastionExteriorOpeningProtectionStatus.Closed => opening.Cover.IsIntact ? CoverColor : DamagedColor,
                BastionExteriorOpeningProtectionStatus.Open => OpeningColor,
                BastionExteriorOpeningProtectionStatus.Uncovered => OpeningColor,
                BastionExteriorOpeningProtectionStatus.Destroyed => BreachColor,
                _ => UnresolvedColor
            };

            // All installed apertures have endpoint glyphs. Style and extra
            // pieces distinguish recorded cover state, not actual door geometry.
            AddLine(interval, channel, 0, 0f, 0f, 0.03f, 0.15f, color, 0.035f);
            AddLine(interval, channel, 1, 1f, 1f, 0.03f, 0.15f, color, 0.035f);
            switch (opening.ProtectionStatus)
            {
                case BastionExteriorOpeningProtectionStatus.Closed:
                    AddLine(interval, channel, 2, 0f, 1f, BaseOffset, BaseOffset, color, 0.05f);
                    if (!opening.Cover.IsIntact)
                        AddTick(interval, channel, 3, BaseOffset, color);
                    break;
                case BastionExteriorOpeningProtectionStatus.Open:
                    // Detached tick = retracted cover; no inferred pocket or pose.
                    AddLine(interval, channel, 2, 0.5f, 0.5f, 0.17f, 0.26f, color, 0.035f);
                    break;
                case BastionExteriorOpeningProtectionStatus.Uncovered:
                    break;
                case BastionExteriorOpeningProtectionStatus.Destroyed:
                    AddBroken(interval, channel, 2, BaseOffset, color);
                    break;
                default:
                    AddLine(interval, channel, 2, 0.38f, 0.62f, BaseOffset, BaseOffset, color, 0.035f);
                    break;
            }
        }

        private void AddBroken(GlyphInterval interval, Channel channel, int piece, float offset, Color color)
        {
            AddLine(interval, channel, piece, 0f, 0.2f, offset, offset, color, 0.045f);
            AddLine(interval, channel, piece + 1, 0.8f, 1f, offset, offset, color, 0.045f);
        }

        private void AddTick(GlyphInterval interval, Channel channel, int piece, float offset, Color color) =>
            AddLine(interval, channel, piece, 0.5f, 0.5f, offset - 0.065f, offset + 0.065f, color, 0.04f);

        private void AddLine(GlyphInterval interval, Channel channel, int piece, float from, float to,
            float startOffset, float endOffset, Color color, float width)
        {
            var key = new SegmentKey(interval.Face, channel, interval.Start, interval.End, interval.OpeningId, piece);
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
            $"Protection_{key.Face.Cell.X}_{key.Face.Cell.Deck}_{key.Face.Direction}_{key.Kind}_{key.Start:G29}_{key.End:G29}_{key.OpeningId:N}_{key.Piece}");

        public void Clear()
        {
            _lines?.Clear();
            _glyphs.Clear();
        }

        private void OnDestroy() => _lines?.Dispose();
    }
}
