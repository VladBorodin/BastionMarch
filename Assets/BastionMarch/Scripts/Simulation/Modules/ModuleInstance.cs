using System;
using System.Collections;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Power;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Modules
{
    public sealed class ModuleInstance
    {
        private readonly HashSet<Guid> _occupyingBrigadeIds =
            new();

        private readonly HashSet<Guid> _workingBrigadeIds =
            new();

        public Guid Id { get; }
        public ModuleDefinition Definition { get; }

        public GridPosition Position { get; }

        public int CurrentDurability { get; private set; }

        public ModuleControlState ControlState { get; private set; }

        // Physical presence and work assignment are independent of eligibility
        // to perform routine work in this compartment.
        internal bool CanHostRoutineWork => TechnicalState != ModuleTechnicalState.Destroyed &&
            ControlState == ModuleControlState.Friendly;

        public ModulePowerMode RequestedPowerMode { get; private set; }

        public ModulePowerMode EffectivePowerMode { get; private set; }

        /// <summary>
        /// Текущий фактический режим.
        /// Оставлено как короткое представление EffectivePowerMode.
        /// </summary>
        public ModulePowerMode PowerMode => EffectivePowerMode;

        public PowerPriority PowerPriority { get; private set; }

        public bool IsManuallyPoweredOff => RequestedPowerMode == ModulePowerMode.Offline;

        public int RequestedContinuousPowerDemand => GetContinuousPowerDemand(RequestedPowerMode);

        public int CurrentContinuousPowerDemand => GetContinuousPowerDemand(EffectivePowerMode);
        
        /// <summary>
        /// Бригады, физически находящиеся в отсеке. Живое представление без права записи.
        /// </summary>
        public IReadOnlyCollection<Guid> OccupyingBrigadeIds { get; }

        /// <summary>
        /// Бригады, занявшие рабочие места в отсеке.
        /// Рабочая бригада всегда также является находящейся в отсеке.
        /// </summary>
        public IReadOnlyCollection<Guid> WorkingBrigadeIds { get; }

        private readonly Dictionary<string, WeaponMountState>
            _weaponMountsByKey =
                new Dictionary<string, WeaponMountState>(
                    StringComparer.Ordinal);

        public IReadOnlyCollection<WeaponMountState> WeaponMounts =>
            _weaponMountsByKey.Values.ToArray();

        /// <summary>Null for modules without an ammunition-storage feature.</summary>
        public AmmoStorageState AmmoStorage { get; }

        /// <summary>Current immutable snapshot; only the simulation owner commits changes.</summary>
        public ShieldModuleState Shield { get; private set; }

        internal bool TryRequestShieldConfiguration(BastionHullMask hull,
            ShieldCoverageMode mode, GridDirection? direction)
        {
            if (Shield == null || TechnicalState == ModuleTechnicalState.Destroyed ||
                ControlState != ModuleControlState.Friendly)
                return false;
            if (direction.HasValue && direction.Value != GridDirection.Left &&
                direction.Value != GridDirection.Right && direction.Value != GridDirection.Up &&
                direction.Value != GridDirection.Down)
                return false;
            if (!Shield.TryRequestConfiguration(hull, Position, mode, direction, out var next))
                return false;
            Shield = next;
            return true;
        }

        // The current phase grant is an upper bound; live shutdown, damage
        // and loss of control cannot be bypassed by the stored allocation.
        internal bool HasShieldMaintenancePower(PhaseGridEnergyBudget budget) =>
            Shield != null && budget != null && !budget.IsClosed &&
            TechnicalState != ModuleTechnicalState.Destroyed &&
            ControlState == ModuleControlState.Friendly &&
            RequestedPowerMode == ModulePowerMode.Active &&
            EffectivePowerMode == ModulePowerMode.Active &&
            budget.WasGrantedActivePower(Id);

        internal void ApplyShieldContact(PhaseGridEnergyBudget budget, BattleShieldContactAssessment assessment)
        {
            if (assessment.Status != BattleShieldContactStatus.Assessed ||
                assessment.Geometry.ModuleId != Id || !ReferenceEquals(Shield, assessment.Geometry.Shield) ||
                !HasShieldMaintenancePower(budget))
                throw new InvalidOperationException("Shield changed during contact resolution.");
            Shield = Shield.ApplyDirectedContact(assessment.Protection);
        }

        // Called only during aggregate phase finalization, before budget close.
        internal void ResolveShieldPhase(PhaseGridEnergyBudget budget)
        {
            if (!HasShieldMaintenancePower(budget))
                return;
            var next = Shield.AssessPhase(true, budget.RemainingEnergyUnits, out long spent);
            if (spent > 0 && !budget.TrySpendForShieldCharging(spent))
                throw new InvalidOperationException("The phase budget rejected shield charging.");
            Shield = next;
        }

        private readonly Dictionary<string, EnergyAccumulatorState>
            _energyAccumulatorsByKey = new Dictionary<string, EnergyAccumulatorState>(
                StringComparer.Ordinal);

        public IReadOnlyCollection<EnergyAccumulatorState> EnergyAccumulators =>
            _energyAccumulatorsByKey.Values.ToArray();

        public bool TryGetEnergyAccumulator(
            string accumulatorKey,
            out EnergyAccumulatorState state)
        {
            if (string.IsNullOrWhiteSpace(accumulatorKey))
            {
                state = null;
                return false;
            }

            return _energyAccumulatorsByKey.TryGetValue(accumulatorKey, out state);
        }

        public bool TryGetWeaponMount(
            string mountKey,
            out WeaponMountState state)
        {
            if (string.IsNullOrWhiteSpace(mountKey))
            {
                state = null;
                return false;
            }

            return _weaponMountsByKey.TryGetValue(
                mountKey, out state);
        }

        public ModuleTechnicalState TechnicalState
        {
            get
            {
                if (CurrentDurability <= 0)
                {
                    return ModuleTechnicalState.Destroyed;
                }

                if (CurrentDurability <= Definition.CriticalDurabilityThreshold)
                {
                    return ModuleTechnicalState.Critical;
                }

                if (CurrentDurability <= Definition.DamagedDurabilityThreshold)
                {
                    return ModuleTechnicalState.Damaged;
                }

                return ModuleTechnicalState.Operational;
            }
        }

        public ModuleInstance(
            ModuleDefinition definition,
            GridPosition position)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            OccupyingBrigadeIds = new BrigadeMembershipView(_occupyingBrigadeIds);
            WorkingBrigadeIds = new BrigadeMembershipView(_workingBrigadeIds);

            Id = Guid.NewGuid();
            Position = position;
            CurrentDurability = definition.MaxDurability;
            ControlState = ModuleControlState.Friendly;
            RequestedPowerMode = ModulePowerMode.Standby;
            EffectivePowerMode = ModulePowerMode.Standby;
            PowerPriority = PowerPriority.Normal;

            if (definition.TryGetFeature<ShieldModuleFeatureDefinition>(out var shield))
                Shield = new ShieldModuleState(shield);

            AmmoStorageFeatureDefinition[] storageFeatures =
                definition.GetFeatures<AmmoStorageFeatureDefinition>().ToArray();

            if (storageFeatures.Length > 1)
            {
                throw new ArgumentException(
                    "Multiple ammunition storage features in one module are not supported.",
                    nameof(definition));
            }

            if (storageFeatures.Length == 1)
                AmmoStorage = new AmmoStorageState(storageFeatures[0]);

            foreach (EnergyAccumulatorFeatureDefinition accumulator
                in definition.GetFeatures<EnergyAccumulatorFeatureDefinition>())
            {
                if (_energyAccumulatorsByKey.ContainsKey(accumulator.AccumulatorKey))
                {
                    throw new ArgumentException(
                        "Duplicate energy accumulator key.", nameof(definition));
                }

                _energyAccumulatorsByKey.Add(
                    accumulator.AccumulatorKey,
                    new EnergyAccumulatorState(accumulator));
            }

            foreach (WeaponMountFeatureDefinition mount
                in definition.GetFeatures<WeaponMountFeatureDefinition>())
            {
                if (_weaponMountsByKey.ContainsKey(mount.MountKey))
                {
                    throw new ArgumentException(
                        "Duplicate weapon mount key.",
                        nameof(definition));
                }

                _weaponMountsByKey.Add(
                    mount.MountKey,
                    new WeaponMountState(mount));
            }
        }

        /// <summary>
        /// Устанавливает желаемый режим модуля.
        ///
        /// Это команда игрока. Автоматическое распределение энергии
        /// может понизить эффективный режим, но не должно изменять запрос.
        /// </summary>
        public void SetPowerMode(ModulePowerMode powerMode)
        {
            ValidatePowerMode(powerMode);

            RequestedPowerMode = powerMode;

            // Сразу отражаем приказ игрока.
            // После этого распределитель энергии может понизить режим.
            EffectivePowerMode = powerMode;
        }

        internal void ApplyPowerAllocation(
            ModulePowerMode effectivePowerMode)
        {
            ValidatePowerMode(effectivePowerMode);

            if (effectivePowerMode > RequestedPowerMode)
            {
                throw new InvalidOperationException(
                    "Effective power mode cannot exceed requested power mode.");
            }

            EffectivePowerMode = effectivePowerMode;
        }

        private int GetContinuousPowerDemand(
            ModulePowerMode powerMode)
        {
            switch (powerMode)
            {
                case ModulePowerMode.Offline:
                    return 0;

                case ModulePowerMode.Standby:
                    return Definition.IdlePowerConsumption;

                case ModulePowerMode.Active:
                    return Definition.ActivePowerConsumption;

                default:
                    throw new InvalidOperationException(
                        $"Unsupported power mode: {powerMode}.");
            }
        }

        private static void ValidatePowerMode(
            ModulePowerMode powerMode)
        {
            if (!Enum.IsDefined(
                    typeof(ModulePowerMode),
                    powerMode))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(powerMode));
            }
        }

        public void SetPowerPriority(PowerPriority powerPriority)
        {
            if (!Enum.IsDefined(
                    typeof(PowerPriority),
                    powerPriority))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(powerPriority));
            }

            PowerPriority = powerPriority;
        }

        public void ApplyDamage(int damage)
        {
            if (damage < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(damage));
            }

            CurrentDurability = Math.Max(
                0,
                CurrentDurability - damage);
        }

        public void RestoreDurability(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }

            CurrentDurability = (int)Math.Min(
                Definition.MaxDurability,
                (long)CurrentDurability + amount);
        }

        public void SetControlState(ModuleControlState controlState)
        {
            ControlState = controlState;
        }

        internal bool AddOccupyingBrigade(
            Guid brigadeId)
        {
            ValidateBrigadeId(brigadeId);

            return _occupyingBrigadeIds.Add(
                brigadeId);
        }

        internal bool RemoveOccupyingBrigade(
            Guid brigadeId)
        {
            _workingBrigadeIds.Remove(
                brigadeId);

            return _occupyingBrigadeIds.Remove(
                brigadeId);
        }

        internal bool StartBrigadeWork(
            Guid brigadeId)
        {
            ValidateBrigadeId(brigadeId);

            if (!_occupyingBrigadeIds.Contains(
                    brigadeId))
            {
                throw new InvalidOperationException(
                    "A brigade must occupy the module before starting work.");
            }

            return _workingBrigadeIds.Add(
                brigadeId);
        }

        internal bool StopBrigadeWork(
            Guid brigadeId)
        {
            return _workingBrigadeIds.Remove(
                brigadeId);
        }

        // The wrapper never exposes the backing set. ICollection.Contains keeps
        // LINQ membership checks on the HashSet fast, without allocating snapshots.
        private sealed class BrigadeMembershipView : IReadOnlyCollection<Guid>, ICollection<Guid>
        {
            private readonly HashSet<Guid> _members;

            internal BrigadeMembershipView(HashSet<Guid> members)
            {
                _members = members;
            }

            public int Count => _members.Count;
            public IEnumerator<Guid> GetEnumerator() => _members.GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            bool ICollection<Guid>.IsReadOnly => true;
            bool ICollection<Guid>.Contains(Guid item) => _members.Contains(item);
            void ICollection<Guid>.CopyTo(Guid[] array, int arrayIndex) => _members.CopyTo(array, arrayIndex);
            void ICollection<Guid>.Add(Guid item) => throw new NotSupportedException();
            bool ICollection<Guid>.Remove(Guid item) => throw new NotSupportedException();
            void ICollection<Guid>.Clear() => throw new NotSupportedException();
        }

        private static void ValidateBrigadeId(
            Guid brigadeId)
        {
            if (brigadeId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Brigade id cannot be empty.",
                    nameof(brigadeId));
            }
        }
    }
}