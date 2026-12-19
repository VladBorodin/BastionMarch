using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using UnityEngine;

namespace BastionMarch.Presentation.Bastions
{
    /// <summary>
    /// Соединяет изменяемую модель Simulation
    /// с неизменяемыми снимками Presentation.
    ///
    /// View не получает прямую ссылку на Bastion.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BastionPresenter : MonoBehaviour
    {
        [SerializeField]
        private BastionView _view;

        public Bastion SourceBastion
        {
            get;
            private set;
        }

        public BastionPresentationState CurrentState
        {
            get;
            private set;
        }

        public bool IsInitialized =>
            SourceBastion != null;

        public event Action<BastionPresentationState>
            StatePresented;

        private void Reset()
        {
            ResolveView();
        }

        private void Awake()
        {
            ResolveView();
        }

        public void Initialize(
            Bastion bastion)
        {
            SourceBastion = bastion ??
                throw new ArgumentNullException(
                    nameof(bastion));

            RefreshPresentation();
        }

        /// <summary>
        /// Создаёт новый снимок текущей Simulation
        /// и передаёт его во View.
        /// </summary>
        public void RefreshPresentation() => Present(null, null);

        // Only a committed move from the resolved phase may initiate a step animation.
        public void PresentResolvedPhase(PhaseResolutionResult result, ConfirmedTurnPlan plan)
        {
            if (result == null)
                throw new ArgumentNullException(nameof(result));
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (result.TurnNumber != plan.TurnNumber ||
                result.ActionPhase < 1 || result.ActionPhase > plan.ActionPhaseCount)
                throw new ArgumentException("Phase result does not belong to the supplied plan.", nameof(plan));

            Present(result, plan);
        }

        private void Present(PhaseResolutionResult result, ConfirmedTurnPlan plan)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException(
                    "BastionPresenter must be initialized before refresh.");
            }

            BastionPresentationState state =
                BastionPresentationStateFactory.Capture(
                    SourceBastion);

            var movements = ProjectCompletedMovements(CurrentState, state, result, plan);
            CurrentState = state;

            _view.Render(state, movements);

            StatePresented?.Invoke(state);
        }

        private static IReadOnlyDictionary<Guid, PassagePresentationState> ProjectCompletedMovements(
            BastionPresentationState before, BastionPresentationState after,
            PhaseResolutionResult result, ConfirmedTurnPlan plan)
        {
            if (result == null || before == null || before.BastionId != after.BastionId)
                return null;

            var orders = plan.Orders.OfType<MoveBrigadeOrder>().ToDictionary(order => order.OrderId);
            var movements = new Dictionary<Guid, PassagePresentationState>();
            foreach (var entry in result.OrderEntries)
            {
                if (!entry.WasCommitted || entry.OutcomeKind != OrderExecutionOutcomeKind.Completed ||
                    !orders.TryGetValue(entry.OrderId, out var move))
                    continue;

                // Both snapshots must corroborate the move and its unchanged geometry.
                // Otherwise ordinary snapshot placement is safer than an invented trajectory.
                if (!before.TryGetBrigade(move.BrigadeId, out var source) ||
                    source.CurrentModuleId != move.SourceModuleId ||
                    source.IsDisbanded || source.CurrentPersonnel <= 0 ||
                    !after.TryGetBrigade(move.BrigadeId, out var target) ||
                    target.CurrentModuleId != move.TargetModuleId ||
                    target.IsDisbanded || target.CurrentPersonnel <= 0 ||
                    !before.TryGetPassage(move.PassageId, out var previous) ||
                    !after.TryGetPassage(move.PassageId, out var passage) ||
                    !passage.ConnectsModule(move.SourceModuleId) ||
                    !passage.ConnectsModule(move.TargetModuleId) ||
                    !previous.ConnectsModule(move.SourceModuleId) ||
                    !previous.ConnectsModule(move.TargetModuleId) ||
                    !previous.Boundary.Equals(passage.Boundary) ||
                    previous.StartOffset != passage.StartOffset ||
                    previous.EndOffset != passage.EndOffset)
                    continue;

                movements[move.BrigadeId] = passage;
            }

            return movements;
        }

        public void Clear()
        {
            _view.Clear();

            SourceBastion = null;
            CurrentState = null;
        }

        private void ResolveView()
        {
            if (_view == null)
            {
                _view =
                    GetComponent<BastionView>();
            }

            if (_view == null)
            {
                throw new InvalidOperationException(
                    "BastionPresenter requires BastionView " +
                    "on the same GameObject.");
            }
        }
    }
}