using System;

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
        public int TurnNumber { get; }

        public int ActionPhase { get; }

        public long InitialPowerReserve { get; }

        public long EnergyUnitsPerPowerUnitPerPhase { get; }

        public long InitialEnergyUnits { get; }

        public long DirectGridSpentEnergyUnits { get; private set; }

        public long ChargingSpentEnergyUnits { get; private set; }

        public long TotalSpentEnergyUnits =>
            DirectGridSpentEnergyUnits +
            ChargingSpentEnergyUnits;

        public long RemainingEnergyUnits =>
            InitialEnergyUnits - TotalSpentEnergyUnits;

        public bool IsClosed { get; private set; }

        public PhaseGridEnergyBudget(
            BastionPowerDistributionResult powerDistribution,
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase)
        {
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
        }

        public bool TrySpendForDirectGrid(long energyUnits)
        {
            ValidateEnergyAmount(energyUnits);

            if (IsClosed ||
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

            if (IsClosed ||
                energyUnits > RemainingEnergyUnits)
            {
                return false;
            }

            ChargingSpentEnergyUnits += energyUnits;

            return true;
        }

        public void Close()
        {
            IsClosed = true;
        }

        private static void ValidateEnergyAmount(
            long energyUnits)
        {
            if (energyUnits <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(energyUnits));
        }
    }
}