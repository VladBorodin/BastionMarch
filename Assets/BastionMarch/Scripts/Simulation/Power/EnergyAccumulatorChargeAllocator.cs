using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Power
{
    /// <summary>
    /// Calculates accumulator charging without modifying
    /// accumulator states or consuming grid energy.
    /// </summary>
    public static class EnergyAccumulatorChargeAllocator
    {
        public static IReadOnlyList<long> Calculate(
            BastionPowerDistributionResult powerDistribution,
            IReadOnlyList<EnergyAccumulatorState> accumulators,
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase)
        {
            if (powerDistribution == null)
                throw new ArgumentNullException(
                    nameof(powerDistribution));

            if (energyUnitsPerPowerUnitPerPhase <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(energyUnitsPerPowerUnitPerPhase));

            return CalculateCore(
                accumulators,
                turnNumber,
                actionPhase,
                () => checked(
                    Math.Max(0L, powerDistribution.PowerReserve) *
                    energyUnitsPerPowerUnitPerPhase));
        }

        internal static IReadOnlyList<long> CalculateFromEnergy(
            long availableEnergyUnits,
            IReadOnlyList<EnergyAccumulatorState> accumulators,
            int turnNumber,
            int actionPhase)
        {
            if (availableEnergyUnits < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(availableEnergyUnits));

            return CalculateCore(
                accumulators,
                turnNumber,
                actionPhase,
                () => availableEnergyUnits);
        }

        private static IReadOnlyList<long> CalculateCore(
            IReadOnlyList<EnergyAccumulatorState> accumulators,
            int turnNumber,
            int actionPhase,
            Func<long> getAvailableEnergy)
        {
            if (accumulators == null)
                throw new ArgumentNullException(
                    nameof(accumulators));

            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));

            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(actionPhase));

            var grants = new long[accumulators.Count];
            var capacities = new long[accumulators.Count];

            var uniqueAccumulators =
                new HashSet<EnergyAccumulatorState>();

            int activeCount = 0;

            for (int i = 0; i < accumulators.Count; i++)
            {
                EnergyAccumulatorState accumulator =
                    accumulators[i];

                if (accumulator == null)
                    throw new ArgumentException(
                        "Accumulator cannot be null.",
                        nameof(accumulators));

                if (!uniqueAccumulators.Add(accumulator))
                    throw new ArgumentException(
                        "Duplicate accumulator.",
                        nameof(accumulators));

                capacities[i] =
                    accumulator.GetRemainingChargeCapacityForPhase(
                        turnNumber,
                        actionPhase);

                if (capacities[i] > 0)
                    activeCount++;
            }

            if (activeCount == 0)
                return Array.AsReadOnly(grants);

            long remainingEnergy = getAvailableEnergy();

            while (remainingEnergy > 0 && activeCount > 0)
            {
                long share = Math.Max(
                    1L,
                    remainingEnergy / activeCount);

                for (int i = 0; i < capacities.Length; i++)
                {
                    if (remainingEnergy == 0)
                        break;

                    if (capacities[i] == 0)
                        continue;

                    long granted = Math.Min(
                        remainingEnergy,
                        Math.Min(share, capacities[i]));

                    grants[i] += granted;
                    capacities[i] -= granted;
                    remainingEnergy -= granted;

                    if (capacities[i] == 0)
                        activeCount--;
                }
            }

            return Array.AsReadOnly(grants);
        }
    }
}