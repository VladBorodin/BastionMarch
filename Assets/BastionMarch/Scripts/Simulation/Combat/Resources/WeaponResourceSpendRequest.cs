using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// One resource consumption action, without creating or confirming a shot.
    /// May use ammunition, accumulated energy, or both.
    /// </summary>
    public sealed class WeaponResourceSpendRequest
    {
        public Guid RequestId { get; }
        public WeaponMagazineState Magazine { get; }
        public int Rounds { get; }
        public EnergyAccumulatorState Accumulator { get; }
        public long EnergyUnits { get; }

        public WeaponResourceSpendRequest(
            Guid requestId,
            WeaponMagazineState magazine,
            int rounds,
            EnergyAccumulatorState accumulator,
            long energyUnits)
        {
            if (requestId == Guid.Empty)
                throw new ArgumentException("Request id is required.", nameof(requestId));
            if (rounds < 0)
                throw new ArgumentOutOfRangeException(nameof(rounds));
            if (energyUnits < 0)
                throw new ArgumentOutOfRangeException(nameof(energyUnits));
            if (rounds == 0 && energyUnits == 0)
                throw new ArgumentException("At least one resource must be consumed.");
            if (rounds > 0 && magazine == null)
                throw new ArgumentNullException(nameof(magazine));
            if (energyUnits > 0 && accumulator == null)
                throw new ArgumentNullException(nameof(accumulator));
            if (rounds == 0 && magazine != null)
                throw new ArgumentException("Magazine is unused when rounds is zero.", nameof(magazine));
            if (energyUnits == 0 && accumulator != null)
                throw new ArgumentException("Accumulator is unused when energy is zero.", nameof(accumulator));

            RequestId = requestId;
            Magazine = magazine;
            Rounds = rounds;
            Accumulator = accumulator;
            EnergyUnits = energyUnits;
        }
    }
}
