using System;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Mutable stored energy of one installed battery or capacitor.
    /// No generator/grid connection, transfer path, weapon, heat or automatic
    /// Action Phase update is implemented here.
    ///
    /// TryChargeForPhase accepts only energy ALREADY granted by a future
    /// power-allocation system. It limits aggregate charging within one phase.
    /// TryDischarge represents ONE action; allocation of several simultaneous
    /// actions is a separate future responsibility.
    /// </summary>
    public sealed class EnergyAccumulatorState
    {
        public EnergyAccumulatorFeatureDefinition Definition { get; }
        public string AccumulatorKey => Definition.AccumulatorKey;
        public long StoredEnergyUnits { get; private set; }
        public long FreeEnergyUnits =>
            Definition.CapacityEnergyUnits - StoredEnergyUnits;

        private int _lastChargedTurnNumber;
        private int _lastChargedActionPhase;
        private long _chargedEnergyUnitsThisPhase;
        private bool _canPrime;

        public EnergyAccumulatorState(
            EnergyAccumulatorFeatureDefinition definition,
            long initialStoredEnergyUnits = 0)
        {
            Definition = definition ??
                throw new ArgumentNullException(nameof(definition));

            if (initialStoredEnergyUnits < 0 ||
                initialStoredEnergyUnits > definition.CapacityEnergyUnits)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialStoredEnergyUnits));
            }

            StoredEnergyUnits = initialStoredEnergyUnits;
            _canPrime = initialStoredEnergyUnits == 0;
        }

        // Scenario setup only, before a fresh installed bank has taken part
        // in a phase. This never renews an exhausted or previously used bank.
        internal void PrimeBeforeDeployment()
        {
            if (!_canPrime || _lastChargedTurnNumber!=0 || StoredEnergyUnits!=0)
                throw new InvalidOperationException("The accumulator has already been commissioned.");
            _canPrime=false;
            StoredEnergyUnits=Definition.CapacityEnergyUnits;
        }
        public long GetRemainingChargeCapacityForPhase(
            int turnNumber,
            int actionPhase)
        {
            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));

            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(actionPhase));

            if (_lastChargedTurnNumber > 0 &&
                (turnNumber < _lastChargedTurnNumber ||
                (turnNumber == _lastChargedTurnNumber &&
                actionPhase < _lastChargedActionPhase)))
            {
                throw new InvalidOperationException(
                    "Cannot charge in an earlier Action Phase.");
            }

            bool samePhase =
                turnNumber == _lastChargedTurnNumber &&
                actionPhase == _lastChargedActionPhase;

            long alreadyCharged = samePhase
                ? _chargedEnergyUnitsThisPhase
                : 0;

            long remainingChargeLimit =
                Definition.MaxChargeUnitsPerPhase - alreadyCharged;

            return Math.Min(
                FreeEnergyUnits,
                remainingChargeLimit);
        }
        /// <summary>
        /// Charge an amount granted by an external energy source in one phase.
        /// Repeated calls for the same phase share ONE charge-rate budget.
        /// Failed calls do not change energy or consume the rate budget.
        /// </summary>
        public bool TryChargeForPhase(
            int turnNumber,
            int actionPhase,
            long energyUnits)
        {
            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));

            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(actionPhase));

            if (energyUnits <= 0)
                throw new ArgumentOutOfRangeException(nameof(energyUnits));

            long remainingCapacity =
                GetRemainingChargeCapacityForPhase(
                    turnNumber,
                    actionPhase);

            if (energyUnits > remainingCapacity)
                return false;

            bool samePhase =
                turnNumber == _lastChargedTurnNumber &&
                actionPhase == _lastChargedActionPhase;

            long alreadyCharged = samePhase
                ? _chargedEnergyUnitsThisPhase
                : 0;

            StoredEnergyUnits += energyUnits;

            _lastChargedTurnNumber = turnNumber;
            _lastChargedActionPhase = actionPhase;

            _chargedEnergyUnitsThisPhase =
                alreadyCharged + energyUnits;

            return true;
        }
        /// <summary>
        /// Consume energy for ONE confirmed action, subject to the pulse limit.
        /// Does not create a weapon shot and does not change the charging budget.
        /// </summary>
        public bool TryDischarge(long energyUnits)
        {
            if (energyUnits <= 0)
                throw new ArgumentOutOfRangeException(nameof(energyUnits));

            if (energyUnits > Definition.MaxDischargeUnitsPerAction ||
                energyUnits > StoredEnergyUnits)
            {
                return false;
            }

            StoredEnergyUnits -= energyUnits;
            return true;
        }
    }
}
