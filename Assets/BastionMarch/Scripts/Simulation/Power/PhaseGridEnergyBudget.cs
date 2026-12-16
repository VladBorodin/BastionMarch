using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Power
{
    /// <summary>
    /// Shared grid energy budget for one Action Phase.
    /// Uses surplus power after continuous consumers.
    ///
    /// Stored accumulator energy is not part of this budget.
    /// Does not execute weapon actions or charge accumulators.
    /// </summary>
    public sealed class PhaseGridEnergyBudget
    {
        private readonly HashSet<Guid> _poweredModuleIds = new HashSet<Guid>();

        private readonly HashSet<Guid> _activeModuleIds = new HashSet<Guid>();

        private readonly HashSet<Guid> _allocatedRequestIds = new HashSet<Guid>();

        private readonly HashSet<(Guid ModuleId, string MountKey)> _allocatedWeapons = new HashSet<(Guid ModuleId, string MountKey)>();
        
        private readonly HashSet<Guid> _executedWeaponRequestIds = new HashSet<Guid>();

        private readonly HashSet<Guid> _executedWeaponBrigades = new HashSet<Guid>();

        private readonly HashSet<(Guid ModuleId, string MountKey)> _executedWeapons = new HashSet<(Guid ModuleId, string MountKey)>();
        
        public int TurnNumber { get; }

        public int ActionPhase { get; }

        public BastionPowerDistributionResult PowerDistribution { get; }

        public long InitialPowerReserve { get; }

        public long EnergyUnitsPerPowerUnitPerPhase { get; }

        public long InitialEnergyUnits { get; }

        public long DirectGridSpentEnergyUnits { get; private set; }

        public long ChargingSpentEnergyUnits { get; private set; }

        public long ShieldChargingSpentEnergyUnits { get; private set; }

        public long TotalSpentEnergyUnits =>
            DirectGridSpentEnergyUnits +
            ChargingSpentEnergyUnits + ShieldChargingSpentEnergyUnits;

        public long RemainingEnergyUnits =>
            InitialEnergyUnits - TotalSpentEnergyUnits;

        public bool IsClosed { get; private set; }

        // The aggregate supplies a live authority check, including budgets created
        // before a session claimed the Bastion. Standalone budgets remain usable.
        private readonly Action<object> _requireCloseAuthority;
        private readonly Func<bool> _isBattleFaulted;

        private bool CannotMutate => IsClosed || (_isBattleFaulted?.Invoke() ?? false);

        public PhaseGridEnergyBudget(
            BastionPowerDistributionResult powerDistribution,
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase)
            : this(powerDistribution, turnNumber, actionPhase, energyUnitsPerPowerUnitPerPhase, null)
        {
        }

        internal PhaseGridEnergyBudget(
            BastionPowerDistributionResult powerDistribution,
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase,
            Action<object> requireCloseAuthority, Func<bool> isBattleFaulted = null)
        {
            _requireCloseAuthority = requireCloseAuthority;
            _isBattleFaulted = isBattleFaulted;
            if (powerDistribution == null)
                throw new ArgumentNullException(
                    nameof(powerDistribution));

            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));

            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(actionPhase));

            if (energyUnitsPerPowerUnitPerPhase <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(energyUnitsPerPowerUnitPerPhase));

            PowerDistribution = powerDistribution;
            TurnNumber = turnNumber;

            ActionPhase = actionPhase;

            EnergyUnitsPerPowerUnitPerPhase =
                energyUnitsPerPowerUnitPerPhase;

            InitialPowerReserve = Math.Max(
                0L,
                powerDistribution.PowerReserve);

            InitialEnergyUnits = checked(
                InitialPowerReserve *
                EnergyUnitsPerPowerUnitPerPhase);
        
            foreach (ModulePowerAllocation allocation in powerDistribution.Allocations)
            {
                if (allocation.EffectiveMode != ModulePowerMode.Offline)
                {
                    _poweredModuleIds.Add(allocation.ModuleId);
                }

                if (allocation.EffectiveMode == ModulePowerMode.Active)
                {
                    _activeModuleIds.Add(allocation.ModuleId);
                }
            }
        }

        public bool TrySpendForDirectGrid(long energyUnits)
        {
            ValidateEnergyAmount(energyUnits);

            if (CannotMutate ||
                energyUnits > RemainingEnergyUnits)
            {
                return false;
            }

            DirectGridSpentEnergyUnits += energyUnits;

            return true;
        }

        public bool TrySpendForCharging(long energyUnits)
        {
            ValidateEnergyAmount(energyUnits);

            if (CannotMutate ||
                energyUnits > RemainingEnergyUnits)
            {
                return false;
            }

            ChargingSpentEnergyUnits += energyUnits;

            return true;
        }

        internal bool TrySpendForShieldCharging(long energyUnits)
        {
            ValidateEnergyAmount(energyUnits);
            if (CannotMutate || energyUnits > RemainingEnergyUnits)
                return false;
            ShieldChargingSpentEnergyUnits += energyUnits;
            return true;
        }

        internal bool WasGrantedActivePower(Guid moduleId)
        {
            return _activeModuleIds.Contains(moduleId);
        }

        internal bool WasGrantedChargingPower(Guid moduleId)
        {
            return _poweredModuleIds.Contains(moduleId);
        }

        internal bool HasDirectGridAllocation(
            Guid requestId,
            Guid moduleId,
            string mountKey)
        {
            return _allocatedRequestIds.Contains(requestId) ||
                _allocatedWeapons.Contains((moduleId, mountKey));
        }

        internal bool TrySpendForDirectGridBatch(
            long energyUnits,
            IReadOnlyList<(
                Guid RequestId,
                Guid ModuleId,
                string MountKey)> claims)
        {
            ValidateEnergyAmount(energyUnits);

            if (claims == null)
                throw new ArgumentNullException(nameof(claims));

            if (claims.Count == 0)
                throw new ArgumentException(
                    "At least one claim is required.",
                    nameof(claims));

            if (CannotMutate || energyUnits > RemainingEnergyUnits)
                return false;

            var requestIds = new HashSet<Guid>();

            var weapons =
                new HashSet<(Guid ModuleId, string MountKey)>();

            foreach (var claim in claims)
            {
                if (!_activeModuleIds.Contains(claim.ModuleId) ||
                    HasDirectGridAllocation(
                        claim.RequestId,
                        claim.ModuleId,
                        claim.MountKey) ||
                    !requestIds.Add(claim.RequestId) ||
                    !weapons.Add((claim.ModuleId, claim.MountKey)))
                {
                    return false;
                }
            }

            if (!TrySpendForDirectGrid(energyUnits))
                return false;

            _allocatedRequestIds.UnionWith(requestIds);
            _allocatedWeapons.UnionWith(weapons);

            return true;
        }

        public void Close()
        {
            Close(null);
        }

        internal void Close(object authority)
        {
            _requireCloseAuthority?.Invoke(authority);
            if (_isBattleFaulted?.Invoke() == true)
                throw new InvalidOperationException("Faulted battle budget cannot be closed.");
            IsClosed = true;
        }

        internal bool HasExecutedWeaponAction(Guid requestId, Guid moduleId, string mountKey)
        {
            return _executedWeaponRequestIds.Contains(requestId) ||
                _executedWeapons.Contains((moduleId, mountKey));
        }

        internal bool HasExecutedWeaponBrigade(Guid brigadeId)
        {
            return _executedWeaponBrigades.Contains(brigadeId);
        }

        internal void RecordExecutedWeaponAction(
            Guid requestId,
            Guid moduleId,
            string mountKey,
            Guid? brigadeId = null)
        {
            if (_isBattleFaulted?.Invoke() == true)
                throw new InvalidOperationException("Faulted battle budget cannot record weapon actions.");
            if (IsClosed || HasExecutedWeaponAction(requestId, moduleId, mountKey))
                throw new InvalidOperationException("Cannot record a duplicate or closed-phase weapon action.");

            if (brigadeId.HasValue && HasExecutedWeaponBrigade(brigadeId.Value))
                throw new InvalidOperationException("Brigade has already executed a weapon action.");

            _executedWeaponRequestIds.Add(requestId);
            _executedWeapons.Add((moduleId, mountKey));

            if (brigadeId.HasValue)
                _executedWeaponBrigades.Add(brigadeId.Value);
        }

        private static void ValidateEnergyAmount(long energyUnits)
        {
            if (energyUnits <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(energyUnits));
        }
    }
}