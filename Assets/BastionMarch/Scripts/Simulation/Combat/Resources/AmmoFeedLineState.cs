using System;

namespace BastionMarch.Simulation.Combat.Resources
{
    /// <summary>
    /// Operational status of one installed feed line. Repairs are applied
    /// one authorized work phase at a time by a future crew/order subsystem.
    /// Does not move, reserve or create ammunition packages.
    /// </summary>
    public sealed class AmmoFeedLineState
    {
        public AmmoFeedLineDefinition Definition { get; }
        public bool IsOperational { get; private set; } = true;
        public int RemainingRepairWorkPhases { get; private set; }

        public AmmoFeedLineState(AmmoFeedLineDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        }

        public bool TryDamage()
        {
            if (!IsOperational)
                return false;

            IsOperational = false;
            RemainingRepairWorkPhases = Definition.RepairWorkPhases;
            return true;
        }

        public bool TryApplyRepairWorkPhase()
        {
            if (IsOperational || RemainingRepairWorkPhases <= 0)
                return false;

            RemainingRepairWorkPhases--;
            if (RemainingRepairWorkPhases == 0)
                IsOperational = true;
            return true;
        }
    }
}
