using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Aggregates simultaneous capacitor-energy demands for one Bastion.
    /// Integrated capacitors live in the weapon module (the weapon's breech);
    /// shared capacitor rooms supply explicitly linked weapon mounts.
    ///
    /// Uses CombatResourceBatch for aggregate energy checks and atomic energy
    /// spending. Does NOT create a shot, consume ammo, advance a turn, or grant
    /// power from the generator. Caller owns the approved combat phase.
    /// </summary>
    public sealed class WeaponCapacitorPulseAllocation
    {
        private readonly Bastion _bastion;
        private readonly Entry[] _entries;
        private readonly CombatResourceBatch _resourceBatch;
        private bool _committed;

        public WeaponCapacitorAllocationFailureReason FailureReason { get; }
        public bool IsApproved => FailureReason == WeaponCapacitorAllocationFailureReason.None;
        public bool IsCommitted => _committed;

        private WeaponCapacitorPulseAllocation(
            Bastion bastion, Entry[] entries, CombatResourceBatch batch,
            WeaponCapacitorAllocationFailureReason reason)
        {
            _bastion = bastion;
            _entries = entries;
            _resourceBatch = batch;
            FailureReason = reason;
        }

        public static WeaponCapacitorPulseAllocation Prepare(
            Bastion bastion, IEnumerable<WeaponCapacitorPulseRequest> requests)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (requests == null)
                throw new ArgumentNullException(nameof(requests));

            WeaponCapacitorPulseRequest[] items = requests.ToArray();
            if (items.Any(item => item == null))
                throw new ArgumentException("Request cannot be null.", nameof(requests));

            WeaponCapacitorPulseAllocation Fail(WeaponCapacitorAllocationFailureReason reason) =>
                new WeaponCapacitorPulseAllocation(bastion, Array.Empty<Entry>(), null, reason);

            if (items.Length == 0)
                return Fail(WeaponCapacitorAllocationFailureReason.EmptyBatch);

            var requestIds = new HashSet<Guid>();
            var weapons = new HashSet<(Guid ModuleId, string MountKey)>();
            var entries = new List<Entry>();
            var energySpends = new List<WeaponResourceSpendRequest>();

            // Fixed input order affects neither success nor resource allocation.
            foreach (WeaponCapacitorPulseRequest item in items
                .OrderBy(item => item.WeaponModuleId)
                .ThenBy(item => item.MountKey, StringComparer.Ordinal))
            {
                if (!requestIds.Add(item.RequestId))
                    return Fail(WeaponCapacitorAllocationFailureReason.DuplicateRequest);
                if (!weapons.Add((item.WeaponModuleId, item.MountKey)))
                    return Fail(WeaponCapacitorAllocationFailureReason.DuplicateWeapon);

                WeaponCapacitorAllocationFailureReason reason = Resolve(
                    bastion, item, out ModuleInstance weaponModule,
                    out WeaponMountState mount, out ModuleInstance sourceModule,
                    out EnergyAccumulatorState accumulator);
                if (reason != WeaponCapacitorAllocationFailureReason.None)
                    return Fail(reason);

                entries.Add(new Entry(item, weaponModule, mount, sourceModule, accumulator));
                energySpends.Add(new WeaponResourceSpendRequest(
                    item.RequestId, null, 0, accumulator, mount.Definition.EnergyPerShot));
            }

            CombatResourceBatch batch = CombatResourceBatch.Prepare(
                Array.Empty<AmmoSupplyRequest>(), energySpends);
            if (!batch.IsApproved)
                return Fail(MapBatchFailure(batch.FailureReason));

            return new WeaponCapacitorPulseAllocation(
                bastion, entries.ToArray(), batch,
                WeaponCapacitorAllocationFailureReason.None);
        }

        public bool TryCommit(out WeaponCapacitorAllocationFailureReason failureReason)
        {
            if (!IsApproved)
            {
                failureReason = FailureReason;
                return false;
            }
            if (_committed)
            {
                failureReason = WeaponCapacitorAllocationFailureReason.AlreadyCommitted;
                return false;
            }

            // Revalidate all links and module identities before any energy is spent.
            foreach (Entry entry in _entries)
            {
                WeaponCapacitorAllocationFailureReason reason = Resolve(
                    _bastion, entry.Request, out ModuleInstance weaponModule,
                    out WeaponMountState mount, out ModuleInstance sourceModule,
                    out EnergyAccumulatorState accumulator);
                if (reason != WeaponCapacitorAllocationFailureReason.None ||
                    !ReferenceEquals(weaponModule, entry.WeaponModule) ||
                    !ReferenceEquals(mount, entry.Mount) ||
                    !ReferenceEquals(sourceModule, entry.SourceModule) ||
                    !ReferenceEquals(accumulator, entry.Accumulator))
                {
                    failureReason = WeaponCapacitorAllocationFailureReason.StateChanged;
                    return false;
                }
            }

            if (!_resourceBatch.TryCommit(out CombatResourceBatchFailureReason batchReason))
            {
                failureReason = batchReason == CombatResourceBatchFailureReason.StateChanged
                    ? WeaponCapacitorAllocationFailureReason.StateChanged
                    : MapBatchFailure(batchReason);
                return false;
            }

            _committed = true;
            failureReason = WeaponCapacitorAllocationFailureReason.None;
            return true;
        }

        internal static WeaponCapacitorAllocationFailureReason Resolve(
            Bastion bastion,
            WeaponCapacitorPulseRequest request,
            out ModuleInstance weaponModule,
            out WeaponMountState mount,
            out ModuleInstance sourceModule,
            out EnergyAccumulatorState accumulator)
        {
            weaponModule = null;
            mount = null;
            sourceModule = null;
            accumulator = null;

            if (!bastion.TryGetModule(request.WeaponModuleId, out weaponModule))
                return WeaponCapacitorAllocationFailureReason.WeaponModuleMissing;
            if (!IsAvailable(weaponModule))
                return WeaponCapacitorAllocationFailureReason.WeaponModuleUnavailable;
            if (!weaponModule.TryGetWeaponMount(request.MountKey, out mount))
                return WeaponCapacitorAllocationFailureReason.MountMissing;
            if (!mount.IsReadyToFire)
                return WeaponCapacitorAllocationFailureReason.WeaponNotReady;

            var reason = ResolveSource(bastion, request, weaponModule, mount, true,
                out sourceModule, out accumulator);
            if (reason != WeaponCapacitorAllocationFailureReason.None)
                return reason;
            if (mount.Definition.EnergyPerShot > accumulator.StoredEnergyUnits)
                return WeaponCapacitorAllocationFailureReason.InsufficientEnergy;
            return WeaponCapacitorAllocationFailureReason.None;
        }

        // Shared by planning and allocation. Planning checks immutable bindings
        // and design limits, not operational availability or stored charge.
        // The caller has already resolved the weapon module and mount.
        internal static WeaponCapacitorAllocationFailureReason ResolveSource(
            Bastion bastion, WeaponCapacitorPulseRequest request, ModuleInstance weaponModule,
            WeaponMountState mount, bool requireOperationalState,
            out ModuleInstance sourceModule, out EnergyAccumulatorState accumulator)
        {
            sourceModule = null;
            accumulator = null;
            WeaponMountFeatureDefinition weapon = mount.Definition;
            if (weapon.EnergyPerShot <= 0 ||
                (weapon.EnergySupplyMode != WeaponEnergySupplyMode.LocalAccumulator &&
                 weapon.EnergySupplyMode != WeaponEnergySupplyMode.SharedAccumulator))
                return WeaponCapacitorAllocationFailureReason.UnsupportedEnergyMode;
            if (string.IsNullOrWhiteSpace(weapon.EnergyAccumulatorKey))
                return WeaponCapacitorAllocationFailureReason.AccumulatorKeyMissing;

            if (weapon.EnergySupplyMode == WeaponEnergySupplyMode.LocalAccumulator)
            {
                if (request.Link != null)
                    return WeaponCapacitorAllocationFailureReason.LocalWeaponMustNotUseLink;
                sourceModule = weaponModule;
            }
            else
            {
                WeaponCapacitorLink link = request.Link;
                if (link == null)
                    return WeaponCapacitorAllocationFailureReason.SharedConnectionMissing;
                if (link.WeaponModuleId != request.WeaponModuleId ||
                    !string.Equals(link.MountKey, request.MountKey, StringComparison.Ordinal) ||
                    !string.Equals(link.AccumulatorKey, weapon.EnergyAccumulatorKey, StringComparison.Ordinal))
                    return WeaponCapacitorAllocationFailureReason.SharedConnectionMismatch;
                if (requireOperationalState && !link.IsConnected)
                    return WeaponCapacitorAllocationFailureReason.SharedConnectionBroken;
                if (!bastion.TryGetModule(link.SourceModuleId, out sourceModule))
                    return WeaponCapacitorAllocationFailureReason.SourceModuleMissing;
                if (requireOperationalState && !IsAvailable(sourceModule))
                    return WeaponCapacitorAllocationFailureReason.SourceModuleUnavailable;
            }

            if (!sourceModule.TryGetEnergyAccumulator(
                    weapon.EnergyAccumulatorKey, out accumulator))
                return WeaponCapacitorAllocationFailureReason.AccumulatorMissing;
            if (weapon.EnergyPerShot > accumulator.Definition.MaxDischargeUnitsPerAction)
                return WeaponCapacitorAllocationFailureReason.DischargeLimitExceeded;
            return WeaponCapacitorAllocationFailureReason.None;
        }

        private static bool IsAvailable(ModuleInstance module) =>
            module.TechnicalState != ModuleTechnicalState.Destroyed &&
            module.ControlState == ModuleControlState.Friendly;

        private static WeaponCapacitorAllocationFailureReason MapBatchFailure(
            CombatResourceBatchFailureReason reason)
        {
            switch (reason)
            {
                case CombatResourceBatchFailureReason.InsufficientEnergy:
                    return WeaponCapacitorAllocationFailureReason.InsufficientEnergy;
                case CombatResourceBatchFailureReason.DischargeLimitExceeded:
                    return WeaponCapacitorAllocationFailureReason.DischargeLimitExceeded;
                case CombatResourceBatchFailureReason.StateChanged:
                    return WeaponCapacitorAllocationFailureReason.StateChanged;
                default:
                    throw new InvalidOperationException(
                        "Unexpected CombatResourceBatch failure for capacitor-only demands: " + reason);
            }
        }

        private sealed class Entry
        {
            public WeaponCapacitorPulseRequest Request { get; }
            public ModuleInstance WeaponModule { get; }
            public WeaponMountState Mount { get; }
            public ModuleInstance SourceModule { get; }
            public EnergyAccumulatorState Accumulator { get; }

            public Entry(
                WeaponCapacitorPulseRequest request,
                ModuleInstance weaponModule,
                WeaponMountState mount,
                ModuleInstance sourceModule,
                EnergyAccumulatorState accumulator)
            {
                Request = request;
                WeaponModule = weaponModule;
                Mount = mount;
                SourceModule = sourceModule;
                Accumulator = accumulator;
            }
        }
    }
}
