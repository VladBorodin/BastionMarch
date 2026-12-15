using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;

namespace BastionMarch.Simulation.Turns
{
    // Owns route bookkeeping, not the turn clock or execution of movement.
    // The session supplies the current plan and its existing authority token.
    internal sealed class SessionRouteSchedule
    {
        private readonly Dictionary<Guid, BrigadeRoutePlan> _routePlans =
            new Dictionary<Guid, BrigadeRoutePlan>();

        private readonly Dictionary<Guid, MoveBrigadeOrder> _scheduledRouteMoves =
            new Dictionary<Guid, MoveBrigadeOrder>();

        internal IReadOnlyList<BrigadeRoutePlan> RoutePlans =>
            _routePlans.Values
                .OrderBy(plan => plan.BrigadeId)
                .ToArray();

        internal bool TryGetRoutePlan(
            Guid brigadeId,
            out BrigadeRoutePlan routePlan)
        {
            return _routePlans.TryGetValue(brigadeId, out routePlan);
        }

        internal RoutePlanningResult TryPlanRoute(
            Bastion bastion, TurnCycle cycle, TurnPlanDraft draft, object authority,
            Guid brigadeId,
            Guid targetModuleId,
            int startActionPhase)
        {
            RoutePlanningResult Reject(MovePlanningFailureReason reason)
            {
                return RoutePlanningResult.Rejected(reason);
            }

            if (cycle.Stage != TurnStage.Planning)
                return Reject(MovePlanningFailureReason.PlanningNotActive);

            if (startActionPhase < 1 ||
                startActionPhase > cycle.ActionPhaseCount)
            {
                return Reject(
                    MovePlanningFailureReason.ActionPhaseOutOfRange);
            }

            if (!cycle.ActiveBrigades.Any(p => p.BrigadeId == brigadeId))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeNotParticipant);
            }

            if (!bastion.TryGetBrigade(brigadeId, out Brigade brigade) ||
                brigade.IsDisbanded)
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeUnavailable);
            }

            if (_routePlans.TryGetValue(brigadeId, out BrigadeRoutePlan existing) &&
                existing.IsActive)
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeMoveAlreadyPlanned);
            }

            // Пока одна бригада получает либо один обычный Move,
            // либо один маршрут за ход.
            if (draft.Orders.OfType<IBrigadeScopedOrder>()
                    .Any(order => order.BrigadeId == brigadeId) ||
                draft.PhaseReservations.Any(
                    reservation => reservation.BrigadeId == brigadeId))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeMoveAlreadyPlanned);
            }

            if (!bastion.TryGetBrigadeLocation(
                    brigadeId, out ModuleInstance source))
            {
                return Reject(
                    MovePlanningFailureReason.BrigadeNotDeployed);
            }

            if (source.Id == targetModuleId)
                return Reject(MovePlanningFailureReason.SameModule);

            if (targetModuleId == Guid.Empty ||
                !bastion.TryGetModule(targetModuleId, out _))
            {
                return Reject(
                    MovePlanningFailureReason.TargetModuleNotFound);
            }

            ModuleRouteSearchResult search =
                bastion.FindModuleRoute(source.Id, targetModuleId);

            if (!search.IsSuccess || search.Route.StepCount == 0)
            {
                return Reject(
                    MovePlanningFailureReason.NoTraversablePassage);
            }

            var routePlan = new BrigadeRoutePlan(
                brigadeId,
                search.Route);

            if (!TryScheduleRouteSteps(bastion, cycle, draft, routePlan, startActionPhase))
            {
                return Reject(
                    MovePlanningFailureReason.PlanRegistrationFailed);
            }

            // Публикуем маршрут только после регистрации приказов.
            routePlan.BindOwner(authority);
            _routePlans[brigadeId] = routePlan;

            return RoutePlanningResult.Success(routePlan);
        }

        // Route bookkeeping must agree with the already prepared movement journal
        // before any power, weapons or world actions are committed.
        internal void ValidatePreparedRouteProgress(PhaseResolutionResult result, ConfirmedTurnPlan confirmedPlan)
        {
            foreach (OrderPhaseJournalEntry entry in result.OrderEntries)
            {
                if (!_scheduledRouteMoves.TryGetValue(entry.OrderId, out MoveBrigadeOrder move))
                    continue;

                if (move == null || move.OrderId != entry.OrderId ||
                    !confirmedPlan.Orders.Any(order => ReferenceEquals(order, move)) ||
                    !_routePlans.TryGetValue(move.BrigadeId, out BrigadeRoutePlan routePlan))
                    throw new InvalidOperationException("Scheduled move does not match its confirmed route order.");

                // A failed transition is a normal gameplay outcome. The existing
                // completion logic marks the route blocked, without advancing it.
                if (!routePlan.IsActive || !entry.WasCommitted ||
                    entry.OutcomeKind != OrderExecutionOutcomeKind.Completed)
                    continue;

                ModuleRouteStep step = routePlan.NextStep;
                if (step.PassageId != move.PassageId ||
                    step.FromModuleId != move.SourceModuleId ||
                    step.ToModuleId != move.TargetModuleId)
                    throw new InvalidOperationException("Prepared move does not match route progress.");
            }
        }

        internal void ReflectCompletedPhase(Bastion bastion, PhaseResolutionResult result, object authority)
        {
            foreach (OrderPhaseJournalEntry entry in result.OrderEntries)
            {
                if (!_scheduledRouteMoves.TryGetValue(
                        entry.OrderId, out MoveBrigadeOrder move))
                {
                    continue;
                }

                BrigadeRoutePlan routePlan = _routePlans[move.BrigadeId];

                if (!routePlan.IsActive)
                    continue;

                if (!entry.WasCommitted ||
                    entry.OutcomeKind != OrderExecutionOutcomeKind.Completed)
                {
                    routePlan.TryMarkBlocked(authority);
                    continue;
                }

                // Сверяем итоговый мир с ожидаемым переходом.
                if (!bastion.TryGetBrigadeLocation(
                        move.BrigadeId, out ModuleInstance actual) ||
                    actual.Id != move.TargetModuleId)
                {
                    throw new InvalidOperationException(
                        "Completed move does not match Bastion location.");
                }

                if (!routePlan.TryAdvance(
                        move.PassageId,
                        move.SourceModuleId,
                        move.TargetModuleId,
                        authority))
                {
                    throw new InvalidOperationException(
                        "Completed move does not match route progress.");
                }
            }
        }

        internal void ScheduleNextTurn(Bastion bastion, TurnCycle cycle, TurnPlanDraft draft, object authority)
        {
            // Старые приказы уже относятся к предыдущему ходу.
            _scheduledRouteMoves.Clear();

            // Продолжаем только активные, незавершённые маршруты.
            foreach (BrigadeRoutePlan routePlan in
                    _routePlans.Values
                        .Where(plan => plan.IsActive)
                        .OrderBy(plan => plan.BrigadeId)
                        .ToArray())
            {
                if (!TryScheduleRouteSteps(bastion, cycle, draft, routePlan, firstActionPhase: 1))
                {
                    // Например, бригада исчезла, сменила положение
                    // или её следующий переход перестал быть доступным.
                    routePlan.TryMarkBlocked(authority);
                }
            }
        }

        private bool TryScheduleRouteSteps(
            Bastion bastion, TurnCycle cycle, TurnPlanDraft draft,
            BrigadeRoutePlan routePlan,
            int firstActionPhase)
        {
            if (routePlan == null)
                throw new ArgumentNullException(nameof(routePlan));

            if (!routePlan.IsActive ||
                firstActionPhase < 1 ||
                firstActionPhase > cycle.ActionPhaseCount)
            {
                return false;
            }

            // Сверяем ожидаемую позицию с реальным bastion.
            if (!bastion.TryGetBrigadeLocation(
                    routePlan.BrigadeId, out ModuleInstance current) ||
                current.Id != routePlan.CurrentModuleId)
            {
                return false;
            }

            // Только первый шаг можно проверить целиком сейчас.
            // Последующие должны проверяться в момент исполнения.
            ModuleRouteStep firstStep = routePlan.NextStep;

            BrigadeMoveAssessment firstAssessment =
                bastion.AssessBrigadeMove(
                    routePlan.BrigadeId,
                    firstStep.FromModuleId,
                    firstStep.ToModuleId,
                    firstStep.PassageId);

            if (!firstAssessment.IsAllowed)
                return false;

            int availablePhases =
                cycle.ActionPhaseCount - firstActionPhase + 1;

            int stepCount = Math.Min(
                routePlan.RemainingStepCount,
                availablePhases);

            var registrations =
                new List<(ITurnOrder Order, PhaseReservation Reservation)>();

            for (int offset = 0; offset < stepCount; offset++)
            {
                ModuleRouteStep step = routePlan.Route.Steps[
                    routePlan.CompletedStepCount + offset];

                var order = new MoveBrigadeOrder(
                    Guid.NewGuid(),
                    routePlan.BrigadeId,
                    step.FromModuleId,
                    step.ToModuleId,
                    step.PassageId);

                var reservation = new PhaseReservation(
                    order.OrderId,
                    firstActionPhase + offset,
                    routePlan.BrigadeId);

                registrations.Add((order, reservation));
            }

            if (!draft.TryAddOrdersWithReservations(registrations))
                return false;

            foreach (var registration in registrations)
            {
                var order = (MoveBrigadeOrder)registration.Order;
                _scheduledRouteMoves.Add(order.OrderId, order);
            }

            return true;
        }
    }
}
