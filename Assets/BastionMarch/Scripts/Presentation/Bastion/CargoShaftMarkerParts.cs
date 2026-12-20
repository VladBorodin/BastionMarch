using System.Collections.Generic;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Technical cutaway of a single multi-deck CargoShaft module.
    /// No passage, collider, cabin state or traversal is created here.
    /// </summary>
    internal sealed class CargoShaftMarkerParts
    {
        private readonly SpriteRenderer _body;
        private readonly Dictionary<string, SpriteRenderer> _parts = new();

        public CargoShaftMarkerParts(SpriteRenderer body)
        {
            _body = body;
        }

        public void Render(int decks, Color tint)
        {
            Hide();
            if (decks < 2 || _body.sprite == null)
                return;

            // Both recesses/rails run the complete module height, including
            // the part behind the cabin. No repeated per-deck shaft sprites.
            var recess = new Color(0.035f, 0.045f, 0.06f, 1f);
            var steel = Color.Lerp(new Color(0.39f, 0.45f, 0.50f, 1f), tint, 0.18f);
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -0.32f : 0.32f;
                string prefix = $"CargoShaft_Ladder{side}_";
                Rectangle(prefix + "Recess", x, 0f, 0.23f, 1f, recess, 1);
                Rectangle(prefix + "LeftRail", x - 0.075f, 0f, 0.025f, 1f, steel, 2);
                Rectangle(prefix + "RightRail", x + 0.075f, 0f, 0.025f, 1f, steel, 2);
                int rungCount = decks * 6;
                for (int i = 0; i < rungCount; i++)
                    Rectangle(prefix + $"Rung{i}", x, (i + 0.5f) / rungCount - 0.5f,
                        0.15f, 0.12f / rungCount, steel, 2);
            }

            // One opaque foreground cabin, parked on the bottom deck for
            // the technical stand. It spans both ladder recesses, so the
            // covered portions are hidden by draw order, not deleted.
            float cabinHeight = 0.82f / decks;
            float cabinBottom = -0.5f + 0.025f / decks;
            var cabin = Color.Lerp(tint, new Color(0.28f, 0.35f, 0.42f, 1f), 0.5f);
            cabin.a = 1f;
            Rectangle("CargoShaft_Cabin", 0f, cabinBottom + cabinHeight * 0.5f,
                0.96f, cabinHeight, cabin, 3);

            var trim = Color.Lerp(cabin, Color.white, 0.28f);
            float trimHeight = 0.055f / decks;
            Rectangle("CargoShaft_CabinSill", 0f, cabinBottom + trimHeight * 0.5f,
                0.96f, trimHeight, trim, 4);
            Rectangle("CargoShaft_CabinHeader", 0f, cabinBottom + cabinHeight - trimHeight * 0.5f,
                0.96f, trimHeight, trim, 4);
        }

        public void Hide()
        {
            foreach (var part in _parts.Values)
                if (part != null)
                    part.enabled = false;
        }

        private void Rectangle(string name, float x, float y, float width, float height, Color color, int order)
        {
            if (!_parts.TryGetValue(name, out var part) || part == null)
            {
                var child = new GameObject(name);
                child.transform.SetParent(_body.transform, false);
                part = child.AddComponent<SpriteRenderer>();
                _parts[name] = part;
            }

            part.sprite = _body.sprite;
            part.sharedMaterial = _body.sharedMaterial;
            part.flipX = _body.flipX;
            part.flipY = _body.flipY;
            part.sortingLayerID = _body.sortingLayerID;
            part.sortingOrder = _body.sortingOrder + order;
            part.maskInteraction = _body.maskInteraction;
            part.color = color;

            // Account for the fallback sprite's size, pivot, and flips.
            Bounds bounds = _body.sprite.bounds;
            Vector3 center = bounds.center;
            if (_body.flipX)
                center.x = -center.x;
            if (_body.flipY)
                center.y = -center.y;
            var scale = new Vector3(width, height, 1f);
            part.transform.localScale = scale;
            part.transform.localRotation = Quaternion.identity;
            part.transform.localPosition = center + new Vector3(bounds.size.x * x, bounds.size.y * y, 0f)
                - Vector3.Scale(center, scale);
            part.enabled = true;
        }
    }
}
