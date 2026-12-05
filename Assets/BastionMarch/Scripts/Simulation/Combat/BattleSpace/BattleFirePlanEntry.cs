using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One immutable fire intention and its source layout, without a phase budget.</summary>
    public sealed class BattleFirePlanEntry
    {
        public BastionBattleGridMapping Mapping { get; }
        public BattleFireOrder Order { get; }

        public BattleFirePlanEntry(BastionBattleGridMapping mapping, BattleFireOrder order)
        {
            Mapping = mapping ?? throw new ArgumentNullException(nameof(mapping));
            Order = order ?? throw new ArgumentNullException(nameof(order));
        }
    }
}
