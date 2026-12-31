using System;
using UnityEngine;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Two independent orthographic panes on one world plane. Only presentation
    /// roots are assigned camera layers; there is no second simulation or
    /// hidden participant. The original camera is also the overview camera.
    /// </summary>
    public sealed class TechnicalBattleCameraRig : IDisposable
    {
        public const string OwnLayerName = "TechnicalBattleOwn";
        public const string IntelLayerName = "TechnicalBattleIntel";
        public const float MinimumZoom = 0.35f;
        public const float MaximumZoom = 2.5f;

        private readonly UnityCamera _ownCamera;
        private readonly Transform _cameraParent;
        private readonly int _originalMask;
        private readonly Rect _originalRect;
        private readonly Vector3 _originalPosition;
        private readonly Quaternion _originalRotation;
        private readonly bool _originalOrthographic;
        private readonly float _originalSize;
        private readonly CameraClearFlags _originalClearFlags;
        private readonly int _ownLayer;
        private readonly int _intelLayer;
        private UnityCamera _targetCamera;
        private Guid _ownId;
        private TechnicalBattleIntelOutline? _focus;
        private TechnicalBattleCameraFrame _ownFrame;
        private TechnicalBattleCameraFrame _targetFrame;
        private float _scale;
        private Vector2? _manualTargetCenter;
        private float _manualTargetBaseSize;
        private bool _configured;
        private bool _split;
        private bool _targetPaneVisible = true;
        private float _reservedTopFraction;
        private float _reservedOwnBottomFraction;
        private bool _disposed;

        public UnityCamera OwnCamera => _ownCamera;
        public UnityCamera TargetCamera => _targetCamera;
        public float OwnZoom { get; private set; } = 1f;
        public float TargetZoom { get; private set; } = 1f;
        // A scene camera can be destroyed before the HUD releases its reserved space.
        public bool IsSplit => _configured && _split && _ownCamera != null && _targetCamera != null;
        public bool IsTargetPaneVisible => IsSplit && _targetPaneVisible;
        public bool HasTargetFrame => _focus.HasValue;

        public TechnicalBattleCameraRig(UnityCamera camera, Transform cameraParent)
        {
            if (camera == null || cameraParent == null)
                throw new ArgumentException("Technical camera and parent are required.");
            _ownCamera = camera;
            _cameraParent = cameraParent;
            _originalMask = camera.cullingMask;
            _originalRect = camera.rect;
            _originalPosition = camera.transform.position;
            _originalRotation = camera.transform.rotation;
            _originalOrthographic = camera.orthographic;
            _originalSize = camera.orthographicSize;
            _originalClearFlags = camera.clearFlags;
            _ownLayer = LayerMask.NameToLayer(OwnLayerName);
            _intelLayer = LayerMask.NameToLayer(IntelLayerName);
            if (_ownLayer < 0 || _intelLayer < 0 || _ownLayer == _intelLayer)
                throw new InvalidOperationException("Technical battle camera layers are missing.");
        }

        public void SetPresentationLayers(Transform ownRoot, Transform externalRoot, Transform intelRoot)
        {
            SetLayer(ownRoot, _ownLayer);
            SetLayer(externalRoot, _ownLayer);
            SetLayer(intelRoot, _intelLayer);
        }

        private static void SetLayer(Transform root, int layer)
        {
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = layer;
        }

        public void Configure(bool split, Guid ownId, TechnicalBattleCameraFrame ownFrame,
            TechnicalBattleIntelOutline? focus, TechnicalBattleCameraFrame targetFrame, float scale)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TechnicalBattleCameraRig));
            if (!_configured || _ownId != ownId)
                OwnZoom = 1f;
            bool sameFocus = _focus.HasValue == focus.HasValue &&
                (!_focus.HasValue || TechnicalBattleCameraFrame.SameObservation(_focus.Value, focus.Value));
            if (!_configured || _ownId != ownId || !sameFocus || _split != split || _scale != scale)
                ResetTargetFrame();

            _ownId = ownId;
            _focus = focus;
            _ownFrame = ownFrame;
            _targetFrame = targetFrame;
            _scale = scale;
            _split = split;
            if (!split)
                _reservedOwnBottomFraction = 0f;
            _configured = true;

            ApplyLayout();
            Refresh();
        }

        public bool TrySetTargetPaneVisible(bool visible)
        {
            if (_disposed || !IsSplit)
                return false;
            if (_targetPaneVisible != visible)
            {
                _targetPaneVisible = visible;
                ApplyLayout();
                Refresh();
            }
            return true;
        }

        public bool TrySetReservedTopFraction(float fraction)
        {
            if (_disposed || !IsSplit || !(fraction >= 0f && fraction <= 0.25f))
                return false;
            if (_reservedTopFraction != fraction)
            {
                _reservedTopFraction = fraction;
                ApplyLayout();
                Refresh();
            }
            return true;
        }

        public bool TrySetReservedOwnBottomFraction(float fraction)
        {
            if (_disposed || !IsSplit || !(fraction >= 0f && fraction <= 0.5f))
                return false;
            if (_reservedOwnBottomFraction != fraction)
            {
                _reservedOwnBottomFraction = fraction;
                ApplyLayout();
                Refresh();
            }
            return true;
        }

        private void ApplyLayout()
        {
            // Default is shared scene context (the global 2D light). The
            // private presentation layers are explicitly disjoint.
            int shared = 1 << 0;
            int ownMask = 1 << _ownLayer;
            int intelMask = 1 << _intelLayer;
            if (_split)
            {
                EnsureTargetCamera();
                float height = 1f - _reservedTopFraction;
                _ownCamera.rect = new Rect(0f, _reservedOwnBottomFraction,
                    _targetPaneVisible ? 0.5f : 1f, height - _reservedOwnBottomFraction);
                _targetCamera.rect = new Rect(0.5f, 0f, 0.5f, height);
                _ownCamera.cullingMask = shared | ownMask;
                _targetCamera.cullingMask = shared | intelMask;
                _targetCamera.enabled = _targetPaneVisible;
                _targetCamera.ResetAspect();
            }
            else
            {
                if (_targetCamera != null)
                    _targetCamera.enabled = false;
                _ownCamera.rect = new Rect(0f, 0f, 1f, 1f);
                _ownCamera.cullingMask = _originalMask | ownMask | intelMask;
            }
            _ownCamera.ResetAspect();
        }

        private void EnsureTargetCamera()
        {
            if (_targetCamera != null)
                return;
            var child = new GameObject("Technical observed camera");
            child.transform.SetParent(_cameraParent, false);
            _targetCamera = child.AddComponent<UnityCamera>();
            _targetCamera.CopyFrom(_ownCamera);
            _targetCamera.depth = _ownCamera.depth + 1f;
            // Do not duplicate the original camera's AudioListener or tag.
            _targetCamera.clearFlags = CameraClearFlags.SolidColor;
        }

        public bool TryZoomAt(Vector2 screenPoint, float multiplier)
        {
            if (float.IsNaN(multiplier) || float.IsInfinity(multiplier) || multiplier <= 0f)
                return false;
            if (!TryGetPane(screenPoint, out bool own))
                return false;
            if (own)
                OwnZoom = Mathf.Clamp(OwnZoom * multiplier, MinimumZoom, MaximumZoom);
            else
                TargetZoom = Mathf.Clamp(TargetZoom * multiplier, MinimumZoom, MaximumZoom);
            Refresh();
            return true;
        }

        public bool TryResetAt(Vector2 screenPoint)
        {
            if (!TryGetPane(screenPoint, out bool own))
                return false;
            if (own) OwnZoom = 1f;
            else ResetTargetFrame();
            Refresh();
            return true;
        }

        private bool TryGetPane(Vector2 point, out bool own)
        {
            own = false;
            if (!IsSplit || _disposed)
                return false;
            if (_ownCamera.pixelRect.Contains(point))
            {
                own = true;
                return true;
            }
            // The empty right pane is equally navigable. It starts at the
            // neutral origin, never at the unseen enemy.
            return IsTargetPaneVisible && _targetCamera.pixelRect.Contains(point);
        }

        // Screen drag represents world translation, not a change of focus.
        // Require both endpoints inside the visible right camera.
        public bool TryPanTarget(Vector2 from, Vector2 to)
        {
            if (_disposed || !IsTargetPaneVisible ||
                !_targetCamera.pixelRect.Contains(from) || !_targetCamera.pixelRect.Contains(to) ||
                _targetCamera.pixelHeight <= 0)
                return false;
            if (from == to)
                return true;

            float unitsPerPixel = 2f * _targetCamera.orthographicSize / _targetCamera.pixelHeight;
            Vector2 center = (Vector2)_targetCamera.transform.position + GameCameraInput.Drag(from - to) * unitsPerPixel;
            if (float.IsNaN(center.x) || float.IsInfinity(center.x) ||
                float.IsNaN(center.y) || float.IsInfinity(center.y))
                return false;
            _manualTargetBaseSize = _targetCamera.orthographicSize / TargetZoom;
            _manualTargetCenter = center;
            Refresh();
            return true;
        }

        private void ResetTargetFrame()
        {
            TargetZoom = 1f;
            _manualTargetCenter = null;
            _manualTargetBaseSize = 0f;
        }

        public void Refresh()
        {
            if (!_configured || _disposed || _ownCamera == null)
                return;

            if (!_split)
            {
                // Preserve the old disclosure-independent technical overview.
                Apply(_ownCamera, new Vector2(0f, 6f * _scale),
                    Mathf.Max(11f, 74f / Aspect(_ownCamera)) * _scale);
                return;
            }

            ApplyFrame(_ownCamera, _ownFrame, OwnZoom);
            if (!IsTargetPaneVisible)
                return;
            if (_manualTargetCenter.HasValue)
            {
                Aspect(_targetCamera);
                Apply(_targetCamera, _manualTargetCenter.Value, _manualTargetBaseSize * TargetZoom);
            }
            else if (_focus.HasValue)
                ApplyFrame(_targetCamera, _targetFrame, TargetZoom);
            else
            {
                Aspect(_targetCamera);
                Apply(_targetCamera, Vector2.zero, 10f * _scale * TargetZoom);
            }
        }

        private static void ApplyFrame(UnityCamera camera, TechnicalBattleCameraFrame frame, float zoom)
        {
            Apply(camera, frame.Center, frame.GetOrthographicSize(Aspect(camera), zoom));
        }

        private static float Aspect(UnityCamera camera)
        {
            // Derive the lens aspect from this pane, not the full display.
            // Reapply after resize rather than assuming ResetAspect uses rect.
            Rect pixels = camera.pixelRect;
            float aspect = pixels.width > 0f && pixels.height > 0f
                ? pixels.width / pixels.height : 1f;
            camera.aspect = Mathf.Max(0.01f, aspect);
            return camera.aspect;
        }

        private static void Apply(UnityCamera camera, Vector2 center, float size)
        {
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.transform.SetPositionAndRotation(new Vector3(center.x, center.y, -100f), Quaternion.identity);
            camera.orthographicSize = size;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_ownCamera != null)
            {
                _ownCamera.rect = _originalRect;
                _ownCamera.cullingMask = _originalMask;
                _ownCamera.transform.SetPositionAndRotation(_originalPosition, _originalRotation);
                _ownCamera.orthographic = _originalOrthographic;
                _ownCamera.orthographicSize = _originalSize;
                _ownCamera.clearFlags = _originalClearFlags;
                _ownCamera.ResetAspect();
            }
            if (_targetCamera != null)
            {
                _targetCamera.enabled = false;
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(_targetCamera.gameObject);
                else
                    UnityEngine.Object.DestroyImmediate(_targetCamera.gameObject);
            }
        }
    }
}
