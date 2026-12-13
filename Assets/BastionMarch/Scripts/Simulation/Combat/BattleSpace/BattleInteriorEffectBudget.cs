using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Explicit allocation of abstract game units from one budget.
    /// The categories are independent accounting entries, not damage results,
    /// physical quantities, or permission to apply or propagate an effect.
    /// No default allocation is inferred from a weapon or a target.</summary>
    public sealed class BattleInteriorEffectBudget
    {
        public long TotalUnits { get; }
        public long StructuralUnits { get; }
        public long FragmentUnits { get; }
        public long PressureUnits { get; }
        public long UnassignedUnits { get; }
        public long AssignedUnits => TotalUnits - UnassignedUnits;

        public BattleInteriorEffectBudget(long totalUnits, long structuralUnits,
            long fragmentUnits, long pressureUnits)
        {
            if (totalUnits < 0L)
                throw new ArgumentOutOfRangeException(nameof(totalUnits));
            // Subtract from the remainder rather than adding arbitrary longs.
            // Even extreme values cannot overflow and authorize extra units.
            long remaining = totalUnits;
            remaining = Reserve(remaining, structuralUnits, nameof(structuralUnits));
            remaining = Reserve(remaining, fragmentUnits, nameof(fragmentUnits));
            remaining = Reserve(remaining, pressureUnits, nameof(pressureUnits));

            TotalUnits = totalUnits;
            StructuralUnits = structuralUnits;
            FragmentUnits = fragmentUnits;
            PressureUnits = pressureUnits;
            UnassignedUnits = remaining;
        }

        private static long Reserve(long remaining, long units, string parameter)
        {
            if (units < 0L || units > remaining)
                throw new ArgumentOutOfRangeException(parameter);
            return remaining - units;
        }
    }
}
