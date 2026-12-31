using UnityEngine;
using UnityEngine.InputSystem;

namespace BastionMarch.Presentation
{
    /// <summary>Device motion in screen space. Each view retains its own world projection and bounds.</summary>
    public static class GameCameraInput
    {
        public static float Wheel
        {
            get
            {
                // Older Windows devices report 120 units per detent. The Input
                // System may also supply normalized or fractional trackpad steps.
                float scroll = GameInput.Scroll;
                float steps = Mathf.Abs(scroll) >= 10f ? scroll / 120f : scroll;
                return steps * GamePreferences.ZoomSpeed;
            }
        }

        public static Vector2 KeyboardPan =>
            Drag(-KeyboardDirection * (Screen.height * .76f * Time.unscaledDeltaTime));

        internal static Vector2 KeyboardDirection
        {
            get
            {
                Vector2 direction = default;
                if (GameInput.Held(GameCommand.CameraLeft)) direction.x--;
                if (GameInput.Held(GameCommand.CameraRight)) direction.x++;
                if (GameInput.Held(GameCommand.CameraDown)) direction.y--;
                if (GameInput.Held(GameCommand.CameraUp)) direction.y++;
                return direction.normalized;
            }
        }

        public static Vector2 Drag(Vector2 delta) => delta * GamePreferences.PanSpeed;

        internal static float ZoomMultiplier(float wheel, float step = 1.17f) =>
            Mathf.Pow(step, Mathf.Clamp(wheel, -4f, 4f));
    }

    // Optical magnification within a moving camera frame. Pan cannot see past the
    // limits of that frame, including when a scout or a duel view is tracking.
    internal struct TrackingMagnifier
    {
        private Vector2 _offset, _previous;
        private float _zoom;
        private bool _drag;

        internal void Frame(Camera camera, Vector3 center, float size)
        {
            camera.orthographicSize = size / Mathf.Max(1f, _zoom);
            float margin = size - camera.orthographicSize;
            _offset.x = Mathf.Clamp(_offset.x, -margin * camera.aspect, margin * camera.aspect);
            _offset.y = Mathf.Clamp(_offset.y, -margin, margin);
            camera.transform.position = center + (Vector3)_offset;
        }

        internal bool Navigate(Camera camera, bool overUi)
        {
            var mouse = Mouse.current;
            if (GameInput.Blocked || mouse == null || overUi)
            {
                _drag = false;
                return false;
            }
            Vector2 point = mouse.position.ReadValue();
            if (GameInput.Pressed(GameCommand.Pan))
            {
                _drag = true;
                _previous = point;
            }
            if (!GameInput.Held(GameCommand.Pan)) _drag = false;
            float units = 2 * camera.orthographicSize / Mathf.Max(1, camera.pixelHeight);
            if (_drag)
            {
                _offset -= GameCameraInput.Drag(point - _previous) * units;
                _previous = point;
                return true;
            }
            float wheel = GameCameraInput.Wheel;
            if (Mathf.Abs(wheel) < .001f) return false;
            float previous = Mathf.Max(1f, _zoom);
            _zoom = Mathf.Clamp(previous * GameCameraInput.ZoomMultiplier(wheel), 1, 7);
            _offset += (point - camera.pixelRect.center) * (units * (1f - previous / _zoom));
            return true;
        }
    }
}
