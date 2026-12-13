using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Explicit game-rule input for one boundary. Unknown is the
    /// conservative default, not an open path. No inference from armor HP,
    /// door state or environmental sealing is performed by this contract.</summary>
    public enum BattleInteriorIsolationState
    {
        Unknown,
        Isolated,
        NotIsolated
    }

    public enum BattleInteriorPressureDisposition
    {
        NoUnits,
        Localized,
        NotLocalized,
        IsolationUnknown
    }

    /// <summary>Read-only classification of a reserved game budget at a
    /// boundary. Localized units are excluded from transfer, not consumed
    /// or converted to another category. All other units remain pending;
    /// no disposition establishes access or authorizes damage.</summary>
    public sealed class BattleInteriorIsolationAssessment
    {
        public BattleInteriorEffectBudget Budget { get; }
        public BattleInteriorIsolationState State { get; }
        public BattleInteriorPressureDisposition PressureDisposition { get; }
        public long LocalizedPressureUnits => PressureDisposition == BattleInteriorPressureDisposition.Localized
            ? Budget.PressureUnits : 0L;
        public long PendingPressureUnits => Budget.PressureUnits - LocalizedPressureUnits;
        public long PendingUnits => Budget.TotalUnits - LocalizedPressureUnits;

        internal BattleInteriorIsolationAssessment(BattleInteriorEffectBudget budget,
            BattleInteriorIsolationState state, BattleInteriorPressureDisposition pressureDisposition)
        {
            Budget = budget;
            State = state;
            PressureDisposition = pressureDisposition;
        }
    }

    public static class BattleInteriorIsolationQuery
    {
        public static BattleInteriorIsolationAssessment Assess(BattleInteriorEffectBudget budget,
            BattleInteriorIsolationState state)
        {
            if (budget == null)
                throw new ArgumentNullException(nameof(budget));
            if (!Enum.IsDefined(typeof(BattleInteriorIsolationState), state))
                throw new ArgumentOutOfRangeException(nameof(state));

            var disposition = budget.PressureUnits == 0L ? BattleInteriorPressureDisposition.NoUnits :
                state == BattleInteriorIsolationState.Isolated ? BattleInteriorPressureDisposition.Localized :
                state == BattleInteriorIsolationState.NotIsolated ? BattleInteriorPressureDisposition.NotLocalized :
                BattleInteriorPressureDisposition.IsolationUnknown;
            return new BattleInteriorIsolationAssessment(budget, state, disposition);
        }
    }
}
