using System.Collections.Generic;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    // Geometry-only technical track cutaway, using the existing module sprite.
    // The equipment stays within the module, has no independent hit collider,
    // and does not provide power, movement, or an extra armor layer.
    internal sealed class TrackedChassisMarkerParts
    {
        private readonly SpriteRenderer _body;
        private readonly Dictionary<string, SpriteRenderer> _parts = new();

        public TrackedChassisMarkerParts(SpriteRenderer body)
        {
            _body = body;
        }

        public void Render(int cells, Color tint)
        {
            Hide();
            if (_body.sprite == null || cells <= 0)
                return;

            var belt = Color.Lerp(new Color(0.055f, 0.065f, 0.075f, 1f), tint, 0.15f);
            var steel = Color.Lerp(new Color(0.38f, 0.42f, 0.45f, 1f), tint, 0.4f);
            var wheel = Color.Lerp(new Color(0.22f, 0.25f, 0.28f, 1f), tint, 0.35f);
            var hub = Color.Lerp(steel, Color.white, 0.22f);

            // Chamfered belt silhouette and inset road wheel channel.
            Rectangle("Belt", 0f, -0.02f, 0.92f, 0.58f, belt, 1);
            Rectangle("BeltUpperLower", 0f, -0.02f, 0.82f, 0.76f, belt, 1);
            Rectangle("InnerFrame", 0f, -0.02f, 0.86f, 0.48f, steel, 2);
            Rectangle("WheelChannel", 0f, -0.02f, 0.82f, 0.40f, belt, 3);

            int treadCount = cells * 5;
            for (int i = 0; i < treadCount; i++)
            {
                float x = -0.405f + 0.81f * (i + 0.5f) / treadCount;
                float width = 0.64f / treadCount;
                Rectangle($"TreadUpper{i}", x, 0.32f, width, 0.08f, steel, 2);
                Rectangle($"TreadLower{i}", x, -0.36f, width, 0.08f, steel, 2);
            }

            // Wheels have the same physical aspect as the module height,
            // not the stretched aspect of its 4x1 fallback sprite.
            var bounds = _body.sprite.bounds;
            float widthWorld = bounds.size.x * Mathf.Abs(_body.transform.localScale.x);
            float heightWorld = bounds.size.y * Mathf.Abs(_body.transform.localScale.y);
            int wheelCount = cells * 2;
            float spacing = 0.77f / wheelCount;
            float diameterY = 0.37f;
            float diameterX = Mathf.Min(spacing * 0.94f, diameterY * heightWorld / Mathf.Max(widthWorld, 0.001f));
            for (int i = 0; i < wheelCount; i++)
            {
                float x = -0.385f + spacing * (i + 0.5f);
                string name = $"Wheel{i}";
                // Three overlapping rectangles form a technical octagonal wheel.
                Rectangle(name + "_Vertical", x, -0.02f, diameterX * 0.54f, diameterY, wheel, 4);
                Rectangle(name + "_Horizontal", x, -0.02f, diameterX, diameterY * 0.54f, wheel, 4);
                Rectangle(name + "_Center", x, -0.02f, diameterX * 0.82f, diameterY * 0.82f, wheel, 4);
                Rectangle(name + "_Hub", x, -0.02f, diameterX * 0.30f, diameterY * 0.30f, hub, 5);
            }
        }

        public void Hide()
        {
            foreach (var part in _parts.Values)
                if (part != null)
                    part.enabled = false;
        }

        private void Rectangle(string name, float x, float y, float width, float height, Color color, int order)
        {
            string key = "TrackedChassis_" + name;
            if (!_parts.TryGetValue(key, out var part) || part == null)
            {
                var child = new GameObject(key);
                child.transform.SetParent(_body.transform, false);
                part = child.AddComponent<SpriteRenderer>();
                _parts[key] = part;
            }

            part.sprite = _body.sprite;
            part.sharedMaterial = _body.sharedMaterial;
            part.flipX = _body.flipX;
            part.flipY = _body.flipY;
            part.sortingLayerID = _body.sortingLayerID;
            part.sortingOrder = _body.sortingOrder + order;
            part.maskInteraction = _body.maskInteraction;
            part.color = color;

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
