using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Simulation.Turns
{
    // Owns shield intentions and their immutable outcomes, not the live field
    // or the phase clock. The session authorizes and executes each command.
    internal sealed class SessionShieldSchedule
    {
        private readonly Dictionary<Guid, ShieldConfigurationOrder> _plannedShieldOrders = new();
        private readonly List<ShieldConfigurationExecution> _shieldConfigurationJournal = new();

        internal IReadOnlyList<ShieldConfigurationOrder> PlannedOrders =>
            Array.AsReadOnly(_plannedShieldOrders.Values.OrderBy(order => order.ActionPhase)
                .ThenBy(order => order.ModuleId).ToArray());

        internal IReadOnlyList<ShieldConfigurationOrder> ConfirmedOrders { get; private set; } =
            Array.Empty<ShieldConfigurationOrder>();

        internal IReadOnlyList<ShieldConfigurationExecution> Journal =>
            Array.AsReadOnly(_shieldConfigurationJournal.ToArray());

        internal bool TrySchedule(Bastion bastion, int turnNumber, int actionPhaseCount,
            Guid moduleId, int actionPhase, ShieldCoverageMode mode, GridDirection? direction)
        {
            if (actionPhase < 1 || actionPhase > actionPhaseCount ||
                !bastion.TryGetModule(moduleId, out var module) || module.Shield == null ||
                module.TechnicalState == ModuleTechnicalState.Destroyed ||
                module.ControlState != ModuleControlState.Friendly ||
                (direction.HasValue && !Enum.IsDefined(typeof(GridDirection), direction.Value)))
                return false;

            // Validate static capability/geometry independently of current setup
            // progress. Live state will be revalidated at the scheduled phase.
            var validation = new ShieldModuleState(module.Shield.Definition);
            if (!validation.TryRequestConfiguration(bastion.HullMask, module.Position, mode, direction, out _))
                return false;

            // One draft command per module per turn. Editing replaces it, not
            // the field itself; a rejected edit leaves the previous command intact.
            _plannedShieldOrders[moduleId] = new ShieldConfigurationOrder(turnNumber,
                actionPhase, moduleId, mode, direction);
            return true;
        }

        internal bool TryCancel(Guid moduleId) => _plannedShieldOrders.Remove(moduleId);

        internal void Confirm() => ConfirmedOrders = PlannedOrders;

        internal IEnumerable<ShieldConfigurationOrder> GetPendingOrders(int turnNumber, int actionPhase)
        {
            foreach (var order in ConfirmedOrders)
            {
                if (order.TurnNumber != turnNumber || order.ActionPhase != actionPhase ||
                    _shieldConfigurationJournal.Any(entry => ReferenceEquals(entry.Order, order)))
                    continue;

                yield return order;
            }
        }

        internal void RecordExecution(ShieldConfigurationOrder order, bool accepted,
            ShieldModuleState before, ShieldModuleState after)
        {
            var status = !accepted ? ShieldConfigurationExecutionStatus.Rejected :
                ReferenceEquals(before, after) ? ShieldConfigurationExecutionStatus.Unchanged :
                ShieldConfigurationExecutionStatus.Applied;
            _shieldConfigurationJournal.Add(new ShieldConfigurationExecution(order, status, before, after));
        }

        internal void ResetForNextTurn()
        {
            _plannedShieldOrders.Clear();
            ConfirmedOrders = Array.Empty<ShieldConfigurationOrder>();
            _shieldConfigurationJournal.Clear();
        }
    }
}
