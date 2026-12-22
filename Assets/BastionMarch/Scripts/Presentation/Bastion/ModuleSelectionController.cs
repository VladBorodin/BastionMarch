using System;
using BastionMarch.Presentation.Bastions.State;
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
        private Guid? _commandTargetId;
        public ModulePresentationState CommandTargetState =>
            _commandTargetId.HasValue && _bastionView != null &&
            _bastionView.TryGetModuleView(_commandTargetId.Value, out var target)
                ? target.State : null;

        public event Action<ModulePresentationState> CommandTargetChanged;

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
            if (_commandTargetId == moduleView.ModuleId)
                return;
            _commandTargetId = moduleView.ModuleId;
            CommandTargetChanged?.Invoke(CommandTargetState);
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
            if (!_commandTargetId.HasValue)
                return;
            _commandTargetId = null;
            CommandTargetChanged?.Invoke(null);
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

            if (_commandTargetId.HasValue)
            {
                var target = CommandTargetState;
                if (target == null)
                    _commandTargetId = null;
                CommandTargetChanged?.Invoke(target);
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