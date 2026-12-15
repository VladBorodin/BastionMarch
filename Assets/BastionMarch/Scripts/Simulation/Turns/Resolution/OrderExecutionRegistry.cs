using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Turns.Resolution
{
    /// <summary>
    /// Runtime-владелец execution state Orders.
    ///
    /// Один OrderId может иметь не более
    /// одного OrderExecutionState.
    ///
    /// Registry не привязан к одному Turn
    /// и поэтому может переживать TurnEnd.
    /// </summary>
    public sealed class OrderExecutionRegistry
    {
        private Dictionary<Guid, OrderExecutionState>
                _statesByOrderId;
        private readonly object _mutationAuthority;

        internal void RequireMutationAuthority(object authority)
        {
            if (_mutationAuthority != null && !ReferenceEquals(_mutationAuthority, authority))
                throw new InvalidOperationException("Use the owning session to change its execution registry.");
        }

        public int Count =>
            _statesByOrderId.Count;

        public OrderExecutionRegistry()
        {
            _statesByOrderId =
                new Dictionary<
                    Guid,
                    OrderExecutionState>();
        }

        internal OrderExecutionRegistry(object mutationAuthority) : this()
        {
            _mutationAuthority = mutationAuthority ?? throw new ArgumentNullException(nameof(mutationAuthority));
        }

        public bool TryGet(
            Guid orderId,
            out OrderExecutionState state)
        {
            if (orderId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Order id cannot be empty.",
                    nameof(orderId));
            }

            return _statesByOrderId.TryGetValue(
                orderId,
                out state);
        }

        public void Add(
            OrderExecutionState state)
        {
            RequireMutationAuthority(null);
            if (state == null)
            {
                throw new ArgumentNullException(
                    nameof(state));
            }

            if (_statesByOrderId.ContainsKey(
                    state.OrderId))
            {
                throw new InvalidOperationException(
                    "Execution state for this " +
                    "order already exists.");
            }

            _statesByOrderId.Add(
                state.OrderId,
                state);
        }
        
        internal OrderExecutionRegistry CreateCopy()
        {
            var copy = new OrderExecutionRegistry();

            foreach (KeyValuePair<Guid, OrderExecutionState> pair
                    in _statesByOrderId)
            {
                copy._statesByOrderId.Add(
                    pair.Key,
                    pair.Value.CreateCopy());
            }

            return copy;
        }

        // A session publishes only read-only states. Share untouched states, but
        // detach every state that the current phase may write before committing it.
        // Standalone registries may contain externally mutable states and must
        // retain the original deep-copy semantics.
        internal OrderExecutionRegistry CreatePhaseCopy(IEnumerable<Guid> touchedOrderIds)
        {
            if (touchedOrderIds == null)
                throw new ArgumentNullException(nameof(touchedOrderIds));

            if (_mutationAuthority == null)
                return CreateCopy();

            var copy = new OrderExecutionRegistry
            {
                _statesByOrderId = new Dictionary<Guid, OrderExecutionState>(_statesByOrderId)
            };

            foreach (Guid orderId in new HashSet<Guid>(touchedOrderIds))
                if (_statesByOrderId.TryGetValue(orderId, out var state))
                    copy._statesByOrderId[orderId] = state.CreateCopy();

            return copy;
        }

        internal void ReplaceFrom(OrderExecutionRegistry prepared, object authority = null)
        {
            RequireMutationAuthority(authority);
            if (prepared == null)
            {
                throw new ArgumentNullException(nameof(prepared));
            }

            if (ReferenceEquals(this, prepared))
            {
                throw new ArgumentException(
                    "Cannot replace registry with itself.",
                    nameof(prepared));
            }

            // Only detached working copies are mutable during phase preparation.
            if (_mutationAuthority != null)
                foreach (var state in prepared._statesByOrderId.Values)
                    state.MakeReadOnly();

            _statesByOrderId = prepared._statesByOrderId;
        }
    }
}