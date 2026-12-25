using System;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Управляет выбором одного ModuleView.
    ///
    /// Наружу передаёт неизменяемый снимок,
    /// а не ModuleInstance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModuleSelectionController
        : MonoBehaviour
    {
        [SerializeField]
        private BastionView _bastionView;

        public ModuleView SelectedView
        {
            get;
            private set;
        }

        public ModulePresentationState SelectedState =>
            SelectedView != null
                ? SelectedView.State
                : null;

        // A left-click inspection is not a movement destination. Explicit
        // command selection (including right-click) has its own identity.
        private BrigadeTraversalPosition? _commandTarget;
        private Guid? _commandBastionId;

        public BrigadeTraversalPosition? CommandTargetPosition
        {
            get
            {
                if (!_commandTarget.HasValue || _bastionView == null || !_bastionView.IsBound ||
                    _commandBastionId != _bastionView.State.BastionId)
                    return null;
                var target = _commandTarget.Value;
                if (target.ModuleId.HasValue)
                    return _bastionView.TryGetModuleView(target.ModuleId.Value, out _) ? _commandTarget : null;
                return target.EmptyCompartment.HasValue &&
                    _bastionView.State.TryGetCompartment(target.EmptyCompartment.Value, out var compartment) &&
                    compartment.IsEmpty ? _commandTarget : null;
            }
        }

        // Compatibility with module-only consumers. Empty cells deliberately
        // have no ModulePresentationState or fabricated equipment identity.
        public ModulePresentationState CommandTargetState =>
            CommandTargetPosition?.ModuleId is Guid moduleId &&
            _bastionView.TryGetModuleView(moduleId, out var target) ? target.State : null;

        public event Action<ModulePresentationState> CommandTargetChanged;
        public event Action<BrigadeTraversalPosition?> CommandTargetPositionChanged;

        public event Action<ModulePresentationState>
            SelectionChanged;

        private void Reset()
        {
            ResolveBastionView();
        }

        private void Awake()
        {
            ResolveBastionView();
        }

        private void OnEnable()
        {
            if (_bastionView == null)
            {
                return;
            }

            _bastionView.ModuleClicked +=
                HandleModuleClicked;

            _bastionView.StateRendered +=
                HandleStateRendered;
        }

        private void OnDisable()
        {
            if (_bastionView == null)
            {
                return;
            }

            _bastionView.ModuleClicked -=
                HandleModuleClicked;

            _bastionView.StateRendered -=
                HandleStateRendered;
        }

        public void Select(ModuleView moduleView)
        {
            Inspect(moduleView);
            SetCommandTarget(BrigadeTraversalPosition.InModule(moduleView.ModuleId));
        }

        public bool SelectEmptyCompartment(GridPosition cell)
        {
            if (_bastionView == null || !_bastionView.IsBound ||
                !_bastionView.State.TryGetCompartment(cell, out var compartment) || !compartment.IsEmpty)
                return false;

            ClearInspection();
            SetCommandTarget(BrigadeTraversalPosition.InEmptyCompartment(cell));
            return true;
        }

        private void SetCommandTarget(BrigadeTraversalPosition target)
        {
            Guid? bastionId = _bastionView?.State?.BastionId;
            if (Nullable.Equals(_commandTarget, (BrigadeTraversalPosition?)target) && _commandBastionId == bastionId)
                return;
            _commandTarget = target;
            _commandBastionId = bastionId;
            NotifyCommandTargetChanged();
        }

        private void NotifyCommandTargetChanged()
        {
            CommandTargetChanged?.Invoke(CommandTargetState);
            CommandTargetPositionChanged?.Invoke(CommandTargetPosition);
        }

        private void ClearCommandTarget()
        {
            if (!_commandTarget.HasValue)
                return;
            _commandTarget = null;
            _commandBastionId = null;
            NotifyCommandTargetChanged();
        }

        private void Inspect(ModuleView moduleView)
        {
            if (moduleView == null)
                throw new ArgumentNullException(nameof(moduleView));
            if (SelectedView == moduleView)
                return;

            if (SelectedView != null)
                SelectedView.SetSelected(false);
            SelectedView = moduleView;
            SelectedView.SetSelected(true);
            SelectionChanged?.Invoke(SelectedState);
        }

        private void ClearInspection()
        {
            if (SelectedView == null)
                return;
            SelectedView.SetSelected(false);
            SelectedView = null;
            SelectionChanged?.Invoke(null);
        }

        public void ClearSelection()
        {
            ClearInspection();
            ClearCommandTarget();
        }

        private void HandleModuleClicked(ModuleView moduleView)
        {
            Inspect(moduleView);
        }

        private void HandleStateRendered(BastionPresentationState state)
        {
            if (state == null)
            {
                ClearSelection();
                return;
            }

            if (SelectedView != null)
            {
                if (!_bastionView.TryGetModuleView(SelectedView.ModuleId, out var currentView))
                    ClearInspection();
                else
                {
                    if (!ReferenceEquals(SelectedView, currentView))
                    {
                        SelectedView.SetSelected(false);
                        SelectedView = currentView;
                        SelectedView.SetSelected(true);
                    }
                    SelectionChanged?.Invoke(SelectedState);
                }
            }

            if (_commandTarget.HasValue)
            {
                if (!CommandTargetPosition.HasValue)
                    ClearCommandTarget();
                else
                    NotifyCommandTargetChanged();
            }
        }

        private void ResolveBastionView()
        {
            if (_bastionView != null)
            {
                return;
            }

            Transform prototypeRoot =
                transform.parent != null
                    ? transform.parent.parent
                    : null;

            if (prototypeRoot != null)
            {
                _bastionView =
                    prototypeRoot
                        .GetComponentInChildren<
                            BastionView>(
                                includeInactive: true);
            }
        }
    }
}