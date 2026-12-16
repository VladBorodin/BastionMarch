using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Power
{
    // One energy timeline per Bastion. Authority is still checked by the root,
    // including live checks on budgets opened before a session claimed it.
    internal sealed class BastionPhasePower
    {
        private int _lastAccumulatorChargeTurnNumber;
        private int _lastAccumulatorChargeActionPhase;
        private PhaseGridEnergyBudget _phaseGridEnergyBudget;
        private Func<bool> _isBattleFaulted;

        // Existing budgets must observe later ownership binding and release.
        internal void SetBattleFaultCheck(Func<bool> isBattleFaulted) => _isBattleFaulted = isBattleFaulted;

        private bool IsBattleFaulted() => _isBattleFaulted?.Invoke() ?? false;

        internal BastionPowerDistributionResult ResolvePowerDistribution(
            IReadOnlyCollection<ModuleInstance> modules, bool hasSession)
        {
            // An open managed budget is the phase's only allocation. Reapplying
            // it may respect a manual shutdown or loss of control, but must not
            // replace it with a new live distribution before phase completion.
            BastionPowerDistributionResult distribution =
                hasSession && _phaseGridEnergyBudget != null && !_phaseGridEnergyBudget.IsClosed
                    ? _phaseGridEnergyBudget.PowerDistribution
                    : BastionPowerPlanner.PreviewPowerDistribution(modules);
            ApplyPowerDistribution(modules, distribution);
            return distribution;
        }

        private static void ApplyPowerDistribution(
            IReadOnlyCollection<ModuleInstance> modules, BastionPowerDistributionResult distribution)
        {
            var allocations = distribution.Allocations.ToDictionary(item => item.ModuleId);

            foreach (ModuleInstance module in modules)
            {
                allocations.TryGetValue(module.Id, out ModulePowerAllocation allocation);
                module.ApplyPowerAllocation(BastionPowerPlanner.ResolveProjectedPowerMode(module, allocation));
            }
        }

        internal PhaseGridEnergyBudget GetOrCreatePhaseGridEnergyBudget(
            IReadOnlyCollection<ModuleInstance> modules, int turnNumber, int actionPhase,
            long energyUnitsPerPowerUnitPerPhase, object authority, Action<object> requireAuthority)
        {
            ValidateGridEnergyPhase(
                turnNumber,
                actionPhase,
                energyUnitsPerPowerUnitPerPhase);

            if (IsCurrentGridEnergyPhase(turnNumber, actionPhase))
            {
                if (_phaseGridEnergyBudget
                        .EnergyUnitsPerPowerUnitPerPhase !=
                    energyUnitsPerPowerUnitPerPhase)
                {
                    throw new InvalidOperationException(
                        "Cannot change the conversion factor of an existing budget.");
                }

                return _phaseGridEnergyBudget;
            }

            if (turnNumber == _lastAccumulatorChargeTurnNumber &&
                actionPhase == _lastAccumulatorChargeActionPhase)
            {
                throw new InvalidOperationException(
                    "Cannot open a budget for a completed Action Phase.");
            }

            // Reading an existing budget is permitted; creating a new one is a phase mutation.
            requireAuthority(authority);
            var distribution = BastionPowerPlanner.PreviewPowerDistribution(modules);
            var budget = new PhaseGridEnergyBudget(
                distribution,
                turnNumber,
                actionPhase,
                energyUnitsPerPowerUnitPerPhase,
                requireAuthority, IsBattleFaulted);

            // Validate conversion before publishing either the modes or the budget.
            ApplyPowerDistribution(modules, distribution);
            _phaseGridEnergyBudget = budget;
            return budget;
        }

        // Preview the same allocation that the phase will spend from. If a
        // budget has already been opened, it cannot be regenerated on retry.
        internal BastionPowerDistributionResult PreviewPhasePowerDistribution(
            IReadOnlyCollection<ModuleInstance> modules, int turnNumber, int actionPhase, long factor)
        {
            ValidateGridEnergyPhase(turnNumber, actionPhase, factor);

            // Validate every installed accumulator before any participant commits
            // power, fire or a local phase. Even an offline accumulator must not
            // carry a timeline from the future of this battle.
            // This read-only check intentionally does not reserve charging energy:
            // approved shots may discharge accumulators before final charging.
            foreach (var accumulator in modules.SelectMany(module => module.EnergyAccumulators))
                accumulator.GetRemainingChargeCapacityForPhase(turnNumber, actionPhase);

            if (IsCurrentGridEnergyPhase(turnNumber, actionPhase))
            {
                if (_phaseGridEnergyBudget.IsClosed || _phaseGridEnergyBudget.EnergyUnitsPerPowerUnitPerPhase != factor)
                    throw new InvalidOperationException("The active phase budget is closed or incompatible.");

                return _phaseGridEnergyBudget.PowerDistribution;
            }

            if (turnNumber == _lastAccumulatorChargeTurnNumber && actionPhase == _lastAccumulatorChargeActionPhase)
                throw new InvalidOperationException("Cannot prepare power for a completed Action Phase.");

            return BastionPowerPlanner.PreviewPowerDistribution(modules);
        }

        // Only the battle coordinator commits the read-only prepared snapshot.
        // No user callbacks are run between preparation and this operation.
        internal void CommitPreparedPhasePower(IReadOnlyCollection<ModuleInstance> modules,
            int turnNumber, int actionPhase, long factor, BastionPowerDistributionResult distribution,
            Action<object> requireAuthority)
        {
            ValidateGridEnergyPhase(turnNumber, actionPhase, factor);

            if (IsCurrentGridEnergyPhase(turnNumber, actionPhase))
            {
                if (_phaseGridEnergyBudget.IsClosed || _phaseGridEnergyBudget.EnergyUnitsPerPowerUnitPerPhase != factor ||
                    !ReferenceEquals(_phaseGridEnergyBudget.PowerDistribution, distribution))
                    throw new InvalidOperationException("Prepared power does not match the existing phase budget.");

                ApplyPowerDistribution(modules, distribution);
                return;
            }

            if (turnNumber == _lastAccumulatorChargeTurnNumber && actionPhase == _lastAccumulatorChargeActionPhase)
                throw new InvalidOperationException("Cannot open power for a completed Action Phase.");

            var budget = new PhaseGridEnergyBudget(distribution, turnNumber, actionPhase, factor,
                requireAuthority, IsBattleFaulted);
            ApplyPowerDistribution(modules, distribution);
            _phaseGridEnergyBudget = budget;
        }

        internal bool OwnsPhaseGridEnergyBudget(
            PhaseGridEnergyBudget budget)
        {
            return budget != null &&
                ReferenceEquals(_phaseGridEnergyBudget, budget);
        }

        // An incompatible budget cannot be regenerated: it may already contain spent energy.
        internal bool HasIncompatibleCurrentPhaseBudget(int turnNumber, int actionPhase, long factor)
        {
            return IsCurrentGridEnergyPhase(turnNumber, actionPhase) &&
                (_phaseGridEnergyBudget.IsClosed || _phaseGridEnergyBudget.EnergyUnitsPerPowerUnitPerPhase != factor);
        }

        private bool IsCurrentGridEnergyPhase(
            int turnNumber,
            int actionPhase)
        {
            return _phaseGridEnergyBudget != null &&
                _phaseGridEnergyBudget.TurnNumber == turnNumber &&
                _phaseGridEnergyBudget.ActionPhase == actionPhase;
        }

        private void ValidateGridEnergyPhase(
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase)
        {
            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));

            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(actionPhase));

            if (energyUnitsPerPowerUnitPerPhase <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(energyUnitsPerPowerUnitPerPhase));

            var requestedPhase = (turnNumber, actionPhase);

            var lastCompletedPhase = (
                _lastAccumulatorChargeTurnNumber,
                _lastAccumulatorChargeActionPhase);

            if (requestedPhase.CompareTo(lastCompletedPhase) < 0)
            {
                throw new InvalidOperationException(
                    "Cannot access an earlier Action Phase.");
            }

            if (_phaseGridEnergyBudget == null)
                return;

            var currentBudgetPhase = (
                _phaseGridEnergyBudget.TurnNumber,
                _phaseGridEnergyBudget.ActionPhase);

            int comparison =
                requestedPhase.CompareTo(currentBudgetPhase);

            if (comparison < 0)
            {
                throw new InvalidOperationException(
                    "Cannot access an earlier energy budget.");
            }

            if (comparison > 0 && !_phaseGridEnergyBudget.IsClosed)
            {
                throw new InvalidOperationException(
                    "The previous phase energy budget is still open.");
            }
        }

        internal long ResolveAccumulatorCharging(IReadOnlyCollection<ModuleInstance> modules,
            int turnNumber, int actionPhase, long energyUnitsPerPowerUnitPerPhase,
            object authority, Action<object> requireAuthority)
        {
            ValidateGridEnergyPhase(
                turnNumber,
                actionPhase,
                energyUnitsPerPowerUnitPerPhase);

            bool alreadyResolved =
                turnNumber == _lastAccumulatorChargeTurnNumber &&
                actionPhase == _lastAccumulatorChargeActionPhase;

            if (alreadyResolved)
                return 0;

            long totalChargedEnergy = 0;

            bool requiresBudget =
                IsCurrentGridEnergyPhase(turnNumber, actionPhase) ||
                modules.Any(module =>
                    module.EnergyAccumulators.Count > 0 || module.Shield != null);

            if (requiresBudget)
            {
                var budget = GetOrCreatePhaseGridEnergyBudget(modules, turnNumber, actionPhase,
                    energyUnitsPerPowerUnitPerPhase, authority, requireAuthority);
                totalChargedEnergy = ChargeAndClose(modules, budget, turnNumber, actionPhase, authority);
            }

            _lastAccumulatorChargeTurnNumber = turnNumber;
            _lastAccumulatorChargeActionPhase = actionPhase;

            return totalChargedEnergy;
        }

        private static long ChargeAndClose(IReadOnlyCollection<ModuleInstance> modules,
            PhaseGridEnergyBudget budget, int turnNumber, int actionPhase, object authority)
        {
            if (budget.IsClosed)
                return 0;

            long totalChargedEnergy = 0;
            EnergyAccumulatorState[] accumulators = modules
                .Where(module =>
                    BastionPowerPlanner.IsAvailableForPowerOperation(module) &&
                    module.EffectivePowerMode !=
                        ModulePowerMode.Offline &&
                    budget.WasGrantedChargingPower(module.Id))
                .OrderBy(module => module.Id)
                .SelectMany(module =>
                    module.EnergyAccumulators.OrderBy(
                        accumulator => accumulator.AccumulatorKey,
                        StringComparer.Ordinal))
                .ToArray();

            IReadOnlyList<long> grants =
                EnergyAccumulatorChargeAllocator.CalculateFromEnergy(
                    budget.RemainingEnergyUnits,
                    accumulators,
                    turnNumber,
                    actionPhase);

            foreach (long grant in grants)
                totalChargedEnergy += grant;

            if (totalChargedEnergy > 0 &&
                !budget.TrySpendForCharging(totalChargedEnergy))
            {
                throw new InvalidOperationException(
                    "The phase budget rejected the calculated charge.");
            }

            for (int i = 0; i < accumulators.Length; i++)
            {
                long grantedEnergy = grants[i];

                if (grantedEnergy == 0)
                    continue;

                bool charged =
                    accumulators[i].TryChargeForPhase(
                        turnNumber,
                        actionPhase,
                        grantedEnergy);

                if (!charged)
                {
                    throw new InvalidOperationException(
                        "Accumulator rejected a previously calculated charge.");
                }
            }

            // Preserve existing weapon and accumulator allocations.
            // Shields use the remaining surplus in stable priority order.
            foreach (var module in modules.Where(module => module.Shield != null)
                .OrderBy(module => module.PowerPriority).ThenBy(module => module.Id))
                module.ResolveShieldPhase(budget);

            budget.Close(authority);
            return totalChargedEnergy;
        }
    }
}
