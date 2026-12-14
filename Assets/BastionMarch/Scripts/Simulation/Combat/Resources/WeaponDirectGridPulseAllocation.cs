using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Validates and spends simultaneous DirectGrid
    /// weapon demands from one phase energy budget.
    ///
    /// Preparation is read-only.
    /// Commit spends energy but does not execute shots.
    /// </summary>
    public sealed class WeaponDirectGridPulseAllocation
    {
        private readonly Bastion _bastion;

        private readonly PhaseGridEnergyBudget _budget;

        private readonly WeaponDirectGridPulseRequest[] _requests;

        public WeaponDirectGridAllocationFailureReason
            FailureReason { get; }

        public bool IsApproved =>
            FailureReason ==
                WeaponDirectGridAllocationFailureReason.None;

        public bool IsCommitted { get; private set; }

        public long TotalRequiredEnergyUnits { get; }

        private WeaponDirectGridPulseAllocation(
            Bastion bastion,
            PhaseGridEnergyBudget budget,
            WeaponDirectGridPulseRequest[] requests,
            long totalRequiredEnergyUnits,
            WeaponDirectGridAllocationFailureReason failureReason)
        {
            _bastion = bastion;
            _budget = budget;
            _requests = requests;

            TotalRequiredEnergyUnits =
                totalRequiredEnergyUnits;

            FailureReason = failureReason;
        }

        public static WeaponDirectGridPulseAllocation Prepare(
            Bastion bastion,
            PhaseGridEnergyBudget budget,
            IEnumerable<WeaponDirectGridPulseRequest> requests)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (budget == null)
                throw new ArgumentNullException(nameof(budget));

            if (requests == null)
                throw new ArgumentNullException(nameof(requests));

            var items = requests.ToArray();

            if (items.Any(item => item == null))
                throw new ArgumentException(
                    "Request cannot be null.",
                    nameof(requests));

            items = items
                .OrderBy(item => item.WeaponModuleId)
                .ThenBy(
                    item => item.MountKey,
                    StringComparer.Ordinal)
                .ThenBy(item => item.RequestId)
                .ToArray();

            var reason = Validate(
                bastion,
                budget,
                items,
                out long requiredEnergy);

            return new WeaponDirectGridPulseAllocation(
                bastion,
                budget,
                items,
                requiredEnergy,
                reason);
        }

        public bool TryCommit(
            out WeaponDirectGridAllocationFailureReason failureReason)
        {
            return TryCommit(out failureReason, null);
        }

        internal bool TryCommit(
            out WeaponDirectGridAllocationFailureReason failureReason,
            object authority)
        {
            // Ownership can change after preparation. Only the owning
            // battle session may claim a named weapon allocation.
            if (!_bastion.HasWeaponActionAuthority(authority))
            {
                failureReason = WeaponDirectGridAllocationFailureReason
                    .BattleAuthorityRequired;
                return false;
            }

            if (!IsApproved)
            {
                failureReason = FailureReason;
                return false;
            }

            if (IsCommitted)
            {
                failureReason =
                    WeaponDirectGridAllocationFailureReason
                        .AlreadyCommitted;

                return false;
            }

            // Revalidate current module state and budget
            // before consuming any energy.
            failureReason = Validate(
                _bastion,
                _budget,
                _requests,
                out long requiredEnergy);

            if (failureReason !=
                WeaponDirectGridAllocationFailureReason.None)
            {
                return false;
            }

            if (requiredEnergy != TotalRequiredEnergyUnits)
            {
                failureReason =
                    WeaponDirectGridAllocationFailureReason
                        .StateChanged;

                return false;
            }

            var claims = _requests
                .Select(request => (
                    RequestId: request.RequestId,
                    ModuleId: request.WeaponModuleId,
                    MountKey: request.MountKey))
                .ToArray();

            if (!_budget.TrySpendForDirectGridBatch(
                    requiredEnergy,
                    claims))
            {
                failureReason =
                    WeaponDirectGridAllocationFailureReason
                        .StateChanged;

                return false;
            }

            IsCommitted = true;

            failureReason =
                WeaponDirectGridAllocationFailureReason.None;

            return true;
        }

        private static WeaponDirectGridAllocationFailureReason
            Validate(
                Bastion bastion,
                PhaseGridEnergyBudget budget,
                IReadOnlyList<WeaponDirectGridPulseRequest> requests,
                out long requiredEnergy)
        {
            requiredEnergy = 0;

            if (requests.Count == 0)
                return WeaponDirectGridAllocationFailureReason
                    .EmptyBatch;

            if (budget.IsClosed)
                return WeaponDirectGridAllocationFailureReason
                    .BudgetClosed;

            if (!bastion.OwnsPhaseGridEnergyBudget(budget))
            {
                return WeaponDirectGridAllocationFailureReason
                    .BudgetNotOwnedByBastion;
            }

            var requestIds = new HashSet<Guid>();

            var weapons =
                new HashSet<(Guid ModuleId, string MountKey)>();

            // First validate identities independently
            // of available energy and weapon readiness.
            foreach (var request in requests)
            {
                if (!requestIds.Add(request.RequestId))
                    return WeaponDirectGridAllocationFailureReason
                        .DuplicateRequest;

                if (!weapons.Add((
                        request.WeaponModuleId,
                        request.MountKey)))
                {
                    return WeaponDirectGridAllocationFailureReason
                        .DuplicateWeapon;
                }
            }

            long remainingEnergy = budget.RemainingEnergyUnits;

            foreach (var request in requests)
            {
                if (budget.HasDirectGridAllocation(
                        request.RequestId,
                        request.WeaponModuleId,
                        request.MountKey))
                {
                    return WeaponDirectGridAllocationFailureReason
                        .AlreadyAllocated;
                }

                if (!bastion.TryGetModule(
                        request.WeaponModuleId,
                        out ModuleInstance module))
                {
                    return WeaponDirectGridAllocationFailureReason
                        .WeaponModuleMissing;
                }

                if (module.TechnicalState ==
                        ModuleTechnicalState.Destroyed ||
                    module.ControlState !=
                        ModuleControlState.Friendly)
                {
                    return WeaponDirectGridAllocationFailureReason
                        .WeaponModuleUnavailable;
                }

                if (!module.TryGetWeaponMount(
                        request.MountKey,
                        out WeaponMountState mount))
                {
                    return WeaponDirectGridAllocationFailureReason
                        .MountMissing;
                }

                if (!mount.IsReadyToFire)
                    return WeaponDirectGridAllocationFailureReason
                        .WeaponNotReady;

                if (mount.Definition.EnergySupplyMode !=
                        WeaponEnergySupplyMode.DirectGrid ||
                    mount.Definition.EnergyPerShot <= 0)
                {
                    return WeaponDirectGridAllocationFailureReason
                        .UnsupportedEnergyMode;
                }

                // Match Bastion.ResolveProjectedPowerMode: the frozen active grant
                // and current requested mode are authoritative, not a cached
                // effective mode from an earlier application of the allocation.
                if (module.RequestedPowerMode !=
                        ModulePowerMode.Active ||
                    !budget.WasGrantedActivePower(module.Id))
                {
                    return WeaponDirectGridAllocationFailureReason
                        .GridNotActive;
                }

                long pulseEnergy =
                    mount.Definition.EnergyPerShot;

                if (pulseEnergy > remainingEnergy)
                    return WeaponDirectGridAllocationFailureReason
                        .InsufficientEnergy;

                remainingEnergy -= pulseEnergy;
            }

            requiredEnergy =
                budget.RemainingEnergyUnits - remainingEnergy;

            return WeaponDirectGridAllocationFailureReason.None;
        }
    }
}