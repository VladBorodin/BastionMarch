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
    public sealed class TechnicalBattleSceneView : MonoBehaviour, ITechnicalBattleHudSource, ITechnicalBattleBrigadeHudSource,
        ITechnicalBattleDiagnosticHudSource, ITechnicalBattleWeaponHudSource, ITechnicalBattleAimHudSource,
        ITechnicalBattleAimRecall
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
        private readonly TechnicalBattleObservationSelection _selection = new();
        private BattleSceneCoordinateProjection _projection;
        private TechnicalBattleCameraFrame _ownFrame;
        private LineRenderer _inspectionMarker;
        private readonly TechnicalBattleInputGate _inputGate = new();
        public TechnicalBattleIntelOutline? FocusedObservation => _selection.Selected;
        public IReadOnlyList<TechnicalBattleIntelOutline> AvailableObservations => _selection.Available;
        public BattlePosition? InspectedAreaPoint => _selection.InspectedAreaPoint;
        public bool SupportsTargetPane => _cameraRig != null && _cameraRig.IsSplit;
        public bool IsTargetPaneVisible => _cameraRig != null && _cameraRig.IsTargetPaneVisible;
        public int TurnNumber => State?.Owned.Phase.TurnNumber ?? 0;
        public UnityCamera OwnCamera => _battleCamera;
        public UnityCamera TargetCamera => _cameraRig?.TargetCamera;
        public TechnicalBattleScenarioSnapshot State { get; private set; }
        private TechnicalBattleModuleDiagnosticsView _moduleDiagnostics;
        public TechnicalBattleDiagnosticMode DiagnosticMode { get; private set; }
        public bool HasDiagnosticData => TechnicalBattleDiagnosticPalette.HasData(DiagnosticMode, OwnBastion?.Bastion);

        public bool TrySetDiagnosticMode(TechnicalBattleDiagnosticMode mode)
        {
            if (State == null || !SupportsTargetPane ||
                !Enum.IsDefined(typeof(TechnicalBattleDiagnosticMode), mode))
                return false;
            if (mode == DiagnosticMode)
                return true;
            DiagnosticMode = mode;
            RefreshDiagnostics();
            return true;
        }

        private void RefreshDiagnostics()
        {
            if (OwnBastion == null)
                return;
            _ownView.SetProtectionDiagnosticsVisibility(
                DiagnosticMode == TechnicalBattleDiagnosticMode.HullProtection,
                DiagnosticMode == TechnicalBattleDiagnosticMode.PartitionProtection);
            if (TechnicalBattleDiagnosticPalette.IsModuleMode(DiagnosticMode))
            {
                if (_moduleDiagnostics == null)
                {
                    var child = new GameObject("Own module diagnostics");
                    child.transform.SetParent(_ownLayout.transform, false);
                    child.layer = _ownLayout.gameObject.layer;
                    _moduleDiagnostics = child.AddComponent<TechnicalBattleModuleDiagnosticsView>();
                }
                _moduleDiagnostics.Render(DiagnosticMode, OwnBastion.Bastion, _ownLayout);
            }
            else
                _moduleDiagnostics?.Clear();

            // Newly generated protection/module lines must be on the own
            // camera layer even when a mode changes between snapshots.
            _cameraRig.SetPresentationLayers(_ownView.transform, _externalView.transform, _intelRoot);
        }

        private readonly TechnicalBattleBrigadeSelection _brigadeSelection = new();
        private LineRenderer _registeredRoute;
        private LineRenderer _brigadeSelectionMarker;
        private Material _brigadeOverlayMaterial;
        private bool _rosterVisible;
        public OwnedBattleBastionState OwnBastion => State?.Owned.Bastions[0];
        public Guid? SelectedBrigadeId => _brigadeSelection.SelectedId;
        public bool IsBrigadeRouteVisible => _brigadeSelection.RouteVisible;

        public bool TrySelectBrigade(Guid brigadeId)
        {
            if (!_brigadeSelection.TrySelect(brigadeId))
                return false;
            RefreshBrigadeOverlays();
            return true;
        }

        public bool TrySetBrigadeRouteVisible(bool visible)
        {
            if (visible && !_rosterVisible)
                return false;
            if (!_brigadeSelection.TrySetRouteVisible(visible))
                return false;
            RefreshBrigadeOverlays();
            return true;
        }

        public bool TrySetRosterVisible(bool visible)
        {
            if ((visible && _weaponRosterVisible) || _cameraRig == null ||
                !_cameraRig.TrySetReservedOwnBottomFraction(
                    visible || _weaponRosterVisible ? TechnicalBattleHud.RosterFraction : 0f))
                return false;
            _rosterVisible = visible;
            if (!visible)
                _brigadeSelection.TrySetRouteVisible(false);
            RefreshBrigadeOverlays();
            return true;
        }

        private readonly TechnicalBattleWeaponSelection _weaponSelection = new();
        private bool _weaponRosterVisible;
        private LineRenderer _weaponSelectionMarker;
        public OwnedWeaponPresentationState SelectedWeapon => _weaponSelection.Selected;
        public string SelectedAmmunitionId => _weaponSelection.SelectedAmmunitionId;

        public bool TrySelectWeapon(Guid moduleId, string mountKey)
        {
            if (!_weaponRosterVisible || !_weaponSelection.TrySelect(moduleId, mountKey))
                return false;
            ClearAreaInspection();
            RefreshWeaponOverlay();
            RefreshAim();
            return true;
        }

        public bool TrySetWeaponRosterVisible(bool visible)
        {
            if ((visible && _rosterVisible) || _cameraRig == null ||
                !_cameraRig.TrySetReservedOwnBottomFraction(
                    visible || _rosterVisible ? TechnicalBattleHud.RosterFraction : 0f))
                return false;
            _weaponRosterVisible = visible;
            if (!visible)
                _weaponSelection.Clear();
            RefreshWeaponOverlay();
            RefreshAim();
            return true;
        }

        private readonly TechnicalBattleAimSelection _aimSelection = new();
        private LineRenderer _aimMarker;
        private const float MinimumAreaDragPixels = 6f;
        private bool _areaDragging;
        private Vector2 _areaStartScreen;
        private BattlePosition _areaStartBattle;
        private BattleBounds? _areaPreview;
        private Rect _areaCameraRect;
        private Vector3 _areaCameraPosition;
        private float _areaCameraSize;
        private bool _targetPanning;
        private Vector2 _panPreviousScreen;
        public BattleAimKind AimMode => _aimSelection.Mode;
        public TechnicalBattleAimDraft AimDraft => _aimSelection.Draft;
        internal BattleSceneCoordinateProjection Projection => _projection;
        internal bool IsPreviewingArea => _areaDragging;
        public TechnicalBattleWeaponReadinessState WeaponReadiness => !_weaponRosterVisible ? null :
            TechnicalBattleWeaponReadinessState.Assess(State?.Owned, OwnBastion?.ParticipantId ?? Guid.Empty,
                State?.Intel, SelectedWeapon, AimDraft);
        public TechnicalBattleWeaponSpatialAssessment WeaponSpatialAssessment => !_weaponRosterVisible ? null :
            TechnicalBattleWeaponSpatialAssessment.Assess(State, OwnBastion?.ParticipantId ?? Guid.Empty,
                SelectedWeapon, AimDraft);
        public bool CanAimAtPoint => IsTargetPaneVisible && _aimSelection.CanAimAtPoint;
        public bool CanAimAtContact => IsTargetPaneVisible && _aimSelection.CanAimAtContact;
        public bool CanAimAtArea => IsTargetPaneVisible && _aimSelection.CanAimAtArea;
        public bool CanRecallWorldAim
        {
            get
            {
                var target = SelectedWeapon?.BoundWorldAim;
                if (target == null || !IsTargetPaneVisible || !_aimSelection.CanRecallWorldAim || _projection == null)
                    return false;
                return target.Area.HasValue
                    ? TryProjectArea(target.Area.Value, out _, out _)
                    : _projection.TryBattleToScene(target.Point.Value, out _);
            }
        }

        public bool TryRecallWorldAim()
        {
            if (!CanRecallWorldAim || !_aimSelection.TryRecallWorldAim())
                return false;
            CancelAreaDrag();
            ClearAreaInspection();
            RenderAimMarker();
            return true;
        }

        public bool TrySetAimMode(BattleAimKind mode)
        {
            if (!IsTargetPaneVisible || !_aimSelection.TrySetMode(mode))
                return false;
            CancelAreaDrag();
            RenderAimMarker();
            return true;
        }

        // World input and future accessibility controls share the same
        // read-only intention entry point; no domain order is registered.
        public bool TrySetAimPoint(BattlePosition point)
        {
            if (!CanAimAtPoint || !_projection.TryBattleToScene(point, out _) ||
                !_aimSelection.TrySetPoint(point))
                return false;
            CancelAreaDrag();
            ClearAreaInspection();
            RenderAimMarker();
            return true;
        }

        public bool TryAimAtScreen(Vector2 screenPoint)
        {
            return CanAimAtPoint && _inputGate.AllowsWorldPointer(screenPoint, Application.isFocused) &&
                _projection.TryScreenToBattle(TargetCamera, screenPoint, out var point) &&
                TrySetAimPoint(point);
        }

        public bool TrySetAimArea(BattleBounds area)
        {
            if (!CanAimAtArea || !TryProjectArea(area, out _, out _) || !_aimSelection.TrySetArea(area))
                return false;
            CancelAreaDrag();
            ClearAreaInspection();
            RenderAimMarker();
            return true;
        }

        private bool TryProjectArea(BattleBounds area, out Vector3 min, out Vector3 max)
        {
            min = max = default;
            return _projection != null && _projection.TryBattleToScene(area.Min, out min) &&
                _projection.TryBattleToScene(area.Max, out max) &&
                max.x > min.x && max.y > min.y;
        }

        private bool IsTargetPointer(Vector2 screen) =>
            IsTargetPaneVisible && TargetCamera.pixelRect.Contains(screen) &&
            _inputGate.AllowsWorldPointer(screen, Application.isFocused);

        public bool TryPanTarget(Vector2 from, Vector2 to)
        {
            if (!IsTargetPointer(from) || !IsTargetPointer(to) || !_cameraRig.TryPanTarget(from, to))
                return false;
            CancelAreaDrag();
            RenderAimMarker();
            return true;
        }

        public bool TryBeginAimAreaAtScreen(Vector2 screen)
        {
            CancelAreaDrag();
            if (!CanAimAtArea || AimMode != BattleAimKind.WorldArea || !IsTargetPointer(screen) ||
                !_projection.TryScreenToBattle(TargetCamera, screen, out _areaStartBattle))
                return false;
            _areaDragging = true;
            _areaStartScreen = screen;
            _areaCameraRect = TargetCamera.pixelRect;
            _areaCameraPosition = TargetCamera.transform.position;
            _areaCameraSize = TargetCamera.orthographicSize;
            return true;
        }

        public bool TryUpdateAimAreaAtScreen(Vector2 screen)
        {
            if (!_areaDragging)
                return false;
            if (!CanAimAtArea || AimMode != BattleAimKind.WorldArea || !IsTargetPointer(screen) ||
                TargetCamera.pixelRect != _areaCameraRect ||
                TargetCamera.transform.position != _areaCameraPosition ||
                TargetCamera.orthographicSize != _areaCameraSize ||
                !_projection.TryScreenToBattle(TargetCamera, screen, out var end))
            {
                CancelAreaDrag();
                return false;
            }

            _areaPreview = null;
            // Do not turn a click or one-dimensional drag into a manufactured area.
            if (Mathf.Abs(screen.x - _areaStartScreen.x) >= MinimumAreaDragPixels &&
                Mathf.Abs(screen.y - _areaStartScreen.y) >= MinimumAreaDragPixels &&
                end.X != _areaStartBattle.X && end.Y != _areaStartBattle.Y)
            {
                var bounds = new BattleBounds(
                    new BattlePosition(Math.Min(_areaStartBattle.X, end.X), Math.Min(_areaStartBattle.Y, end.Y)),
                    new BattlePosition(Math.Max(_areaStartBattle.X, end.X), Math.Max(_areaStartBattle.Y, end.Y)));
                if (TryProjectArea(bounds, out _, out _))
                    _areaPreview = bounds;
            }
            RenderAimMarker();
            return true;
        }

        public bool TryEndAimAreaAtScreen(Vector2 screen)
        {
            if (!TryUpdateAimAreaAtScreen(screen))
                return false;
            var bounds = _areaPreview;
            CancelAreaDrag();
            return bounds.HasValue && TrySetAimArea(bounds.Value);
        }

        private void CancelAreaDrag()
        {
            bool redraw = _areaDragging;
            _areaDragging = false;
            _areaPreview = null;
            if (redraw)
                RenderAimMarker();
        }

        public void ClearAim()
        {
            CancelAreaDrag();
            _aimSelection.Clear();
            RenderAimMarker();
        }

        private void RefreshAim()
        {
            CancelAreaDrag();
            _targetPanning = false;
            _aimSelection.Reconcile(OwnBastion, _weaponRosterVisible ? SelectedWeapon : null,
                State?.Intel, _selection.Selected);
            RenderAimMarker();
        }

        private void RenderAimMarker()
        {
            if (_aimMarker != null)
                _aimMarker.enabled = false;
            if (!IsTargetPaneVisible || _projection == null)
                return;

            var area = _areaPreview ?? AimDraft?.Estimate.BattleArea;
            Vector3 min = default, max = default, center = default;
            if (area.HasValue)
            {
                // Let the right camera clip the rectangle, even if its center
                // or all of its corners are outside the current viewport.
                if (!TryProjectArea(area.Value, out min, out max))
                    return;
            }
            else if (AimDraft?.Estimate.BattlePoint == null ||
                !_projection.TryBattleToScreen(TargetCamera, AimDraft.Estimate.BattlePoint.Value, out _) ||
                !_projection.TryBattleToScene(AimDraft.Estimate.BattlePoint.Value, out center))
                return;

            if (_aimMarker == null)
            {
                EnsureOutlineMaterial();
                var child = new GameObject("Aim intention point");
                child.transform.SetParent(_intelRoot, false);
                child.layer = _intelRoot.gameObject.layer;
                _aimMarker = child.AddComponent<LineRenderer>();
                _aimMarker.useWorldSpace = false;
                _aimMarker.positionCount = 4;
                _aimMarker.loop = true;
                _aimMarker.sharedMaterial = _outlineMaterial;
                _aimMarker.sortingOrder = 8;
                _aimMarker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _aimMarker.receiveShadows = false;
            }

            // Constant apparent size while zooming; a neutral diamond is
            // neither a ballistic trace nor a confirmed hit or contact.
            float radius = Mathf.Max(0.01f, 18f * TargetCamera.orthographicSize /
                Mathf.Max(1f, TargetCamera.pixelHeight));
            _aimMarker.startWidth = _aimMarker.endWidth = radius * 0.16f;
            _aimMarker.startColor = _aimMarker.endColor = new Color(0.65f, 0.95f, 1f,
                _areaPreview.HasValue ? 0.55f : 0.95f);
            _aimMarker.gameObject.name = area.HasValue ? "Aim intention area" : "Aim intention point";
            if (area.HasValue)
            {
                _aimMarker.SetPosition(0, min);
                _aimMarker.SetPosition(1, new Vector3(max.x, min.y, min.z));
                _aimMarker.SetPosition(2, max);
                _aimMarker.SetPosition(3, new Vector3(min.x, max.y, min.z));
            }
            else
            {
                _aimMarker.SetPosition(0, center + Vector3.up * radius);
                _aimMarker.SetPosition(1, center + Vector3.right * radius);
                _aimMarker.SetPosition(2, center + Vector3.down * radius);
                _aimMarker.SetPosition(3, center + Vector3.left * radius);
            }
            _aimMarker.enabled = true;
        }

        private void RefreshWeaponOverlay()
        {
            if (_weaponSelectionMarker != null)
                _weaponSelectionMarker.enabled = false;
            if (!_weaponRosterVisible || SelectedWeapon == null || OwnBastion == null ||
                !OwnBastion.Bastion.TryGetModule(SelectedWeapon.ModuleId, out var module))
                return;

            // Mark the own module, not an invented exterior launch anchor.
            if (_weaponSelectionMarker == null)
                _weaponSelectionMarker = CreateBrigadeOverlay("Selected weapon module", 36, 0.035f,
                    new Color(0.65f, 0.95f, 1f, 1f));
            var center = _ownLayout.GetModuleCenterLocal(module.Position, module.Size);
            var half = _ownLayout.GetModuleSizeLocal(module.Size) * 0.45f;
            SetOverlayPoints(_weaponSelectionMarker, new[]
            {
                center + new Vector3(-half.x, -half.y, 0f),
                center + new Vector3(half.x, -half.y, 0f),
                center + new Vector3(half.x, half.y, 0f),
                center + new Vector3(-half.x, half.y, 0f),
                center + new Vector3(-half.x, -half.y, 0f)
            });
        }

        private void RefreshBrigadeOverlays()
        {
            if (_registeredRoute != null)
                _registeredRoute.enabled = false;
            if (_brigadeSelectionMarker != null)
                _brigadeSelectionMarker.enabled = false;
            if (!_rosterVisible || OwnBastion == null || !_brigadeSelection.SelectedId.HasValue)
                return;

            if (_ownView.TryGetBrigadeView(_brigadeSelection.SelectedId.Value, out var brigade) &&
                brigade != null && brigade.gameObject.activeInHierarchy)
            {
                if (_brigadeSelectionMarker == null)
                    _brigadeSelectionMarker = CreateBrigadeOverlay("Selected brigade", 36, 0.025f,
                        new Color(0.65f, 0.95f, 1f, 1f));
                var feet = _ownLayout.transform.InverseTransformPoint(
                    brigade.transform.parent.TransformPoint(brigade.CurrentFeetLocal));
                float radius = 0.13f * _ownLayout.CellWidth;
                var points = new Vector3[25];
                for (int i = 0; i < points.Length; i++)
                {
                    float angle = 2f * Mathf.PI * i / (points.Length - 1);
                    points[i] = feet + new Vector3(radius * Mathf.Cos(angle),
                        radius * 0.30f * Mathf.Sin(angle), 0f);
                }
                SetOverlayPoints(_brigadeSelectionMarker, points);
            }

            if (_brigadeSelection.RouteVisible &&
                TechnicalBattleRegisteredRouteGeometry.TryBuild(OwnBastion.Bastion, _ownLayout,
                    _brigadeSelection.SelectedTask, out var route))
            {
                if (_registeredRoute == null)
                    _registeredRoute = CreateBrigadeOverlay("Selected registered route", 35, 0.035f,
                        new Color(0.65f, 0.95f, 1f, 0.9f));
                SetOverlayPoints(_registeredRoute, route);
            }
        }

        private LineRenderer CreateBrigadeOverlay(string name, int order, float width, Color color)
        {
            if (_brigadeOverlayMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null)
                    shader = Shader.Find("Sprites/Default");
                if (shader == null)
                    throw new InvalidOperationException("Technical brigade overlay shader is unavailable.");
                _brigadeOverlayMaterial = new Material(shader) { name = "Technical brigade overlays" };
            }
            var child = new GameObject(name);
            child.transform.SetParent(_ownLayout.transform, false);
            child.layer = _ownLayout.gameObject.layer;
            var line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = _brigadeOverlayMaterial;
            line.sortingOrder = order;
            line.startWidth = line.endWidth = width;
            line.startColor = line.endColor = color;
            return line;
        }

        private static void SetOverlayPoints(LineRenderer line, Vector3[] points)
        {
            line.positionCount = points.Length;
            line.SetPositions(points);
            line.enabled = true;
        }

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

            if (_cameraRig == null)
                _cameraRig = new TechnicalBattleCameraRig(_battleCamera, transform);

            _ownView.transform.localPosition = gridPosition;
            _ownView.transform.localRotation = Quaternion.identity;
            _ownView.transform.localScale = gridScale;
            if (!_splitView)
                DiagnosticMode = TechnicalBattleDiagnosticMode.Normal;
            _ownView.SetProtectionDiagnosticsVisibility(
                DiagnosticMode == TechnicalBattleDiagnosticMode.HullProtection,
                DiagnosticMode == TechnicalBattleDiagnosticMode.PartitionProtection);
            _ownView.Render(own.Bastion);

            ResetPlane(_externalView.transform);
            _externalView.Render(state.Owned.ExternalRoster, sprites, _unityUnitsPerBattleUnit);

            _selection.Reconcile(state.Intel, projection);
            RenderIntel(state, projection, ownFrame);
            _projection = projection;
            _ownFrame = ownFrame;
            State = state;
            _brigadeSelection.Reconcile(own.BrigadeTasks);
            _weaponSelection.Reconcile(own.WeaponRoster);
            if (!_splitView)
            {
                _rosterVisible = false;
                _weaponRosterVisible = false;
                _weaponSelection.Clear();
                _brigadeSelection.TrySetRouteVisible(false);
            }
            RefreshBrigadeOverlays();
            RefreshWeaponOverlay();
            RefreshAim();
            RefreshDiagnostics();
        }

        private void RenderIntel(TechnicalBattleScenarioSnapshot state,
            BattleSceneCoordinateProjection projection, TechnicalBattleCameraFrame ownFrame)
        {
            var focus = _selection.Selected;
            TechnicalBattleCameraFrame targetFrame = default;
            if (focus.HasValue &&
                !TechnicalBattleCameraFrame.TryCreate(focus.Value.Bounds, projection, out targetFrame))
                throw new InvalidOperationException("The selected disclosed frame is no longer projectable.");

            if (_selection.Available.Count > 0)
                EnsureOutlineMaterial();

            ResetPlane(_intelRoot);
            ClearOutlines();
            foreach (var outline in _selection.Available)
                if (!_splitView || (focus.HasValue &&
                    TechnicalBattleCameraFrame.SameObservation(focus.Value, outline)))
                    DrawOutline(outline, projection);

            if (_structureView == null)
                _structureView = _intelRoot.GetComponent<ObservedBattleStructureView>();
            if (_structureView == null)
                _structureView = _intelRoot.gameObject.AddComponent<ObservedBattleStructureView>();
            if (!_splitView)
                _structureView.Render(state.Intel, projection);
            else if (focus.HasValue && !focus.Value.IsArea)
                _structureView.Render(state.Intel, projection, focus.Value.ObservationId);
            else
                _structureView.Clear();

            _cameraRig.SetPresentationLayers(_ownView.transform, _externalView.transform, _intelRoot);
            _cameraRig.Configure(_splitView, state.Owned.Bastions[0].ParticipantId, ownFrame,
                focus, targetFrame, _unityUnitsPerBattleUnit);
            RenderInspectionMarker(projection);
        }

        private void EnsureOutlineMaterial()
        {
            if (_outlineMaterial != null)
                return;
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                throw new InvalidOperationException("Technical intel outline shader is unavailable.");
            _outlineMaterial = new Material(shader) { name = "Technical battle intel outlines" };
        }

        // Future target list widgets can select only an explicitly disclosed
        // drawable observation, with the kind kept separate from the id.
        public bool TrySelectObservation(Guid observationId, bool isArea)
        {
            if (State == null || !IsTargetPaneVisible)
                return false;
            var old = _selection.Selected;
            if (!_selection.TrySelect(observationId, isArea))
                return false;
            if (!old.HasValue || !TechnicalBattleCameraFrame.SameObservation(old.Value, _selection.Selected.Value))
            {
                RenderIntel(State, _projection, _ownFrame);
                RefreshAim();
            }
            return true;
        }

        public bool TryCycleObservation(int direction)
        {
            if (State == null || !IsTargetPaneVisible || !_selection.TryCycle(direction))
                return false;
            // Do not re-render the own grid, advance the scenario, or
            // recreate the coordinator just to inspect another observation.
            RenderIntel(State, _projection, _ownFrame);
            RefreshAim();
            return true;
        }

        public bool TryInspectAreaAtScreen(Vector2 screenPoint)
        {
            if (State == null || SelectedWeapon != null || !IsTargetPaneVisible ||
                !_inputGate.AllowsWorldPointer(screenPoint, Application.isFocused) ||
                !_projection.TryScreenToBattle(_cameraRig.TargetCamera, screenPoint, out var battlePoint) ||
                !_selection.TryInspectArea(battlePoint))
                return false;
            RenderInspectionMarker(_projection);
            return true;
        }

        public bool TrySetTargetPaneVisible(bool visible)
        {
            if (State == null || _cameraRig == null || !_cameraRig.TrySetTargetPaneVisible(visible))
                return false;
            CancelAreaDrag();
            _targetPanning = false;
            RenderAimMarker();
            return true;
        }

        public bool TrySetHudTopFraction(float fraction) =>
            State != null && _cameraRig != null && _cameraRig.TrySetReservedTopFraction(fraction);

        public void ClearAreaInspection()
        {
            _selection.ClearInspection();
            ClearInspectionMarker();
        }

        private void RenderInspectionMarker(BattleSceneCoordinateProjection projection)
        {
            ClearInspectionMarker();
            if (!_splitView || !_selection.Selected.HasValue || !_selection.Selected.Value.IsArea ||
                !_selection.InspectedAreaPoint.HasValue ||
                !projection.TryBattleToScene(_selection.InspectedAreaPoint.Value, out var point) ||
                !TechnicalBattleCameraFrame.TryCreate(_selection.Selected.Value.Bounds, projection, out var frame))
                return;

            // Small neutral ring denotes an inspected point, not a confirmed
            // enemy, weapon reticle, or order. It lives only on the intel layer.
            float radius = Mathf.Min(0.35f * _unityUnitsPerBattleUnit,
                Mathf.Min(frame.HalfSize.x, frame.HalfSize.y) * 0.14f);
            var child = new GameObject("Inspected area point");
            child.transform.SetParent(_intelRoot, false);
            child.layer = _intelRoot.gameObject.layer;
            _inspectionMarker = child.AddComponent<LineRenderer>();
            _inspectionMarker.useWorldSpace = false;
            _inspectionMarker.positionCount = 12;
            _inspectionMarker.loop = true;
            for (int i = 0; i < 12; i++)
            {
                float angle = 2f * Mathf.PI * i / 12;
                _inspectionMarker.SetPosition(i, point + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
            }
            _inspectionMarker.widthMultiplier = Mathf.Min(0.08f * _unityUnitsPerBattleUnit, radius * 0.2f);
            _inspectionMarker.startColor = _inspectionMarker.endColor = new Color(0.95f, 0.84f, 0.58f, 0.9f);
            _inspectionMarker.sharedMaterial = _outlineMaterial;
            _inspectionMarker.sortingOrder = 6;
            _inspectionMarker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _inspectionMarker.receiveShadows = false;
        }

        private void ClearInspectionMarker()
        {
            if (_inspectionMarker == null)
                return;
            _inspectionMarker.enabled = false;
            Destroy(_inspectionMarker.gameObject);
            _inspectionMarker = null;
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
            RenderAimMarker();
            if (!_cameraRig.IsSplit)
                return;

            var mouse = Mouse.current;
            if (mouse == null)
            {
                CancelAreaDrag();
                _targetPanning = false;
                return;
            }
            Vector2 point = mouse.position.ReadValue();
            if (!_inputGate.AllowsWorldPointer(point, Application.isFocused))
            {
                CancelAreaDrag();
                _targetPanning = false;
                return;
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f && _cameraRig.TryZoomAt(point, scroll > 0f ? 0.85f : 1f / 0.85f))
            {
                CancelAreaDrag();
                RenderAimMarker();
            }
            var keyboard = _inputGate.HasUiKeyboardCapture ? null : Keyboard.current;
            if (keyboard != null && keyboard.fKey.wasPressedThisFrame && _cameraRig.TryResetAt(point))
            {
                CancelAreaDrag();
                _targetPanning = false;
                RenderAimMarker();
            }

            if (!IsTargetPointer(point))
            {
                CancelAreaDrag();
                _targetPanning = false;
                return;
            }
            if (keyboard != null)
            {
                if (keyboard.pageUpKey.wasPressedThisFrame)
                {
                    TryCycleObservation(-1);
                    return;
                }
                if (keyboard.pageDownKey.wasPressedThisFrame)
                {
                    TryCycleObservation(1);
                    return;
                }
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    _targetPanning = false;
                    if (SelectedWeapon != null)
                        ClearAim();
                    else
                        ClearAreaInspection();
                    return;
                }
            }

            if (mouse.middleButton.wasPressedThisFrame)
            {
                CancelAreaDrag();
                _targetPanning = true;
                _panPreviousScreen = point;
            }
            if (mouse.middleButton.isPressed)
            {
                if (_targetPanning && !TryPanTarget(_panPreviousScreen, point))
                    _targetPanning = false;
                _panPreviousScreen = point;
                return;
            }
            if (_targetPanning && mouse.middleButton.wasReleasedThisFrame)
            {
                TryPanTarget(_panPreviousScreen, point);
                _targetPanning = false;
                return;
            }
            _targetPanning = false;
            if (_areaDragging)
            {
                if (mouse.leftButton.wasReleasedThisFrame)
                    TryEndAimAreaAtScreen(point);
                else if (mouse.leftButton.isPressed)
                    TryUpdateAimAreaAtScreen(point);
                else
                    CancelAreaDrag();
                return;
            }
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (SelectedWeapon == null)
                    TryInspectAreaAtScreen(point);
                else if (AimMode == BattleAimKind.WorldArea)
                    TryBeginAimAreaAtScreen(point);
                else
                    TryAimAtScreen(point);
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                CancelPointerGestures();
        }

        private void OnDisable() => CancelPointerGestures();

        private void CancelPointerGestures()
        {
            CancelAreaDrag();
            _targetPanning = false;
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
            if (_brigadeOverlayMaterial != null)
                Destroy(_brigadeOverlayMaterial);
            ClearInspectionMarker();
            ClearOutlines();
            if (_aimMarker != null)
            {
                _aimMarker.enabled = false;
                Destroy(_aimMarker.gameObject);
                _aimMarker = null;
            }
            if (_outlineMaterial != null)
                Destroy(_outlineMaterial);
        }
    }
}
