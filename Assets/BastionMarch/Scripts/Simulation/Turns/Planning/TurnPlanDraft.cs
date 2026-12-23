using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BastionMarch.Simulation.Turns.Orders;

namespace BastionMarch.Simulation.Turns.Planning
{
    /// <summary>
    /// Редактируемый план одного игрового хода.
    ///
    /// На этапе 13.1 содержит только
    /// временную identity хода и immutable snapshot
    /// его участников.
    ///
    /// Orders и reservations добавляются
    /// последующими подэтапами Stage 13.
    /// </summary>
    public sealed class TurnPlanDraft
    {
        private Action _requireMutationAllowed;

        internal void BindMutationGuard(Action requireMutationAllowed)
        {
            if (requireMutationAllowed == null)
                throw new ArgumentNullException(nameof(requireMutationAllowed));
            if (_requireMutationAllowed != null)
                throw new InvalidOperationException("Draft mutation guard is already bound.");

            _requireMutationAllowed = requireMutationAllowed;
        }

        private readonly List<PhaseReservation>
            _phaseReservations;

        private readonly ReadOnlyCollection<
            PhaseReservation>
                _phaseReservationsView;

        private readonly List<ITurnOrder>
            _orders;

        private readonly ReadOnlyCollection<
            ITurnOrder>
                _ordersView;

        public int TurnNumber
        {
            get;
        }

        public int ActionPhaseCount
        {
            get;
        }

        public IReadOnlyList<
            TurnBrigadeParticipant>
                Participants
        {
            get;
        }

        public int ParticipantCount =>
            Participants.Count;

        public IReadOnlyList<ITurnOrder>
            Orders =>
                _ordersView;

        public int OrderCount =>
            _orders.Count;

        public IReadOnlyList<PhaseReservation>
            PhaseReservations =>
                _phaseReservationsView;

        public int ReservationCount =>
            _phaseReservations.Count;

        public TurnPlanDraft(
            int turnNumber,
            int actionPhaseCount,
            IEnumerable<
                TurnBrigadeParticipant>
                    participants)
        {
            if (turnNumber < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber),
                    turnNumber,
                    "Turn number must be positive.");
            }

            if (actionPhaseCount < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(actionPhaseCount),
                    actionPhaseCount,
                    "Action phase count must be positive.");
            }

            if (participants == null)
            {
                throw new ArgumentNullException(
                    nameof(participants));
            }

            TurnBrigadeParticipant[] participantArray =
                participants.ToArray();

            if (participantArray.Any(
                    participant =>
                        participant == null))
            {
                throw new ArgumentException(
                    "Participant collection " +
                    "cannot contain null.",
                    nameof(participants));
            }

            bool containsDuplicateIds =
                participantArray
                    .GroupBy(participant =>
                        participant.BrigadeId)
                    .Any(group =>
                        group.Count() > 1);

            if (containsDuplicateIds)
            {
                throw new ArgumentException(
                    "Participant collection " +
                    "contains duplicate brigade ids.",
                    nameof(participants));
            }

            TurnBrigadeParticipant[]
                orderedParticipants =
                    participantArray
                        .OrderBy(participant =>
                            participant.BrigadeNumber)
                        .ThenBy(participant =>
                            participant.BrigadeId)
                        .ToArray();

            TurnNumber =
                turnNumber;

            ActionPhaseCount =
                actionPhaseCount;

            Participants =
                new ReadOnlyCollection<
                    TurnBrigadeParticipant>(
                        orderedParticipants);

            _phaseReservations =
                new List<PhaseReservation>();

            _phaseReservationsView =
                _phaseReservations.AsReadOnly();

            _orders =
                new List<ITurnOrder>();

            _ordersView =
                _orders.AsReadOnly();
        }

        public PhaseReservationResult
            TryAddReservation(
                PhaseReservation reservation)
        {
            _requireMutationAllowed?.Invoke();

            if (reservation == null)
            {
                throw new ArgumentNullException(
                    nameof(reservation));
            }

            if (reservation.ActionPhase >
                ActionPhaseCount)
            {
                return PhaseReservationResult.Failure(
                    PhaseReservationFailureReason
                        .ActionPhaseOutOfRange);
            }

            bool brigadeIsParticipant =
                Participants.Any(
                    participant =>
                        participant.BrigadeId ==
                        reservation.BrigadeId);

            if (!brigadeIsParticipant)
            {
                return PhaseReservationResult.Failure(
                    PhaseReservationFailureReason
                        .BrigadeNotParticipant);
            }

            PhaseReservation existingReservation =
                _phaseReservations
                    .FirstOrDefault(
                        existing =>
                            existing.BrigadeId ==
                                reservation.BrigadeId &&
                            existing.ActionPhase ==
                                reservation.ActionPhase);

            if (existingReservation != null)
            {
                if (existingReservation.OrderId ==
                    reservation.OrderId)
                {
                    return PhaseReservationResult.Failure(
                        PhaseReservationFailureReason
                            .ReservationAlreadyExists);
                }

                return PhaseReservationResult.Failure(
                    PhaseReservationFailureReason
                        .BrigadePhaseAlreadyReserved);
            }

            _phaseReservations.Add(
                reservation);

            SortReservations();

            return PhaseReservationResult.Success(
                reservation);
        }

        private void SortReservations()
        {
            _phaseReservations.Sort(
                CompareReservations);
        }

        private int CompareReservations(
            PhaseReservation left,
            PhaseReservation right)
        {
            int phaseComparison =
                left.ActionPhase.CompareTo(
                    right.ActionPhase);

            if (phaseComparison != 0)
            {
                return phaseComparison;
            }

            TurnBrigadeParticipant leftParticipant =
                Participants.First(
                    participant =>
                        participant.BrigadeId ==
                        left.BrigadeId);

            TurnBrigadeParticipant rightParticipant =
                Participants.First(
                    participant =>
                        participant.BrigadeId ==
                        right.BrigadeId);

            int numberComparison =
                leftParticipant.BrigadeNumber.CompareTo(
                    rightParticipant.BrigadeNumber);

            if (numberComparison != 0)
            {
                return numberComparison;
            }

            int brigadeComparison =
                left.BrigadeId.CompareTo(
                    right.BrigadeId);

            if (brigadeComparison != 0)
            {
                return brigadeComparison;
            }

            return left.OrderId.CompareTo(
                right.OrderId);
        }

        public bool TryAddOrderWithReservation(ITurnOrder order, PhaseReservation reservation)
        {
            _requireMutationAllowed?.Invoke();

            if (order == null)
                throw new ArgumentNullException(nameof(order));

            if (reservation == null)
                throw new ArgumentNullException(nameof(reservation));

            if (order.OrderId != reservation.OrderId)
            {
                throw new ArgumentException(
                    "Reservation must reference its order.",
                    nameof(reservation));
            }

            if (order.OrderId == Guid.Empty || order.RequiredPhases < 1)
            {
                throw new ArgumentException(
                    "Invalid order identity or duration.",
                    nameof(order));
            }

            if (order is IBrigadeScopedOrder brigadeOrder &&
                brigadeOrder.BrigadeId != reservation.BrigadeId)
            {
                return false;
            }

            if (reservation.ActionPhase > ActionPhaseCount ||
                !Participants.Any(p =>
                    p.BrigadeId == reservation.BrigadeId) ||
                _orders.Any(o =>
                    o.OrderId == order.OrderId) ||
                _phaseReservations.Any(r =>
                    r.BrigadeId == reservation.BrigadeId &&
                    r.ActionPhase == reservation.ActionPhase))
            {
                return false;
            }

            // Все ожидаемые причины отказа проверены.
            // Оба изменения происходят в одном синхронном вызове.
            _orders.Add(order);
            _orders.Sort((left, right) =>
                left.OrderId.CompareTo(right.OrderId));

            _phaseReservations.Add(reservation);
            SortReservations();

            return true;
        }

        public bool TryAddOrdersWithReservations(
            IEnumerable<(ITurnOrder Order, PhaseReservation Reservation)> registrations)
        {
            _requireMutationAllowed?.Invoke();

            if (registrations == null)
                throw new ArgumentNullException(nameof(registrations));

            var batch = registrations.ToArray();
            _requireMutationAllowed?.Invoke();

            if (batch.Length == 0)
                return false;

            var knownOrderIds = _orders
                .Select(order => order.OrderId)
                .ToHashSet();

            var occupiedPhases = _phaseReservations
                .Select(reservation => (
                    reservation.BrigadeId,
                    reservation.ActionPhase))
                .ToHashSet();

            // Проверяем весь пакет до изменения Draft.
            foreach (var item in batch)
            {
                ITurnOrder order = item.Order;
                PhaseReservation reservation = item.Reservation;

                if (order == null || reservation == null)
                {
                    throw new ArgumentException(
                        "Batch cannot contain null orders or reservations.",
                        nameof(registrations));
                }

                if (order.OrderId == Guid.Empty ||
                    order.RequiredPhases < 1 ||
                    order.OrderId != reservation.OrderId)
                {
                    throw new ArgumentException(
                        "Invalid order or reservation identity.",
                        nameof(registrations));
                }

                if (order is IBrigadeScopedOrder brigadeOrder &&
                    brigadeOrder.BrigadeId != reservation.BrigadeId)
                {
                    return false;
                }

                if (reservation.ActionPhase > ActionPhaseCount ||
                    !Participants.Any(participant =>
                        participant.BrigadeId == reservation.BrigadeId))
                {
                    return false;
                }

                if (!knownOrderIds.Add(order.OrderId))
                    return false;

                if (!occupiedPhases.Add((
                        reservation.BrigadeId,
                        reservation.ActionPhase)))
                {
                    return false;
                }
            }

            // Все проверки пройдены.
            _orders.AddRange(batch.Select(item => item.Order));

            _orders.Sort((left, right) =>
                left.OrderId.CompareTo(right.OrderId));

            _phaseReservations.AddRange(
                batch.Select(item => item.Reservation));

            SortReservations();

            return true;
        }

        // Session-owned route cancellation. Validate every exact order and
        // its reservation before removing any; unrelated draft entries stay.
        internal bool TryRemoveExactOrdersWithReservations(IEnumerable<ITurnOrder> orders)
        {
            _requireMutationAllowed?.Invoke();
            if (orders == null)
                throw new ArgumentNullException(nameof(orders));

            var batch = orders.ToArray();
            if (batch.Length == 0 || batch.Any(order => order == null) ||
                batch.Select(order => order.OrderId).Distinct().Count() != batch.Length)
                return false;

            foreach (var order in batch)
            {
                if (!_orders.Any(candidate => ReferenceEquals(candidate, order)) ||
                    !_phaseReservations.Any(reservation => reservation.OrderId == order.OrderId))
                    return false;
            }

            var ids = batch.Select(order => order.OrderId).ToHashSet();
            _orders.RemoveAll(order => ids.Contains(order.OrderId));
            _phaseReservations.RemoveAll(reservation => ids.Contains(reservation.OrderId));
            return true;
        }

        public TurnPlanOrderResult TryAddOrder(
            ITurnOrder order)
        {
            _requireMutationAllowed?.Invoke();

            if (order == null)
            {
                throw new ArgumentNullException(
                    nameof(order));
            }

            if (order.OrderId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Order id cannot be empty.",
                    nameof(order));
            }

            if (order.RequiredPhases < 1)
            {
                throw new ArgumentException(
                    "Order required phases " +
                    "must be positive.",
                    nameof(order));
            }

            bool duplicateOrderId =
                _orders.Any(
                    existing =>
                        existing.OrderId ==
                        order.OrderId);

            if (duplicateOrderId)
            {
                return TurnPlanOrderResult.Failure(
                    TurnPlanOrderFailureReason
                        .DuplicateOrderId);
            }

            _orders.Add(
                order);

            _orders.Sort(
                (left, right) =>
                    left.OrderId.CompareTo(
                        right.OrderId));

            return TurnPlanOrderResult.Success(
                order);
        }
    }
}