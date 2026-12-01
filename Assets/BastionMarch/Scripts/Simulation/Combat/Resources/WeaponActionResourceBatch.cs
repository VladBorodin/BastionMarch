using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Coordinates ammunition, stored energy and direct grid energy
    /// for one batch of intended weapon actions.
    ///
    /// Prepare is read-only. Commit revalidates the entire batch
    /// before making any resource changes.
    ///
    /// All mutations must run on one simulation thread.
    /// Does not execute or record weapon shots.
    /// </summary>
    public sealed class WeaponActionResourceBatch
    {
        private readonly Bastion _bastion;

        private readonly PhaseGridEnergyBudget _gridBudget;

        private readonly Entry[] _entries;

        private readonly CombatResourceBatch _resourceBatch;

        private readonly WeaponDirectGridPulseAllocation _gridAllocation;

        public WeaponActionResourceBatchFailureReason
            FailureReason { get; }

        public bool IsApproved =>
            FailureReason ==
                WeaponActionResourceBatchFailureReason.None;

        public bool IsCommitted { get; private set; }

        public Guid? FailedRequestId { get; }

        public WeaponActionResourceAssessment
            FailedActionAssessment { get; }

        public CombatResourceBatchFailureReason
            ResourceBatchFailureReason { get; }

        public WeaponDirectGridAllocationFailureReason
            DirectGridFailureReason { get; }

        private WeaponActionResourceBatch(
            Bastion bastion,
            PhaseGridEnergyBudget gridBudget,
            Entry[] entries,
            CombatResourceBatch resourceBatch,
            WeaponDirectGridPulseAllocation gridAllocation,
            WeaponActionResourceBatchFailureReason failureReason,
            Guid? failedRequestId = null,
            WeaponActionResourceAssessment failedActionAssessment = null,
            CombatResourceBatchFailureReason resourceBatchFailureReason =
                CombatResourceBatchFailureReason.None,
            WeaponDirectGridAllocationFailureReason directGridFailureReason =
                WeaponDirectGridAllocationFailureReason.None)
        {
            _bastion = bastion;
            _gridBudget = gridBudget;
            _entries = entries;
            _resourceBatch = resourceBatch;
            _gridAllocation = gridAllocation;

            FailureReason = failureReason;
            FailedRequestId = failedRequestId;
            FailedActionAssessment = failedActionAssessment;
            ResourceBatchFailureReason = resourceBatchFailureReason;
            DirectGridFailureReason = directGridFailureReason;
        }

        public static WeaponActionResourceBatch Prepare(
            Bastion bastion,
            IEnumerable<WeaponActionResourceRequest> requests,
            PhaseGridEnergyBudget gridBudget = null)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));

            if (requests == null)
                throw new ArgumentNullException(nameof(requests));

            var items = requests.ToArray();

            if (items.Any(item => item == null))
                throw new ArgumentException(
                    "Request cannot be null.", nameof(requests));

            items = items
                .OrderBy(item => item.WeaponModuleId)
                .ThenBy(item => item.MountKey, StringComparer.Ordinal)
                .ThenBy(item => item.RequestId)
                .ToArray();

            WeaponActionResourceBatch Reject(
                WeaponActionResourceBatchFailureReason reason,
                Guid? failedRequestId = null,
                WeaponActionResourceAssessment assessment = null,
                CombatResourceBatchFailureReason resourceReason =
                    CombatResourceBatchFailureReason.None,
                WeaponDirectGridAllocationFailureReason gridReason =
                    WeaponDirectGridAllocationFailureReason.None)
            {
                return new WeaponActionResourceBatch(
                    bastion,
                    gridBudget,
                    Array.Empty<Entry>(),
                    null,
                    null,
                    reason,
                    failedRequestId,
                    assessment,
                    resourceReason,
                    gridReason);
            }

            if (items.Length == 0)
            {
                return Reject(
                    WeaponActionResourceBatchFailureReason.EmptyBatch);
            }

            var requestIds = new HashSet<Guid>();

            var weapons =
                new HashSet<(Guid ModuleId, string MountKey)>();

            foreach (var request in items)
            {
                if (!requestIds.Add(request.RequestId))
                {
                    return Reject(
                        WeaponActionResourceBatchFailureReason
                            .DuplicateRequest,
                        request.RequestId);
                }

                if (!weapons.Add((
                        request.WeaponModuleId,
                        request.MountKey)))
                {
                    return Reject(
                        WeaponActionResourceBatchFailureReason
                            .DuplicateWeapon,
                        request.RequestId);
                }
            }

            var entries = new List<Entry>();

            var resourceSpends =
                new List<WeaponResourceSpendRequest>();

            var gridRequests =
                new List<WeaponDirectGridPulseRequest>();

            foreach (var request in items)
            {
                WeaponActionResourceAssessment assessment =
                    ResolveEntry(
                        bastion,
                        gridBudget,
                        request,
                        out Entry entry);

                if (!assessment.IsReady)
                {
                    return Reject(
                        WeaponActionResourceBatchFailureReason
                            .ActionNotReady,
                        request.RequestId,
                        assessment);
                }

                entries.Add(entry);

                WeaponMagazineState magazine =
                    entry.Mount.Magazine;

                int rounds = magazine == null
                    ? 0
                    : request.RequestedRounds ??
                        magazine.Definition.DefaultRoundsPerAction;

                long storedEnergy = entry.Accumulator == null
                    ? 0
                    : entry.Mount.Definition.EnergyPerShot;

                if (rounds > 0 || storedEnergy > 0)
                {
                    resourceSpends.Add(
                        new WeaponResourceSpendRequest(
                            request.RequestId,
                            magazine,
                            rounds,
                            entry.Accumulator,
                            storedEnergy));
                }

                if (entry.Mount.Definition.EnergySupplyMode ==
                    WeaponEnergySupplyMode.DirectGrid)
                {
                    gridRequests.Add(
                        new WeaponDirectGridPulseRequest(
                            request.RequestId,
                            request.WeaponModuleId,
                            request.MountKey));
                }
            }

            CombatResourceBatch resourceBatch = null;

            if (resourceSpends.Count > 0)
            {
                resourceBatch = CombatResourceBatch.Prepare(
                    Array.Empty<AmmoSupplyRequest>(),
                    resourceSpends);

                if (!resourceBatch.IsApproved)
                {
                    return Reject(
                        WeaponActionResourceBatchFailureReason
                            .ResourceBatchRejected,
                        resourceReason: resourceBatch.FailureReason);
                }
            }

            WeaponDirectGridPulseAllocation gridAllocation = null;

            if (gridRequests.Count > 0)
            {
                gridAllocation =
                    WeaponDirectGridPulseAllocation.Prepare(
                        bastion,
                        gridBudget,
                        gridRequests);

                if (!gridAllocation.IsApproved)
                {
                    return Reject(
                        WeaponActionResourceBatchFailureReason
                            .DirectGridBatchRejected,
                        gridReason: gridAllocation.FailureReason);
                }
            }

            return new WeaponActionResourceBatch(
                bastion,
                gridBudget,
                entries.ToArray(),
                resourceBatch,
                gridAllocation,
                WeaponActionResourceBatchFailureReason.None);
        }

        public bool TryCommit(
            out WeaponActionResourceBatchFailureReason failureReason)
        {
            if (!IsApproved)
            {
                failureReason = FailureReason;
                return false;
            }

            if (IsCommitted)
            {
                failureReason =
                    WeaponActionResourceBatchFailureReason
                        .AlreadyCommitted;

                return false;
            }

            // Revalidate all weapon states and resource bindings.
            foreach (Entry entry in _entries)
            {
                var assessment = ResolveEntry(
                    _bastion,
                    _gridBudget,
                    entry.Request,
                    out Entry current);

                if (!assessment.IsReady ||
                    !ReferenceEquals(current.Mount, entry.Mount) ||
                    !ReferenceEquals(
                        current.Accumulator, entry.Accumulator))
                {
                    failureReason =
                        WeaponActionResourceBatchFailureReason
                            .StateChanged;

                    return false;
                }
            }

            // Validate resource snapshots BEFORE any grid spending.
            if (_resourceBatch != null &&
                _resourceBatch.GetCommitFailureReason() !=
                    CombatResourceBatchFailureReason.None)
            {
                failureReason =
                    WeaponActionResourceBatchFailureReason
                        .StateChanged;

                return false;
            }

            // Grid allocation revalidates the aggregate demand.
            // A rejection here must not consume ammo or stored energy.
            if (_gridAllocation != null &&
                !_gridAllocation.TryCommit(out _))
            {
                failureReason =
                    WeaponActionResourceBatchFailureReason
                        .StateChanged;

                return false;
            }

            // No callbacks, yields or external resource changes are
            // allowed between the collective validation and these writes.
            if (_resourceBatch != null &&
                !_resourceBatch.TryCommit(out var resourceReason))
            {
                throw new InvalidOperationException(
                    "Validated resource batch failed during commit: " +
                    resourceReason);
            }

            IsCommitted = true;

            failureReason =
                WeaponActionResourceBatchFailureReason.None;

            return true;
        }

        private static WeaponActionResourceAssessment ResolveEntry(
            Bastion bastion,
            PhaseGridEnergyBudget gridBudget,
            WeaponActionResourceRequest request,
            out Entry entry)
        {
            entry = null;

            var assessment = WeaponActionResourceAssessor.Assess(
                bastion,
                request.RequestId,
                request.WeaponModuleId,
                request.MountKey,
                request.RequestedRounds,
                gridBudget,
                request.CapacitorLink);

            if (!assessment.IsReady)
                return assessment;

            if (!bastion.TryGetModule(
                    request.WeaponModuleId, out var module) ||
                !module.TryGetWeaponMount(
                    request.MountKey, out var mount))
            {
                throw new InvalidOperationException(
                    "An assessed weapon disappeared.");
            }

            EnergyAccumulatorState accumulator = null;

            if (mount.Definition.EnergySupplyMode ==
                    WeaponEnergySupplyMode.LocalAccumulator ||
                mount.Definition.EnergySupplyMode ==
                    WeaponEnergySupplyMode.SharedAccumulator)
            {
                var pulse = new WeaponCapacitorPulseRequest(
                    request.RequestId,
                    request.WeaponModuleId,
                    request.MountKey,
                    request.CapacitorLink);

                var reason =
                    WeaponCapacitorPulseAllocation.Resolve(
                        bastion,
                        pulse,
                        out _,
                        out _,
                        out _,
                        out accumulator);

                if (reason != WeaponCapacitorAllocationFailureReason.None)
                {
                    return new WeaponActionResourceAssessment(
                        capacitorFailureReason: reason);
                }
            }

            entry = new Entry(request, mount, accumulator);

            return assessment;
        }

        private sealed class Entry
        {
            public WeaponActionResourceRequest Request { get; }

            public WeaponMountState Mount { get; }

            public EnergyAccumulatorState Accumulator { get; }

            public Entry(
                WeaponActionResourceRequest request,
                WeaponMountState mount,
                EnergyAccumulatorState accumulator)
            {
                Request = request;
                Mount = mount;
                Accumulator = accumulator;
            }
        }
    }
}