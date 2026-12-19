using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical passage glyphs, not physical mechanisms.
    /// Uses the existing sprite/material and normalized rectangles relative
    /// to the already positioned and scaled PassageView.
    /// </summary>
    internal sealed class PassageMarkerParts
    {
        private readonly SpriteRenderer _body;
        private readonly List<SpriteRenderer> _parts = new();
        private SpriteRenderer _playbackCar;

        public PassageMarkerParts(SpriteRenderer body)
        {
            _body = body;
        }

        public void Render(PassagePresentationState state, BastionGridLayout layout, Vector2 markerSize)
        {
            int used = 0;
            _body.enabled = true;

            bool aperture = state.Type == ModulePassageType.Door || state.Type == ModulePassageType.Hatch;
            if (aperture && _body.sprite != null)
            {
                bool verticalWall = state.IsHorizontal;
                switch (state.State)
                {
                    case ModulePassageState.Open:
                        // Mark both ends, but do not fill the space between them.
                        _body.enabled = false;
                        SetPart(used++, verticalWall, 0f, 0.18f, 1f, _body.color);
                        SetPart(used++, verticalWall, 0.82f, 1f, 1f, _body.color);
                        break;

                    case ModulePassageState.Closed:
                        // The solid, dimmed body represents the closed cover.
                        break;

                    case ModulePassageState.Locked:
                        SetPart(used++, verticalWall, 0.42f, 0.58f, 1f,
                            new Color(1f, 0.87f, 0.45f, 1f));
                        break;

                    case ModulePassageState.Blocked:
                        SetPart(used++, verticalWall, 0.24f, 0.38f, 1f,
                            new Color(1f, 0.86f, 0.82f, 1f));
                        SetPart(used++, verticalWall, 0.62f, 0.76f, 1f,
                            new Color(1f, 0.86f, 0.82f, 1f));
                        break;

                    case ModulePassageState.Destroyed:
                        // Uneven fragments are distinct from the intact open frame.
                        _body.enabled = false;
                        var fragmentColor = new Color(0.56f, 0.54f, 0.51f, 1f);
                        SetPart(used++, verticalWall, 0f, 0.12f, 1f, fragmentColor);
                        SetPart(used++, verticalWall, 0.38f, 0.46f, 0.55f, fragmentColor);
                        SetPart(used++, verticalWall, 0.76f, 1f, 0.72f, fragmentColor);
                        break;
                }
            }

            else if (state.IsVertical && _body.sprite != null)
            {
                used = RenderVerticalTransition(state, layout, markerSize);
            }

            // Keep the child renderers for future snapshots instead of
            // creating/destroying objects when a passage changes state.
            for (int i = used; i < _parts.Count; i++)
            {
                if (_parts[i] != null)
                    _parts[i].enabled = false;
            }
        }

        private int RenderVerticalTransition(PassagePresentationState state, BastionGridLayout layout, Vector2 markerSize)
        {
            // The marker is centered on the shared floor. Use the LOWER cell,
            // from its floor up to the boundary, independently of traversal direction.
            float widthFraction;
            switch (state.Type)
            {
                case ModulePassageType.Ladder:
                    widthFraction = 0.20f;
                    break;
                case ModulePassageType.Stairway:
                    widthFraction = BrigadeFloorPath.StairWidthFraction;
                    break;
                case ModulePassageType.Elevator:
                    widthFraction = 1f;
                    break;
                default:
                    return 0;
            }

            float width = layout.CellWidth * widthFraction;
            float height = layout.DeckHeight;
            float stroke = Mathf.Min(width * 0.12f, height * 0.045f);
            float left = -width * 0.5f;
            float bottom = -height;
            // Keep a full-width legacy shaft inside the actual lower cell even
            // if its configured opening is offset from the cell center.
            float shaftOffsetX = 0f;
            if (state.Type == ModulePassageType.Elevator && state.HasConfiguredOpening)
            {
                layout.GetBoundaryIntervalLocal(state.Boundary, state.StartOffset.Value,
                    state.EndOffset.Value, out Vector3 start, out Vector3 end);
                shaftOffsetX = layout.GetBoundaryCenterLocal(state.Boundary).x - (start.x + end.x) * 0.5f;
            }
            int used = 0;

            // In a non-open state retain the colored boundary marker as an
            // unavailable-transition indication, not a new physical wall.
            _body.enabled = state.State != ModulePassageState.Open;

            void AddRectangle(float x, float y, float w, float h, Color? color = null, int orderOffset = 1)
            {
                var centerFraction = new Vector2((x + shaftOffsetX) / markerSize.x, y / markerSize.y);
                var sizeFraction = new Vector2(w / markerSize.x, h / markerSize.y);
                SetRectangle(used++, centerFraction, sizeFraction, color ?? _body.color, orderOffset);
            }

            // A recess is a shallow background glyph, not a collider or an
            // additional ModulePassage. Rails and rungs sit above the groove,
            // but below the foreground shaft outline and playback platform.
            void AddRecessedLadder(float centerX, float grooveWidth, Color railColor)
            {
                float grooveStroke = Mathf.Min(grooveWidth * 0.12f, height * 0.035f);
                float midY = bottom + height * 0.5f;
                var grooveColor = new Color(0.10f, 0.13f, 0.17f, 0.76f);
                AddRectangle(centerX, midY, grooveWidth, height, grooveColor, -2);
                float railWidth = grooveWidth * 0.80f;
                float railOffset = (railWidth - grooveStroke) * 0.5f;
                AddRectangle(centerX - railOffset, midY, grooveStroke, height, railColor, -1);
                AddRectangle(centerX + railOffset, midY, grooveStroke, height, railColor, -1);
                const int rungCount = 5;
                for (int i = 1; i <= rungCount; i++)
                    AddRectangle(centerX, bottom + height * i / (rungCount + 1),
                        railWidth, grooveStroke, railColor, -1);
            }

            if (state.Type == ModulePassageType.Stairway)
            {
                // Canonical technical silhouette rising towards +X. It is
                // not a traversal direction, physical stair count or collision shape.
                const int stepCount = BrigadeFloorPath.StairStepCount;
                float run = width / stepCount;
                float rise = height / stepCount;
                for (int i = 0; i < stepCount; i++)
                {
                    AddRectangle(left + i * run + stroke * 0.5f, bottom + (i + 0.5f) * rise, stroke, rise);
                    AddRectangle(left + (i + 0.5f) * run, bottom + (i + 1f) * rise - stroke * 0.5f, run, stroke);
                }
            }
            else if (state.Type == ModulePassageType.Ladder)
            {
                // A real legacy ladder retains its centerline and reflects the
                // authoritative passage state, in a subdued background layer.
                Color railColor = _body.color;
                railColor.a *= 0.80f;
                AddRecessedLadder(0f, width, railColor);
            }
            else
            {
                // Keep the full cell-width shaft guides and platform clear.
                AddRectangle(left + stroke * 0.5f, bottom + height * 0.5f, stroke, height);
                AddRectangle(-left - stroke * 0.5f, bottom + height * 0.5f, stroke, height);
                AddRectangle(0f, bottom + stroke * 0.5f, width, stroke);
                AddRectangle(0f, -stroke * 0.5f, width, stroke);

                // Design preview for a future cargo shaft with emergency
                // ladders. Neutral color deliberately does NOT imply an open
                // route or follow the elevator's availability state.
                var previewColor = new Color(0.62f, 0.67f, 0.72f, 0.65f);
                float grooveWidth = width * 0.18f;
                float grooveOffset = width * 0.34f;
                AddRecessedLadder(-grooveOffset, grooveWidth, previewColor);
                AddRecessedLadder(grooveOffset, grooveWidth, previewColor);
            }

            return used;
        }

        private void SetPart(int index, bool verticalWall, float start, float end, float across, Color color)
        {
            float along = end - start;
            float offset = (start + end) * 0.5f - 0.5f;
            var centerFraction = verticalWall ? new Vector2(0f, offset) : new Vector2(offset, 0f);
            var sizeFraction = verticalWall ? new Vector2(across, along) : new Vector2(along, across);
            SetRectangle(index, centerFraction, sizeFraction, color);
        }

        public void ShowElevatorPlaybackCar(Vector2 centerFraction, Vector2 sizeFraction)
        {
            if (_playbackCar == null)
            {
                var child = new GameObject("ElevatorPlaybackPlatform");
                child.transform.SetParent(_body.transform, false);
                _playbackCar = child.AddComponent<SpriteRenderer>();
            }
            SetRectangle(_playbackCar, centerFraction, sizeFraction,
                new Color(0.82f, 0.69f, 1f, 1f));
            _playbackCar.sortingOrder = _body.sortingOrder + 2;
        }

        public void HideElevatorPlaybackCar()
        {
            if (_playbackCar != null)
                _playbackCar.enabled = false;
        }

        private void SetRectangle(int index, Vector2 centerFraction, Vector2 sizeFraction, Color color,
            int orderOffset = 1) =>
            SetRectangle(GetOrCreatePart(index), centerFraction, sizeFraction, color, orderOffset);

        private void SetRectangle(SpriteRenderer part, Vector2 centerFraction, Vector2 sizeFraction, Color color,
            int orderOffset = 1)
        {
            part.sprite = _body.sprite;
            part.sharedMaterial = _body.sharedMaterial;
            part.flipX = _body.flipX;
            part.flipY = _body.flipY;
            part.sortingLayerID = _body.sortingLayerID;
            part.sortingOrder = _body.sortingOrder + orderOffset;
            part.maskInteraction = _body.maskInteraction;
            part.color = color;

            // Work in the body's unscaled sprite space, including its pivot
            // and flip. The root's scale maps this directly to layout units.
            Bounds bounds = _body.sprite.bounds;
            Vector3 spriteCenter = bounds.center;
            if (_body.flipX)
                spriteCenter.x = -spriteCenter.x;
            if (_body.flipY)
                spriteCenter.y = -spriteCenter.y;

            var scale = new Vector3(sizeFraction.x, sizeFraction.y, 1f);
            var offsetFromCenter = new Vector3(bounds.size.x * centerFraction.x,
                bounds.size.y * centerFraction.y, 0f);

            part.transform.localRotation = Quaternion.identity;
            part.transform.localScale = scale;
            part.transform.localPosition = spriteCenter + offsetFromCenter - Vector3.Scale(spriteCenter, scale);
            part.enabled = true;
        }

        private SpriteRenderer GetOrCreatePart(int index)
        {
            if (index < _parts.Count && _parts[index] != null)
                return _parts[index];

            var child = new GameObject($"PassageStatePart_{index}");
            child.transform.SetParent(_body.transform, false);
            var part = child.AddComponent<SpriteRenderer>();
            if (index == _parts.Count)
                _parts.Add(part);
            else
                _parts[index] = part;
            return part;
        }
    }
}
