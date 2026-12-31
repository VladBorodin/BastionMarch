using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Presentation.CameraControl;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace BastionMarch.Presentation.Prototype
{
    [DisallowMultipleComponent]
    public sealed class PrototypeMovePlanningController : MonoBehaviour
    {
        private BastionTurnSession _session;
        private ModuleSelectionController _moduleSelection;
        private TurnPlanView _turnPlanView;
        private BastionPresenter _presenter;
        private PrototypeRouteController _routeController;
        private Vector2 _scrollPosition;

        private string _statusKey = UiTextKeys.Instructions;
        private object[] _statusArguments = Array.Empty<object>();
        private MovePlanningFailureReason? _statusFailure;

        private readonly List<Guid> _selectedBrigadeIds = new();
        private readonly List<(Guid BrigadeId, RoutePlanningResult Result)> _groupMoveResults = new();

        public bool IsPlanning => _session != null && _session.Cycle.Stage == TurnStage.Planning;
        public IReadOnlyList<Guid> SelectedBrigadeIds => _selectedBrigadeIds.AsReadOnly();
        public Guid? SelectedBrigadeId => _selectedBrigadeIds.Count == 0 ? (Guid?)null : _selectedBrigadeIds[0];
        public IReadOnlyList<(Guid BrigadeId, RoutePlanningResult Result)> GroupMoveResults => _groupMoveResults.AsReadOnly();
        public int SelectedActionPhase { get; private set; } = 1;
        public BrigadeTraversalPosition? CommandTargetPosition => _moduleSelection?.CommandTargetPosition;
        public CargoShaftLadderPhaseRoute LadderRoutePreview { get; private set; }
        public BrigadeTraversalRoute TraversalRoutePreview { get; private set; }

        // Resolve the message at display time so switching languages also
        // updates previously reported failures.
        public string LastStatus => _statusFailure.HasValue
            ? BastionTexts.Ui(
                UiTextKeys.MoveRejected,
                BastionTexts.EnumLabel(_statusFailure.Value))
            : BastionTexts.Ui(_statusKey, _statusArguments);

        public void Initialize(
            BastionTurnSession session,
            ModuleSelectionController moduleSelection,
            TurnPlanView turnPlanView,
            BastionPresenter presenter)
        {
            if (_moduleSelection != null)
            {
                _moduleSelection.CommandTargetPositionChanged -= HandleCommandTargetChanged;
            }

            _session = session ??
                throw new ArgumentNullException(nameof(session));

            _moduleSelection = moduleSelection ??
                throw new ArgumentNullException(nameof(moduleSelection));

            _turnPlanView = turnPlanView ??
                throw new ArgumentNullException(nameof(turnPlanView));

            _presenter = presenter ??
                throw new ArgumentNullException(nameof(presenter));

            _routeController =
                FindAnyObjectByType<PrototypeRouteController>();

            if (_routeController == null)
            {
                throw new InvalidOperationException(
                    "PrototypeRouteController is required.");
            }

            _moduleSelection.CommandTargetPositionChanged += HandleCommandTargetChanged;

            _selectedBrigadeIds.Clear();
            _groupMoveResults.Clear();
            LadderRoutePreview = null;
            TraversalRoutePreview = null;

            var input = GetComponent<PrototypeBrigadeSelectionInput>();
            if (input == null)
                input = gameObject.AddComponent<PrototypeBrigadeSelectionInput>();
            input.Initialize(this, presenter.GetComponent<BastionView>());

            _turnPlanView.Clear();
            RefreshPlanView();
        }

        private void HandleCommandTargetChanged(
            BrigadeTraversalPosition? selectedPosition)
        {
            _groupMoveResults.Clear();
            RefreshRoutePreview();
        }

        public RoutePresentationState RefreshRoutePreview()
        {
            LadderRoutePreview = null;
            TraversalRoutePreview = null;
            if (_routeController == null)
            {
                throw new InvalidOperationException(
                    "Route controller is not initialized.");
            }

            if (_session == null ||
                _session.Cycle.Stage != TurnStage.Planning ||
                _selectedBrigadeIds.Count != 1 ||
                !CommandTargetPosition.HasValue ||
                _presenter.CurrentState?.BastionId != _session.Bastion.Id)
            {
                _routeController.ClearRoute();
                return null;
            }

            Guid brigadeId = SelectedBrigadeId.Value;
            var target = CommandTargetPosition.Value;
            if (target.EmptyCompartment.HasValue)
            {
                _routeController.ClearRoute();
                if (_session.Bastion.TryGetBrigadeTraversalPosition(brigadeId, out var from) &&
                    BrigadeTraversalRouteFinder.TryFindWithCompartments(_session.Bastion, from, target, out var route) &&
                    route.PhaseCount > 0)
                {
                    TraversalRoutePreview = route;
                    _routeController.ShowAddressedRoute(brigadeId, route);
                }
                return null;
            }

            Guid targetId = target.ModuleId.Value;
            if (targetId != Guid.Empty &&
                _session.Bastion.TryGetBrigadeTraversalPosition(brigadeId, out var source) &&
                BrigadeTraversalRouteFinder.TryFindForMovement(_session.Bastion, source,
                    target, out var candidate) &&
                candidate.Steps.Any(step => step.ModuleStep == null))
            {
                if (source.ModuleId.HasValue)
                {
                    var ordinary = _session.Bastion.FindModuleRoute(source.ModuleId.Value, targetId);
                    if (ordinary.IsSuccess && ordinary.Route.StepCount == candidate.PhaseCount)
                        return _routeController.ShowRouteForBrigade(brigadeId, targetId);
                }
                if (CargoShaftLadderPhaseRouter.TryFindToModule(_session.Bastion, source, targetId, out var ladder) &&
                    ladder.PhaseCount == candidate.PhaseCount)
                    LadderRoutePreview = ladder;
                else
                    TraversalRoutePreview = candidate;

                // Addressed movement uses a candidate preview, never a fake
                // module-only path. Preserve the earlier ladder-only view.
                if (candidate.Steps.Any(step => step.CompartmentStep != null))
                    _routeController.ShowAddressedRoute(brigadeId, candidate);
                else
                    _routeController.ClearRoute();
                return null;
            }
            return _routeController.ShowRouteForBrigade(brigadeId, targetId);
        }

        private void OnDestroy()
        {
            if (_moduleSelection != null)
            {
                _moduleSelection.CommandTargetPositionChanged -= HandleCommandTargetChanged;
            }
        }

        public void RefreshPlanView()
        {
            if (_session == null ||
                _turnPlanView == null ||
                _presenter == null ||
                _presenter.CurrentState == null)
            {
                throw new InvalidOperationException(
                    "Planning presentation is not initialized.");
            }

            _turnPlanView.Render(
                TurnPlanPresentationStateFactory.Capture(
                    _session.Draft,
                    _presenter.CurrentState));
        }

        public bool SelectBrigade(Guid brigadeId) => SelectBrigades(new[] { brigadeId });

        public bool CanSelectBrigade(Guid brigadeId) => IsPlanning &&
            _presenter?.CurrentState != null &&
            _presenter.CurrentState.BastionId == _session.Bastion.Id &&
            _presenter.CurrentState.TryGetBrigade(brigadeId, out var brigade) &&
            brigade.HasVisibleRepresentative &&
            _session.Cycle.ActiveBrigades.Any(participant => participant.BrigadeId == brigadeId);

        public bool SelectBrigades(IEnumerable<Guid> brigadeIds)
        {
            if (brigadeIds == null)
                throw new ArgumentNullException(nameof(brigadeIds));
            if (!IsPlanning)
                return false;

            var distinct = brigadeIds.Distinct().ToArray();
            if (distinct.Any(id => !CanSelectBrigade(id)))
                return false;

            _selectedBrigadeIds.Clear();
            _selectedBrigadeIds.AddRange(distinct);
            _groupMoveResults.Clear();
            SetStatus(distinct.Length == 0 ? UiTextKeys.SelectBrigade : UiTextKeys.BrigadeSelected);
            RefreshRoutePreview();
            return true;
        }

        public bool SelectMoveTarget(ModuleView target)
        {
            if (!IsPlanning || target == null || !target.IsBound ||
                _presenter.CurrentState?.BastionId != _session.Bastion.Id)
                return false;
            var view = _presenter.GetComponent<BastionView>();
            if (!view.TryGetModuleView(target.ModuleId, out var current) || current != target)
                return false;
            _moduleSelection.Select(target);
            return true;
        }

        public bool SelectMoveTarget(BrigadeTraversalPosition target)
        {
            if (!IsPlanning || !target.IsValid || _presenter.CurrentState?.BastionId != _session.Bastion.Id)
                return false;
            if (target.ModuleId.HasValue)
            {
                var view = _presenter.GetComponent<BastionView>();
                return view.TryGetModuleView(target.ModuleId.Value, out var module) && SelectMoveTarget(module);
            }
            if (!target.EmptyCompartment.HasValue)
                return false;
            var cell = target.EmptyCompartment.Value;
            return _session.Bastion.TryGetCompartment(cell, out var compartment) && compartment.IsEmpty &&
                _moduleSelection.SelectEmptyCompartment(cell);
        }

        public string CommandTargetLabel
        {
            get
            {
                var target = CommandTargetPosition;
                if (target?.EmptyCompartment is GridPosition cell)
                    return BastionTexts.Ui(UiTextKeys.TargetModule,
                        BastionTexts.Ui(UiTextKeys.EmptyCompartment), cell.X, cell.Deck);
                var module = _moduleSelection?.CommandTargetState;
                return module == null ? BastionTexts.Ui(UiTextKeys.TargetEmpty) :
                    BastionTexts.Ui(UiTextKeys.TargetModule, BastionTexts.ModuleName(module.NameLocalizationKey),
                        module.Position.X, module.Position.Deck);
            }
        }

        private RoutePlanningResult PlanMovement(Guid brigadeId, BrigadeTraversalPosition target) =>
            target.ModuleId.HasValue
                ? _session.TryPlanMovementRoute(brigadeId, target.ModuleId.Value, SelectedActionPhase)
                : _session.TryPlanTraversalRoute(brigadeId, target, SelectedActionPhase);

        public bool SelectActionPhase(int actionPhase)
        {
            if (_session == null ||
                _session.Cycle.Stage != TurnStage.Planning ||
                actionPhase < 1 ||
                actionPhase > _session.Cycle.ActionPhaseCount)
            {
                return false;
            }

            SelectedActionPhase = actionPhase;
            _groupMoveResults.Clear();
            return true;
        }

        /// <summary>
        /// Select a reachable example using the same planning path as manual input.
        /// This only selects the brigade, phase and target; no order is submitted.
        /// </summary>
        public bool TrySelectExampleMove()
        {
            if (_session == null || _session.Cycle.Stage != TurnStage.Planning ||
                _session.Draft.OrderCount != 0)
                return false;

            var view = _presenter.GetComponent<BastionView>();
            var layout = view.GetComponent<BastionGridLayout>();
            var snapshot = _presenter.CurrentState;
            // Prefer a supported floor-level door; never choose an example
            // that would require inventing an interior climb or hatch ladder.
            foreach (var passage in snapshot.Passages
                .OrderBy(item => item.IsHorizontal ? 0 : 1)
                .ThenBy(item => item.Boundary.CellA.Deck)
                .ThenBy(item => item.Boundary.CellA.X)
                .ThenBy(item => item.PassageId))
            {
                foreach (var brigade in snapshot.Brigades.Where(item =>
                    item.CurrentModuleId.HasValue && item.CurrentPersonnel > 0 && !item.IsDisbanded && !item.IsWorking &&
                    _session.Cycle.ActiveBrigades.Any(p => p.BrigadeId == item.BrigadeId))
                    .OrderBy(item => item.Number).ThenBy(item => item.BrigadeId))
                {
                    if (!view.TryGetBrigadeView(brigade.BrigadeId, out var mover) ||
                        !passage.ConnectsModule(mover.ModuleState.ModuleId))
                        continue;
                    Guid targetId = passage.SourceModuleId == mover.ModuleState.ModuleId
                        ? passage.TargetModuleId : passage.SourceModuleId;
                    if (!view.TryGetModuleView(targetId, out var target) ||
                        !BrigadeFloorPath.TryGetPassageCell(target.State, passage, out var accessCell))
                        continue;
                    Vector3 feet = layout.GetBrigadeFloorSlotLocal(target.State.Position,
                        target.State.Size, accessCell.Deck, 0, 1);
                    if (!BrigadeFloorPath.TryBuild(layout, mover.ModuleState, target.State, passage,
                        mover.FloorSlotLocal, feet, out _))
                        continue;

                    var route = RoutePresentationStateFactory.CaptureSearchResult(mover.ModuleState.ModuleId,
                        targetId, _session.Bastion.FindModuleRoute(mover.ModuleState.ModuleId, targetId));
                    if (!route.IsSuccess || route.StepCount != 1 || route.Steps[0].PassageId != passage.PassageId)
                        continue;

                    if (!SelectBrigade(brigade.BrigadeId) || !SelectActionPhase(1))
                        continue;
                    _moduleSelection.Select(target);
                    SetStatus(UiTextKeys.ExampleMoveReady);
                    return true;
                }
            }

            SetStatus(UiTextKeys.ExampleMoveUnavailable);
            return false;
        }

        public RoutePlanningResult TryPlanSelectedMove()
        {
            if (_session == null ||
                _moduleSelection == null ||
                _selectedBrigadeIds.Count != 1 ||
                !CommandTargetPosition.HasValue)
            {
                throw new InvalidOperationException(
                    "Select exactly one brigade and an internal target first.");
            }

            RoutePlanningResult result = PlanMovement(SelectedBrigadeId.Value, CommandTargetPosition.Value);

            if (result.IsSuccess)
            {
                SetStatus(UiTextKeys.MoveAdded, SelectedActionPhase);
                RefreshPlanView();
            }
            else
            {
                _statusKey = UiTextKeys.MoveRejected;
                _statusArguments = Array.Empty<object>();
                _statusFailure = result.FailureReason;
            }

            return result;
        }

        public IReadOnlyList<(Guid BrigadeId, RoutePlanningResult Result)> TryPlanSelectedMoves()
        {
            if (!IsPlanning || _selectedBrigadeIds.Count == 0 || !CommandTargetPosition.HasValue)
                throw new InvalidOperationException("Select brigades and an internal target during planning.");

            _groupMoveResults.Clear();
            var target = CommandTargetPosition.Value;
            foreach (Guid brigadeId in _selectedBrigadeIds)
                _groupMoveResults.Add((brigadeId, PlanMovement(brigadeId, target)));

            // Each brigade has an authoritative, independent planning result.
            // A rejected order must not suppress another brigade's valid order.
            var failed = _groupMoveResults.FirstOrDefault(entry => !entry.Result.IsSuccess);
            if (_groupMoveResults.Any(entry => !entry.Result.IsSuccess))
            {
                _statusKey = UiTextKeys.MoveRejected;
                _statusArguments = Array.Empty<object>();
                _statusFailure = failed.Result.FailureReason;
            }
            else
                SetStatus(UiTextKeys.MoveAdded, SelectedActionPhase);
            RefreshPlanView();
            return _groupMoveResults.ToArray();
        }

        public int CancelSelectedLadderRoutes()
        {
            if (!IsPlanning)
                return 0;
            int cancelled = 0;
            foreach (Guid brigadeId in _selectedBrigadeIds)
                if (_session.TryCancelTraversalRoute(brigadeId))
                    cancelled++;
            if (cancelled > 0)
            {
                _groupMoveResults.Clear();
                RefreshPlanView();
                RefreshRoutePreview();
                SetStatus(UiTextKeys.LadderRoutesCancelled, cancelled);
            }
            return cancelled;
        }

        public TurnPlanningConfirmationResult ConfirmCurrentPlan()
        {
            if (_session == null)
            {
                throw new InvalidOperationException("Turn session is not initialized.");
            }

            TurnPlanningConfirmationResult result = _session.ConfirmPlanning();

            SetStatus(result.IsSuccess ? UiTextKeys.TurnConfirmed : UiTextKeys.TurnConfirmFailed);

            return result;
        }

        public PhaseResolutionResult ResolveActivePhase()
        {
            if (_session == null || _presenter == null || _session.Cycle.Stage != TurnStage.ActionResolution)
            {
                throw new InvalidOperationException("Action resolution is not active.");
            }

            PhaseResolutionResult result = _session.ResolveCurrentPhase();

            // Keep the phase's module labels even if a later refresh removes a module.
            _turnPlanView.RecordPhase(new PhaseJournalPresentationState(
                result, _session.ConfirmedPlan, _presenter.CurrentState));

            // Simulation уже изменилась.
            // Создаём новый снимок для Presentation.
            _presenter.PresentResolvedPhase(result, _session.ConfirmedPlan);

            // Технический маршрут был построен из старого
            // положения бригады и теперь может быть неверным.
            PrototypeRouteController routes = FindAnyObjectByType<PrototypeRouteController>();

            routes?.ClearRoute();
            LadderRoutePreview = null;
            TraversalRoutePreview = null;

            SetStatus(
                UiTextKeys.TurnPhaseResolved,
                result.ActionPhase,
                result.CommittedOrderCount,
                result.ModuleWorkTickCount);

            return result;
        }

        private void SetStatus(string key, params object[] arguments)
        {
            _statusKey = key;
            _statusArguments = arguments;
            _statusFailure = null;
        }
        
        public TurnTransitionResult StartNextTurn()
        {
            if (_session == null)
            {
                throw new InvalidOperationException("Turn session is not initialized.");
            }

            TurnTransitionResult result = _session.BeginNextTurn();

            if (!result.IsSuccess)
            {
                SetStatus(UiTextKeys.TurnNextTurnFailed);
                return result;
            }

            _selectedBrigadeIds.Clear();
            _groupMoveResults.Clear();
            SelectedActionPhase = 1;
            _scrollPosition = Vector2.zero;

            _moduleSelection.ClearSelection();
            LadderRoutePreview = null;
            TraversalRoutePreview = null;

            // Новый TurnPlanDraft: обновляем временную шкалу.
            RefreshPlanView();

            SetStatus(
                UiTextKeys.TurnNextTurnStarted,
                result.CurrentTurnNumber);

            return result;
        }

        public readonly struct BrigadeRosterEntry
        {
            public BrigadePresentationState State { get; }
            public BrigadeVisualActivity Activity { get; }
            public bool CanSelect { get; }

            internal BrigadeRosterEntry(BrigadePresentationState state, BrigadeVisualActivity activity, bool canSelect)
            {
                State = state;
                Activity = activity;
                CanSelect = canSelect;
            }

            public string Title => BastionTexts.Ui(UiTextKeys.BrigadeButton, State.Number,
                string.IsNullOrWhiteSpace(State.Nickname) ? BastionTexts.EnumLabel(State.Type) : State.Nickname);
            public string StatusLabel => BastionTexts.EnumLabel(Activity);
            public string PersonnelLabel => BastionTexts.Ui(UiTextKeys.BrigadeRosterPersonnel,
                State.CurrentPersonnel, State.MaximumUsefulPersonnel);
            public string InjuryLabel => BastionTexts.Ui(UiTextKeys.BrigadeRosterInjuries,
                State.HealthyPersonnel, State.LightlyWoundedPersonnel, State.SeverelyWoundedPersonnel);
        }

        internal bool OwnsCurrentPresentation(BastionPresentationState snapshot) =>
            _session != null && snapshot != null &&
            ReferenceEquals(snapshot, _presenter?.CurrentState) && snapshot.BastionId == _session.Bastion.Id;

        public IReadOnlyList<BrigadeRosterEntry> CaptureBrigadeRoster()
        {
            var snapshot = _presenter?.CurrentState;
            if (!OwnsCurrentPresentation(snapshot))
                return Array.Empty<BrigadeRosterEntry>();

            var view = _presenter.GetComponent<BastionView>();
            return Array.AsReadOnly(snapshot.Brigades.OrderBy(item => item.Number).ThenBy(item => item.BrigadeId)
                .Select(state =>
                {
                    bool playing = view != null && view.TryGetBrigadeView(state.BrigadeId, out var brigadeView) &&
                        ReferenceEquals(brigadeView.State, state) && brigadeView.IsAnimatingMovement;
                    return new BrigadeRosterEntry(state, state.GetVisualActivity(playing), CanSelectBrigade(state.BrigadeId));
                }).ToArray());
        }

        private Guid? DrawBrigadeRoster()
        {
            Guid? hover = null;
            bool repaint = Event.current.type == EventType.Repaint;
            GUILayout.Space(8);
            GUILayout.Label(BastionTexts.Ui(UiTextKeys.BrigadeLabel));
            var wrappedLabel = new GUIStyle(GUI.skin.label) { wordWrap = true };
            var wrappedButton = new GUIStyle(GUI.skin.button) { wordWrap = true };
            foreach (var entry in CaptureBrigadeRoster())
            {
                GUILayout.BeginVertical();
                string marker = entry.State.HasVisibleRepresentative &&
                    _selectedBrigadeIds.Contains(entry.State.BrigadeId) ? "> " : string.Empty;
                string heading = marker + entry.Title;
                if (entry.CanSelect)
                {
                    if (GUILayout.Button(heading, wrappedButton))
                        SelectBrigade(entry.State.BrigadeId);
                }
                else
                    GUILayout.Label(heading, wrappedLabel);

                // Status accents belong in the command panel, never in the
                // sprite renderer of the physical representative.
                Color previous = GUI.contentColor;
                try
                {
                    switch (entry.Activity)
                    {
                        case BrigadeVisualActivity.Moving:
                            GUI.contentColor = new Color(0.55f, 0.80f, 1f);
                            break;
                        case BrigadeVisualActivity.Working:
                            GUI.contentColor = new Color(0.60f, 0.86f, 0.65f);
                            break;
                        case BrigadeVisualActivity.WorkSuspended:
                        case BrigadeVisualActivity.NoWorkCapablePersonnel:
                            GUI.contentColor = new Color(1f, 0.78f, 0.44f);
                            break;
                        case BrigadeVisualActivity.Unavailable:
                            GUI.contentColor = new Color(0.95f, 0.52f, 0.50f);
                            break;
                    }
                    GUILayout.Label(entry.StatusLabel + " | " + entry.PersonnelLabel, wrappedLabel);
                }
                finally
                {
                    GUI.contentColor = previous;
                }

                if (entry.State.LightlyWoundedPersonnel > 0 || entry.State.SeverelyWoundedPersonnel > 0)
                    GUILayout.Label(entry.InjuryLabel, wrappedLabel);
                GUILayout.EndVertical();

                // The whole row is a preview target, including status/wounds,
                // but only its existing button can actually select the brigade.
                if (repaint && entry.State.HasVisibleRepresentative &&
                    GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    hover = entry.State.BrigadeId;
                GUILayout.Space(4);
            }
            return hover;
        }

        // Finish the scroll view before accepting a row hit. A row outside
        // the clipped viewport (e.g. behind the panel after scrolling) is
        // never hoverable. The two pointer positions are in their own GUI scopes.
        private static void FinishPlanningPanel(PrototypeBrigadeSelectionInput input,
            bool repaint, bool pointerInPanel, Guid? hovered)
        {
            GUILayout.EndScrollView();
            if (repaint && input != null)
            {
                Rect viewport = GUILayoutUtility.GetLastRect();
                input.TrySetRosterHover(pointerInPanel && viewport.Contains(Event.current.mousePosition)
                    ? hovered : null);
            }
            GUILayout.EndArea();
        }

        private void OnDisable()
        {
            GetComponent<PrototypeBrigadeSelectionInput>()?.TrySetRosterHover(null);
        }

        // Shared with camera framing so the right-side planning panel does not
        // cover the fitted bastion. Keep narrow Game windows usable.
        internal static float PanelWidth(float screenWidth) =>
            Mathf.Min(340f, Mathf.Max(0f, screenWidth * 0.4f - 10f));

        internal static float ReservedRightFraction(float screenWidth) =>
            Mathf.Min(0.4f, (PanelWidth(screenWidth) + 10f) / Mathf.Max(1f, screenWidth));

        private void OnGUI()
        {
            var brigadeInput = GetComponent<PrototypeBrigadeSelectionInput>();
            if (_session == null || !BastionTexts.IsReady || GameInput.Blocked)
            {
                brigadeInput?.TrySetRosterHover(null);
                return;
            }
            bool repaint = Event.current.type == EventType.Repaint;

            float panelWidth = PanelWidth(Screen.width);
            float x = Mathf.Max(0f, Screen.width - panelWidth - 10f);
            float panelHeight = Mathf.Clamp(
                Screen.height - 20f, 200f, 610f);

            var panelRect = new Rect(x, 10f, panelWidth, panelHeight);
            bool pointerInPanel = panelRect.Contains(Event.current.mousePosition);
            GUILayout.BeginArea(panelRect, GUI.skin.box);

            _scrollPosition = GUILayout.BeginScrollView(_scrollPosition);

            GUILayout.BeginHorizontal();

            foreach (Locale locale in
                    LocalizationSettings.AvailableLocales.Locales)
            {
                string languageCode = locale.Identifier.Code;

                if (GUILayout.Button(
                        languageCode.ToUpperInvariant()))
                {
                    BastionTexts.TrySetLanguage(languageCode);
                }
            }

            GUILayout.EndHorizontal();

            GUILayout.Label(BastionTexts.Ui(
                UiTextKeys.TurnHeader,
                _session.Cycle.TurnNumber));

            if (GUILayout.Button(BastionTexts.Ui(UiTextKeys.FitCamera)))
                FindAnyObjectByType<PrototypeCameraController>()?.FitBastionToScreen();
            var bastion = _presenter.GetComponent<BastionView>();
            if (GUILayout.Button(BastionTexts.Ui(bastion.ShowCargoShaftCutaway ? "op.liftDoors" : "op.liftShaft")))
                bastion.SetCargoShaftCutaway(!bastion.ShowCargoShaftCutaway);

            if (brigadeInput != null)
            {
                bool enabled = GUILayout.Toggle(brigadeInput.BrigadeHighlightsEnabled,
                    BastionTexts.Ui(UiTextKeys.BrigadeHighlights));
                if (enabled != brigadeInput.BrigadeHighlightsEnabled)
                    brigadeInput.SetBrigadeHighlightsEnabled(enabled);
            }

            if (_session.Cycle.Stage != TurnStage.Planning)
            {
                if (_session.Cycle.Stage == TurnStage.ActionResolution)
                {
                    GUILayout.Label(BastionTexts.Ui(
                        UiTextKeys.TurnCurrentPhase,
                        _session.Cycle.CurrentActionPhase.Value));

                    GUILayout.Space(8);

                    if (GUILayout.Button(
                            BastionTexts.Ui(UiTextKeys.TurnResolvePhase)))
                    {
                        ResolveActivePhase();
                    }
                }
                else if (_session.Cycle.Stage == TurnStage.TurnEnd)
                {
                    GUILayout.Label(
                        BastionTexts.Ui(UiTextKeys.TurnEnd));

                    GUILayout.Space(8);

                    if (GUILayout.Button(
                            BastionTexts.Ui(UiTextKeys.TurnNextTurn)))
                    {
                        StartNextTurn();
                    }
                }

                Guid? hovered = DrawBrigadeRoster();
                GUILayout.Space(8);
                GUILayout.Label(LastStatus);

                GUILayout.Space(12);
                _turnPlanView?.DrawJournal();
                _turnPlanView?.DrawTimeline();

                FinishPlanningPanel(brigadeInput, repaint, pointerInPanel, hovered);
                return;
            }

            GUILayout.Label(BastionTexts.Ui(UiTextKeys.PlanningTitle));
            if (_session.Draft.OrderCount == 0 &&
                GUILayout.Button(BastionTexts.Ui(UiTextKeys.SelectExampleMove)))
                TrySelectExampleMove();

            Guid? planningHover = DrawBrigadeRoster();

            GUILayout.Space(8);
            GUILayout.Label(BastionTexts.Ui(UiTextKeys.ActionPhaseLabel));
            GUILayout.BeginHorizontal();

            for (int phase = 1;
                 phase <= _session.Cycle.ActionPhaseCount;
                 phase++)
            {
                string label = phase == SelectedActionPhase
                    ? $"[{phase}]"
                    : phase.ToString();

                if (GUILayout.Button(label))
                    SelectActionPhase(phase);
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(8);

            GUILayout.Label(CommandTargetLabel);

            if (LadderRoutePreview != null)
                GUILayout.Label(BastionTexts.Ui(UiTextKeys.LadderRoutePreview, LadderRoutePreview.PhaseCount));
            else if (TraversalRoutePreview != null)
                GUILayout.Label(BastionTexts.Ui(UiTextKeys.TraversalRoutePreview, TraversalRoutePreview.PhaseCount));

            if (GUILayout.Button(BastionTexts.Ui(UiTextKeys.PlanMove)))
            {
                if (!SelectedBrigadeId.HasValue)
                    SetStatus(UiTextKeys.SelectBrigade);
                else if (!CommandTargetPosition.HasValue)
                    SetStatus(UiTextKeys.SelectTarget);
                else if (_selectedBrigadeIds.Count == 1)
                    TryPlanSelectedMove();
                else
                    TryPlanSelectedMoves();
            }

            if (_selectedBrigadeIds.Any(id =>
                _session.TryGetTraversalRoutePlan(id, out var plan) && plan.IsActive) &&
                GUILayout.Button(BastionTexts.Ui(UiTextKeys.CancelLadderRoutes)))
                CancelSelectedLadderRoutes();

            GUILayout.Space(8);

            if (GUILayout.Button(
                    BastionTexts.Ui(UiTextKeys.TurnConfirmPlan)))
            {
                ConfirmCurrentPlan();
            }
            GUILayout.Label(BastionTexts.Ui(
                UiTextKeys.OrderCount,
                _session.Draft.OrderCount));
            GUILayout.Label(LastStatus);
            foreach (var entry in _groupMoveResults)
            {
                if (!_session.Bastion.TryGetBrigade(entry.BrigadeId, out var brigade))
                    continue;
                string nickname = string.IsNullOrWhiteSpace(brigade.Nickname)
                    ? BastionTexts.EnumLabel(brigade.Type) : brigade.Nickname;
                string outcome = entry.Result.IsSuccess
                    ? BastionTexts.Ui(UiTextKeys.MoveAdded, SelectedActionPhase)
                    : BastionTexts.Ui(UiTextKeys.MoveRejected, BastionTexts.EnumLabel(entry.Result.FailureReason));
                GUILayout.Label(BastionTexts.Ui(UiTextKeys.BrigadeButton, brigade.Number, nickname) + ": " + outcome);
            }
            GUILayout.Space(12);
            _turnPlanView?.DrawTimeline();

            FinishPlanningPanel(brigadeInput, repaint, pointerInPanel, planningHover);
        }
    }
}
