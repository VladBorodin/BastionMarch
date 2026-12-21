using System;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Prototype;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using System.Collections.Generic;
using UnityEngine.UI;

namespace BastionMarch.Presentation.CameraControl
{
    /// <summary>
    /// Управление камерой технической прототипной сцены.
    ///
    /// Камера относится только к Presentation и никак
    /// не изменяет состояние Simulation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeCameraController
        : MonoBehaviour
    {
        private const float MinimumPositiveValue = 0.01f;

        private readonly List<RaycastResult>
            _pointerRaycastResults = new();

        [Header("References")]

        [SerializeField]
        private UnityEngine.Camera _camera;

        [SerializeField]
        private BastionView _bastionView;

        [SerializeField]
        private BastionGridLayout _layout;

        [Header("Pan")]

        [SerializeField]
        [Min(MinimumPositiveValue)]
        private float _keyboardPanSpeed = 10f;

        [SerializeField]
        [Min(MinimumPositiveValue)]
        private float _keyboardZoomScaling = 0.75f;

        [Header("Zoom")]

        [Tooltip(
            "Доля изменения масштаба за один шаг колеса. " +
            "0.2 означает примерно 20%.")]
        [SerializeField]
        [Range(0.05f, 0.5f)]
        private float _zoomFractionPerStep = 0.2f;

        [SerializeField]
        [Min(MinimumPositiveValue)]
        private float _minimumOrthographicSize = 1.25f;

        [SerializeField]
        [Min(MinimumPositiveValue)]
        private float _maximumOrthographicSize = 20f;

        [Header("Bounds")]

        [SerializeField]
        [Min(0f)]
        private float _boundsPadding = 1f;

        [SerializeField]
        private bool _fitBastionOnStart = true;

        [Tooltip("Optional restriction for a future controlled camera. Leave off for free prototype inspection.")]
        [SerializeField]
        private bool _limitPanToBastion = false;

        private bool _initialFitCompleted;

        // The camera still renders the full Game view; fit and pan bounds use
        // only its unobstructed horizontal region left of the planning panel.
        public float ReservedRightFraction =>
            PrototypeMovePlanningController.ReservedRightFraction(_camera.pixelWidth);

        private void Reset()
        {
            ResolveReferences();

            _keyboardPanSpeed = 10f;
            _keyboardZoomScaling = 0.75f;
            _zoomFractionPerStep = 0.2f;
            _minimumOrthographicSize = 1.25f;
            _maximumOrthographicSize = 20f;
            _boundsPadding = 1f;
            _fitBastionOnStart = true;
            _limitPanToBastion = false;
        }

        private void Awake()
        {
            ResolveReferences();

            if (!_camera.orthographic)
            {
                throw new InvalidOperationException(
                    "Prototype camera must use Orthographic projection.");
            }
        }

        private void LateUpdate()
        {
            if (!_initialFitCompleted &&
                _fitBastionOnStart &&
                _bastionView.IsBound)
            {
                FitBastionToScreen();
                _initialFitCompleted = true;
            }

            HandleKeyboardInput();
            HandleMouseDrag();
            HandleMouseZoom();
            HandleViewShortcuts();

            if (_limitPanToBastion)
                ClampCameraToBastion();
        }

        public void FitBastionToScreen()
        {
            ResolveReferences();

            if (!_bastionView.IsBound)
            {
                return;
            }

            GetBastionWorldBounds(
                out Vector2 minimum,
                out Vector2 maximum);

            // Fit is an explicit request to see the entire bastion. A fixed
            // manual zoom ceiling must not crop it in a narrow Game window.
            _camera.orthographicSize = GetRequiredFitSize(minimum, maximum);

            Vector2 center =
                (minimum + maximum) * 0.5f;

            center.x += _camera.orthographicSize * _camera.aspect * ReservedRightFraction;
            SetCameraPosition(center);
        }

        private float GetRequiredFitSize(Vector2 minimum, Vector2 maximum)
        {
            float requiredSizeByHeight = (maximum.y - minimum.y) * 0.5f;
            float requiredSizeByWidth = (maximum.x - minimum.x) /
                (2f * _camera.aspect * (1f - ReservedRightFraction));
            return Mathf.Max(_minimumOrthographicSize,
                Mathf.Max(requiredSizeByHeight, requiredSizeByWidth));
        }

        private float GetManualMaximumSize()
        {
            // Preserve the usual zoom-out limit, but let the player return
            // to the full fit size when the window or hull requires it.
            float maximumSize = Mathf.Max(_maximumOrthographicSize, _camera.orthographicSize);
            if (_bastionView.IsBound)
            {
                GetBastionWorldBounds(out var minimum, out var maximum);
                maximumSize = Mathf.Max(maximumSize, GetRequiredFitSize(minimum, maximum));
            }
            return maximumSize;
        }

        private void HandleKeyboardInput()
        {
            Keyboard keyboard =
                Keyboard.current;

            if (keyboard == null)
            {
                return;
            }

            Vector2 direction =
                Vector2.zero;

            if (keyboard.aKey.isPressed ||
                keyboard.leftArrowKey.isPressed)
            {
                direction.x -= 1f;
            }

            if (keyboard.dKey.isPressed ||
                keyboard.rightArrowKey.isPressed)
            {
                direction.x += 1f;
            }

            if (keyboard.sKey.isPressed ||
                keyboard.downArrowKey.isPressed)
            {
                direction.y -= 1f;
            }

            if (keyboard.wKey.isPressed ||
                keyboard.upArrowKey.isPressed)
            {
                direction.y += 1f;
            }

            if (direction.sqrMagnitude <= 0f)
            {
                return;
            }

            direction.Normalize();

            float zoomAdjustedSpeed =
                _keyboardPanSpeed *
                Mathf.Max(
                    1f,
                    _camera.orthographicSize *
                    _keyboardZoomScaling);

            Vector3 movement =
                new Vector3(
                    direction.x,
                    direction.y,
                    0f) *
                zoomAdjustedSpeed *
                Time.unscaledDeltaTime;

            _camera.transform.position +=
                movement;
        }

        private void HandleMouseDrag()
        {
            Mouse mouse =
                Mouse.current;

            if (mouse == null ||
                !mouse.middleButton.isPressed ||
                IsPointerOverUi())
            {
                return;
            }

            Vector2 screenDelta =
                mouse.delta.ReadValue();

            if (screenDelta.sqrMagnitude <= 0f)
            {
                return;
            }

            float worldHeight =
                _camera.orthographicSize * 2f;

            float worldUnitsPerPixel =
                worldHeight /
                Mathf.Max(
                    1f,
                    _camera.pixelHeight);

            Vector3 worldDelta =
                new Vector3(
                    -screenDelta.x *
                        worldUnitsPerPixel,
                    -screenDelta.y *
                        worldUnitsPerPixel,
                    0f);

            _camera.transform.position +=
                worldDelta;
        }

        private static float NormalizeScrollDelta(
            float scroll)
        {
            // На Windows обычное колесо часто возвращает ±120.
            // Некоторые мыши и системы возвращают ±1
            // либо промежуточные значения.
            if (Mathf.Abs(scroll) >= 10f)
            {
                return scroll / 120f;
            }

            return scroll;
        }

        private void HandleMouseZoom()
        {
            Mouse mouse =
                Mouse.current;

            if (mouse == null ||
                IsPointerOverUi())
            {
                return;
            }

            float scroll =
                mouse.scroll.ReadValue().y;

            if (Mathf.Abs(scroll) <=
                Mathf.Epsilon)
            {
                return;
            }

            Vector2 cursorPosition =
                mouse.position.ReadValue();

            Vector3 worldBeforeZoom =
                ScreenToWorldOnBastionPlane(
                    cursorPosition);

            float normalizedScroll =
                NormalizeScrollDelta(scroll);

            float zoomBase =
                1f - _zoomFractionPerStep;

            float zoomMultiplier =
                Mathf.Pow(
                    zoomBase,
                    normalizedScroll);

            float targetSize =
                _camera.orthographicSize *
                zoomMultiplier;

            _camera.orthographicSize =
                Mathf.Clamp(
                    targetSize,
                    _minimumOrthographicSize,
                    GetManualMaximumSize());

            Vector3 worldAfterZoom =
                ScreenToWorldOnBastionPlane(
                    cursorPosition);

            Vector3 correction =
                worldBeforeZoom -
                worldAfterZoom;

            correction.z = 0f;

            _camera.transform.position +=
                correction;
        }

        private void HandleViewShortcuts()
        {
            Keyboard keyboard =
                Keyboard.current;

            if (keyboard != null &&
                keyboard.fKey.wasPressedThisFrame)
            {
                FitBastionToScreen();
            }

            if (keyboard != null && keyboard.vKey.wasPressedThisFrame)
                _bastionView.SetCargoShaftCutaway(!_bastionView.ShowCargoShaftCutaway);
        }

        private void ClampCameraToBastion()
        {
            if (!_bastionView.IsBound)
            {
                return;
            }

            GetBastionWorldBounds(
                out Vector2 minimum,
                out Vector2 maximum);

            float halfHeight =
                _camera.orthographicSize;

            float halfWidth =
                halfHeight *
                _camera.aspect;

            float rightOffset = halfWidth * ReservedRightFraction;
            float visibleHalfWidth = halfWidth - rightOffset;
            float centerX =
                ClampCenterCoordinate(
                    _camera.transform.position.x - rightOffset,
                    minimum.x,
                    maximum.x,
                    visibleHalfWidth) + rightOffset;

            float centerY =
                ClampCenterCoordinate(
                    _camera.transform.position.y,
                    minimum.y,
                    maximum.y,
                    halfHeight);

            SetCameraPosition(
                new Vector2(
                    centerX,
                    centerY));
        }

        private void GetBastionWorldBounds(
            out Vector2 minimum,
            out Vector2 maximum)
        {
            float width =
                _bastionView.State.Width *
                _layout.CellWidth;

            float height =
                _bastionView.State.DeckCount *
                _layout.DeckHeight;

            // Fit the actual projected envelope, including exterior running
            // gear and roof equipment, without extending the hull grid.
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            void Include(Vector3 point)
            {
                var world = _layout.transform.TransformPoint(point);
                min = Vector2.Min(min, new Vector2(world.x, world.y));
                max = Vector2.Max(max, new Vector2(world.x, world.y));
            }

            void IncludeRectangle(Vector3 low, Vector3 high)
            {
                Include(low);
                Include(high);
                Include(new Vector3(low.x, high.y, low.z));
                Include(new Vector3(high.x, low.y, low.z));
            }

            IncludeRectangle(new Vector3(_layout.LocalOrigin.x, _layout.LocalOrigin.y, 0f),
                new Vector3(_layout.LocalOrigin.x + width, _layout.LocalOrigin.y + height, 0f));
            foreach (var attachment in _bastionView.State.ExteriorAttachments)
            {
                foreach (var bounds in attachment.ContactBounds)
                {
                    _layout.GetAttachmentBoundsLocal(bounds, out var low, out var high);
                    IncludeRectangle(low, high);
                }
                foreach (var bounds in attachment.FireObstructionBounds)
                {
                    _layout.GetAttachmentBoundsLocal(bounds, out var low, out var high);
                    IncludeRectangle(low, high);
                }
                foreach (var bounds in attachment.MountingZones)
                {
                    _layout.GetAttachmentBoundsLocal(bounds, out var low, out var high);
                    IncludeRectangle(low, high);
                }
            }

            minimum = min - Vector2.one * _boundsPadding;
            maximum = max + Vector2.one * _boundsPadding;
        }

        private Vector3 ScreenToWorldOnBastionPlane(
            Vector2 screenPosition)
        {
            float distanceToPlane =
                Mathf.Abs(
                    _camera.transform.position.z -
                    _layout.transform.position.z);

            return _camera.ScreenToWorldPoint(
                new Vector3(
                    screenPosition.x,
                    screenPosition.y,
                    distanceToPlane));
        }

        private void SetCameraPosition(
            Vector2 position)
        {
            Vector3 current =
                _camera.transform.position;

            _camera.transform.position =
                new Vector3(
                    position.x,
                    position.y,
                    current.z);
        }

        private static float ClampCenterCoordinate(
            float current,
            float minimum,
            float maximum,
            float cameraHalfSize)
        {
            float minimumCenter =
                minimum + cameraHalfSize;

            float maximumCenter =
                maximum - cameraHalfSize;

            if (minimumCenter >
                maximumCenter)
            {
                return
                    (minimum + maximum) *
                    0.5f;
            }

            return Mathf.Clamp(
                current,
                minimumCenter,
                maximumCenter);
        }

        private bool IsPointerOverUi()
        {
            EventSystem eventSystem =
                EventSystem.current;

            Mouse mouse =
                Mouse.current;

            if (eventSystem == null ||
                mouse == null)
            {
                return false;
            }

            var pointerEventData =
                new PointerEventData(eventSystem)
                {
                    position =
                        mouse.position.ReadValue()
                };

            _pointerRaycastResults.Clear();

            eventSystem.RaycastAll(
                pointerEventData,
                _pointerRaycastResults);

            foreach (
                RaycastResult raycastResult
                in _pointerRaycastResults)
            {
                // Учитываем только элементы Canvas.
                // Physics2DRaycaster игровых модулей
                // не должен блокировать камеру.
                if (raycastResult.module
                    is GraphicRaycaster)
                {
                    return true;
                }
            }

            return false;
        }

        private void ResolveReferences()
        {
            if (_camera == null)
            {
                _camera =
                    UnityEngine.Camera.main;
            }

            Transform prototypeRoot =
                transform.parent != null
                    ? transform.parent.parent
                    : null;

            if (_bastionView == null &&
                prototypeRoot != null)
            {
                _bastionView =
                    prototypeRoot
                        .GetComponentInChildren<
                            BastionView>(
                                includeInactive: true);
            }

            if (_layout == null &&
                _bastionView != null)
            {
                _layout =
                    _bastionView
                        .GetComponent<
                            BastionGridLayout>();
            }

            if (_camera == null)
            {
                throw new InvalidOperationException(
                    "PrototypeCameraController requires Camera.");
            }

            if (_bastionView == null)
            {
                throw new InvalidOperationException(
                    "PrototypeCameraController requires BastionView.");
            }

            if (_layout == null)
            {
                throw new InvalidOperationException(
                    "PrototypeCameraController requires BastionGridLayout.");
            }
        }

        private void OnValidate()
        {
            _keyboardPanSpeed =
                Mathf.Max(
                    MinimumPositiveValue,
                    _keyboardPanSpeed);

            _keyboardZoomScaling =
                Mathf.Max(
                    MinimumPositiveValue,
                    _keyboardZoomScaling);

            _zoomFractionPerStep =
                Mathf.Clamp(
                    _zoomFractionPerStep,
                    0.05f,
                    0.5f);

            _minimumOrthographicSize =
                Mathf.Max(
                    MinimumPositiveValue,
                    _minimumOrthographicSize);

            _maximumOrthographicSize =
                Mathf.Max(
                    _minimumOrthographicSize,
                    _maximumOrthographicSize);

            _boundsPadding =
                Mathf.Max(
                    0f,
                    _boundsPadding);
        }
    }
}