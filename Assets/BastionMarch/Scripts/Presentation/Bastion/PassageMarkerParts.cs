using System.Collections.Generic;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical aperture-state marker, not a physical door mechanism.
    /// Uses the existing sprite/material and normalized subintervals of
    /// the already positioned and scaled PassageView.
    /// </summary>
    internal sealed class PassageMarkerParts
    {
        private readonly SpriteRenderer _body;
        private readonly List<SpriteRenderer> _parts = new();

        public PassageMarkerParts(SpriteRenderer body)
        {
            _body = body;
        }

        public void Render(PassagePresentationState state)
        {
            int used = 0;
            _body.enabled = true;

            // Other transition types keep their existing colored marker until
            // they get dedicated ladder, stairway and elevator representations.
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

            // Keep the child renderers for future snapshots instead of
            // creating/destroying objects when a door changes state.
            for (int i = used; i < _parts.Count; i++)
            {
                if (_parts[i] != null)
                    _parts[i].enabled = false;
            }
        }

        private void SetPart(int index, bool verticalWall, float start, float end, float across, Color color)
        {
            SpriteRenderer part = GetOrCreatePart(index);
            part.sprite = _body.sprite;
            part.sharedMaterial = _body.sharedMaterial;
            part.flipX = _body.flipX;
            part.flipY = _body.flipY;
            part.sortingLayerID = _body.sortingLayerID;
            part.sortingOrder = _body.sortingOrder + 1;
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

            float along = end - start;
            float offset = (start + end) * 0.5f - 0.5f;
            Vector3 scale = verticalWall
                ? new Vector3(across, along, 1f)
                : new Vector3(along, across, 1f);
            Vector3 offsetFromCenter = verticalWall
                ? new Vector3(0f, bounds.size.y * offset, 0f)
                : new Vector3(bounds.size.x * offset, 0f, 0f);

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
