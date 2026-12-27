using System;
using System.Collections.Generic;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityCamera = UnityEngine.Camera;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Technical integration stand with independent side panes. It accepts snapshots only.
    /// The scene root is the common zero-origin battle plane. No hidden enemy
    /// entity, prototype presenter, local turn session or order input belongs here.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TechnicalBattleSceneView : MonoBehaviour
    {
        [SerializeField] private BastionView _ownView;
        [SerializeField] private BastionGridLayout _ownLayout;
        [SerializeField] private OwnedExternalParticipantRosterView _externalView;
        [SerializeField] private Sprite _externalLightSprite;
        [SerializeField] private Transform _intelRoot;
        [SerializeField] private UnityCamera _battleCamera;
        [SerializeField, Min(0.01f)] private float _unityUnitsPerBattleUnit = 1f;
        [SerializeField] private bool _splitView = true;

        private readonly List<LineRenderer> _outlines = new();
        private Material _outlineMaterial;
        private ObservedBattleStructureView _structureView;
        private TechnicalBattleCameraRig _cameraRig;
        public TechnicalBattleIntelOutline? FocusedObservation { get; private set; }
        public UnityCamera OwnCamera => _battleCamera;
        public UnityCamera TargetCamera => _cameraRig?.TargetCamera;
        public TechnicalBattleScenarioSnapshot State { get; private set; }

        public void Render(TechnicalBattleScenarioSnapshot state)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));
            if (_ownView == null || _ownLayout == null || _externalView == null || _externalLightSprite == null ||
                _intelRoot == null || _battleCamera == null ||
                _ownLayout.transform != _ownView.transform || _ownView.transform.parent != transform ||
                _externalView.transform.parent != transform || _intelRoot.parent != transform ||
                transform.parent != null || transform.position != Vector3.zero ||
                transform.rotation != Quaternion.identity || transform.localScale != Vector3.one)
                throw new InvalidOperationException("Technical scene requires explicit bindings under an identity battle root.");
            if (state.Owned.Bastions.Count != 1 || state.OwnGridLayouts.Count != 1 ||
                state.Owned.ViewingSideId != state.Intel.ViewingSideId)
                throw new ArgumentException("The technical stand requires one own grid and matching viewer intel.", nameof(state));

            var projection = new BattleSceneCoordinateProjection(default, Vector3.zero, _unityUnitsPerBattleUnit);
            var own = state.Owned.Bastions[0];
            TechnicalBattleSceneGeometry.GetOwnGridPose(own, state.OwnGridLayouts[0], projection,
                new Vector2(_ownLayout.CellWidth, _ownLayout.DeckHeight), _ownLayout.LocalOrigin,
                out var gridPosition, out var gridScale);
            if (!BattleParticipantCoordinateProjection.TryCreate(own, out var ownPose) ||
                !ownPose.TryGetBattleBounds(out var ownBounds) ||
                !TechnicalBattleCameraFrame.TryCreate(ownBounds, projection, out var ownFrame))
                throw new InvalidOperationException("Cannot frame the declared own envelope.");

            var sprites = new Dictionary<Guid, Sprite>();
            foreach (var external in state.Owned.ExternalRoster.Participants)
            {
                if (!state.OwnExternalVisualProfiles.TryGetValue(external.ParticipantId, out var key) ||
                    key != TechnicalBattleScenario.ExternalVisualProfileKey)
                    throw new InvalidOperationException("Missing explicit technical external visual profile.");
                sprites.Add(external.ParticipantId, _externalLightSprite);
            }

            var outlines = TechnicalBattleSceneGeometry.GetIntelOutlines(state.Intel);
            bool hasFocus = TechnicalBattleCameraFrame.TryChooseObservedFrame(outlines, projection,
                FocusedObservation, out var focus, out var targetFrame);
            TechnicalBattleIntelOutline? focusedObservation = hasFocus ? focus : (TechnicalBattleIntelOutline?)null;
            if (_cameraRig == null)
                _cameraRig = new TechnicalBattleCameraRig(_battleCamera, transform);
            if (outlines.Count > 0 && _outlineMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                if (shader == null)
                    throw new InvalidOperationException("Technical intel outline shader is unavailable.");
                _outlineMaterial = new Material(shader) { name = "Technical battle intel outlines" };
            }

            _ownView.transform.localPosition = gridPosition;
            _ownView.transform.localRotation = Quaternion.identity;
            _ownView.transform.localScale = gridScale;
            _ownView.Render(own.Bastion);

            ResetPlane(_externalView.transform);
            _externalView.Render(state.Owned.ExternalRoster, sprites, _unityUnitsPerBattleUnit);

            ResetPlane(_intelRoot);
            ClearOutlines();
            foreach (var outline in outlines)
                if ((!_splitView || (hasFocus && TechnicalBattleCameraFrame.SameObservation(focus, outline))) &&
                    TechnicalBattleCameraFrame.TryCreate(outline.Bounds, projection, out _))
                    DrawOutline(outline, projection);

            // The previously generated scene needs no serialized changes.
            // The independent cutaway consumes the same side-scoped intel
            // as the exterior contact and never receives the actual enemy.
            if (_structureView == null)
                _structureView = _intelRoot.GetComponent<ObservedBattleStructureView>();
            if (_structureView == null)
                _structureView = _intelRoot.gameObject.AddComponent<ObservedBattleStructureView>();
            if (!_splitView)
                _structureView.Render(state.Intel, projection);
            else if (hasFocus && !focus.IsArea)
                _structureView.Render(state.Intel, projection, focus.ObservationId);
            else
                _structureView.Clear();

            _cameraRig.SetPresentationLayers(_ownView.transform, _externalView.transform, _intelRoot);
            _cameraRig.Configure(_splitView, own.ParticipantId, ownFrame, focusedObservation,
                targetFrame, _unityUnitsPerBattleUnit);
            FocusedObservation = focusedObservation;
            State = state;
        }

        private static void ResetPlane(Transform root)
        {
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;
        }

        private void DrawOutline(TechnicalBattleIntelOutline outline, BattleSceneCoordinateProjection projection)
        {
            if (!projection.TryBattleToScene(outline.Bounds.Min, out var min) ||
                !projection.TryBattleToScene(outline.Bounds.Max, out var max))
                throw new InvalidOperationException("Cannot project disclosed observation bounds.");

            var child = new GameObject((outline.IsArea ? "Recon area " : "Observed envelope ") + outline.ObservationId);
            child.transform.SetParent(_intelRoot, false);
            var line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 4;
            line.loop = true;
            line.SetPositions(new[] { min, new Vector3(max.x, min.y, min.z), max,
                new Vector3(min.x, max.y, min.z) });
            line.widthMultiplier = 0.12f * _unityUnitsPerBattleUnit;
            Color color = outline.IsArea ? new Color(0.95f, 0.72f, 0.28f, 0.8f) :
                new Color(0.68f, 0.75f, 0.8f, 0.95f);
            if (outline.Freshness == BattleContactFreshness.LastKnown)
                color.a *= 0.45f;
            line.startColor = color;
            line.endColor = color;
            line.sharedMaterial = _outlineMaterial;
            line.sortingOrder = 5;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            _outlines.Add(line);
        }

        private void LateUpdate()
        {
            if (State == null || _cameraRig == null)
                return;

            // Recompute the fit if the Game view changes size, retaining each
            // pane's zoom multiplier. No coordinator or camera.main lookup.
            _cameraRig.Refresh();
            if (!_cameraRig.IsSplit)
                return;

            var mouse = Mouse.current;
            if (mouse == null)
                return;
            Vector2 point = mouse.position.ReadValue();
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f)
                _cameraRig.TryZoomAt(point, scroll > 0f ? 0.85f : 1f / 0.85f);
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.fKey.wasPressedThisFrame)
                _cameraRig.TryResetAt(point);
        }

        private void ClearOutlines()
        {
            foreach (var line in _outlines)
            {
                if (line == null)
                    continue;
                line.enabled = false;
                Destroy(line.gameObject);
            }
            _outlines.Clear();
        }

        private void OnDestroy()
        {
            _cameraRig?.Dispose();
            ClearOutlines();
            if (_outlineMaterial != null)
                Destroy(_outlineMaterial);
        }
    }
}
