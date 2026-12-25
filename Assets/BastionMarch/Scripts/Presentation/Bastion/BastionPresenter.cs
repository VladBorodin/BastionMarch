using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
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
            var ladderMovements = ProjectCompletedLadderMovements(CurrentState, state, result, plan);
            var compartmentMovements = ProjectCompletedCompartmentMovements(CurrentState, state, result, plan);
            CurrentState = state;

            _view.Render(state, movements, ladderMovements, compartmentMovements);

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

        // An addressed step has no installed passage ID, including a climb
        // inside one shaft. Carry its immutable, committed geometry separately
        // instead of manufacturing a module passage for the view.
        private static IReadOnlyDictionary<Guid, CargoShaftLadderPhaseStep> ProjectCompletedLadderMovements(
            BastionPresentationState before, BastionPresentationState after,
            PhaseResolutionResult result, ConfirmedTurnPlan plan)
        {
            if (result == null || before == null || before.BastionId != after.BastionId)
                return null;

            var orders = plan.Orders.OfType<MoveBrigadeOnLadderOrder>().ToDictionary(order => order.OrderId);
            var movements = new Dictionary<Guid, CargoShaftLadderPhaseStep>();
            foreach (var entry in result.OrderEntries)
            {
                if (!entry.WasCommitted || entry.OutcomeKind != OrderExecutionOutcomeKind.Completed ||
                    !orders.TryGetValue(entry.OrderId, out var move) ||
                    !plan.PhaseReservations.Any(reservation => reservation.OrderId == move.OrderId &&
                        reservation.BrigadeId == move.BrigadeId && reservation.ActionPhase == result.ActionPhase))
                    continue;

                var step = move.Step;
                if (!before.TryGetBrigade(move.BrigadeId, out var source) ||
                    !MatchesPosition(source, step.From) ||
                    !after.TryGetBrigade(move.BrigadeId, out var target) ||
                    !MatchesPosition(target, step.To) ||
                    !HasStableFootprint(before, after, step.Entry.Address.ShaftModuleId, out var shaft) ||
                    shaft.Type != ModuleType.CargoShaft || shaft.Size.Width != 1 ||
                    !ContainsCell(shaft, step.Entry.ShaftCell) || !ContainsCell(shaft, step.Exit.ShaftCell) ||
                    !HasStableRoomEndpoint(before, after, step.From, step.Entry) ||
                    !HasStableRoomEndpoint(before, after, step.To, step.Exit))
                    continue;

                movements[move.BrigadeId] = step;
            }

            return movements;
        }

        private static IReadOnlyDictionary<Guid, CompartmentPhaseStep> ProjectCompletedCompartmentMovements(
            BastionPresentationState before, BastionPresentationState after,
            PhaseResolutionResult result, ConfirmedTurnPlan plan)
        {
            if (result == null || before == null || before.BastionId != after.BastionId)
                return null;

            var orders = plan.Orders.OfType<MoveBrigadeThroughCompartmentOrder>().ToDictionary(order => order.OrderId);
            var movements = new Dictionary<Guid, CompartmentPhaseStep>();
            foreach (var entry in result.OrderEntries)
            {
                if (!entry.WasCommitted || entry.OutcomeKind != OrderExecutionOutcomeKind.Completed ||
                    !orders.TryGetValue(entry.OrderId, out var move) ||
                    !plan.PhaseReservations.Any(reservation => reservation.OrderId == move.OrderId &&
                        reservation.BrigadeId == move.BrigadeId && reservation.ActionPhase == result.ActionPhase))
                    continue;

                var step = move.Step;
                var sourceCell = step.PathCells[0];
                var targetCell = step.PathCells[step.PathCells.Count - 1];
                if (!before.TryGetBrigade(move.BrigadeId, out var source) || !MatchesPosition(source, step.From) ||
                    !after.TryGetBrigade(move.BrigadeId, out var target) || !MatchesPosition(target, step.To) ||
                    !HasStableCompartmentEndpoint(before, after, step.From, sourceCell) ||
                    !HasStableCompartmentEndpoint(before, after, step.To, targetCell))
                    continue;

                if (step.DoorId.HasValue)
                {
                    if (!before.TryGetCompartmentDoor(step.DoorId.Value, out var oldDoor) ||
                        !after.TryGetCompartmentDoor(step.DoorId.Value, out var door) ||
                        !oldDoor.Boundary.Equals(door.Boundary) ||
                        !oldDoor.AllowsTraversal(sourceCell, targetCell) || !door.AllowsTraversal(sourceCell, targetCell))
                        continue;
                }
                else if (!step.ShaftModuleId.HasValue || step.PathCells.Count != 3 ||
                    !HasStableFootprint(before, after, step.ShaftModuleId.Value, out var shaft) ||
                    shaft.Type != ModuleType.CargoShaft || shaft.Size.Width != 1 ||
                    !ContainsCell(shaft, step.PathCells[1]))
                    continue;

                movements[move.BrigadeId] = step;
            }

            return movements;
        }

        private static bool MatchesPosition(BrigadePresentationState state, BrigadeTraversalPosition position) =>
            !state.IsDisbanded && state.CurrentPersonnel > 0 &&
            state.CurrentModuleId == position.ModuleId &&
            Nullable.Equals(state.LadderLanding, position.LadderLanding) &&
            Nullable.Equals(state.EmptyCompartment, position.EmptyCompartment);

        private static bool HasStableFootprint(BastionPresentationState before, BastionPresentationState after,
            Guid moduleId, out ModulePresentationState module)
        {
            module = null;
            return before.TryGetModule(moduleId, out var previous) &&
                after.TryGetModule(moduleId, out module) &&
                previous.Type == module.Type && previous.Position.Equals(module.Position) &&
                previous.Size.Equals(module.Size);
        }

        private static bool ContainsCell(ModulePresentationState module, GridPosition cell) =>
            cell.X >= module.Position.X && cell.X < module.Position.X + module.Size.Width &&
            cell.Deck >= module.Position.Deck && cell.Deck < module.Position.Deck + module.Size.Height;

        private static bool HasStableRoomEndpoint(BastionPresentationState before, BastionPresentationState after,
            BrigadeTraversalPosition position, CargoShaftLanding landing) =>
            position.LadderLanding.HasValue ||
            HasStableCompartmentEndpoint(before, after, position, landing.AdjacentCell);

        private static bool HasStableCompartmentEndpoint(BastionPresentationState before,
            BastionPresentationState after, BrigadeTraversalPosition position, GridPosition cell)
        {
            if (position.EmptyCompartment.HasValue)
                return position.EmptyCompartment.Value.Equals(cell) &&
                    before.TryGetCompartment(cell, out var oldCompartment) && oldCompartment.IsEmpty &&
                    after.TryGetCompartment(cell, out var compartment) && compartment.IsEmpty;
            return position.ModuleId.HasValue &&
                HasStableFootprint(before, after, position.ModuleId.Value, out var room) &&
                room.Type != ModuleType.CargoShaft && room.Size.Height == 1 && ContainsCell(room, cell);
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