using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One source's intended actions and existing phase budget; not an authorization.</summary>
    public sealed class BattleFireSourceRequest
    {
        public Guid SourceParticipantId => Mapping.Participant.Id;
        public BastionBattleGridMapping Mapping { get; }
        public PhaseGridEnergyBudget Budget { get; }
        public IReadOnlyList<BattleFireOrder> Orders { get; }

        public BattleFireSourceRequest(BastionBattleGridMapping mapping, PhaseGridEnergyBudget budget,
            IEnumerable<BattleFireOrder> orders)
        {
            Mapping = mapping ?? throw new ArgumentNullException(nameof(mapping));
            if (orders == null)
                throw new ArgumentNullException(nameof(orders));

            var items = orders.ToArray();
            if (items.Any(item => item == null))
                throw new ArgumentException("Orders cannot contain null.", nameof(orders));

            Budget = budget;
            Orders = Array.AsReadOnly(items);
        }
    }
}
