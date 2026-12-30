using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Immutable shared time captured by a particular BattleSession.
    /// A snapshot is also the token for a single time transition.
    /// </summary>
    public sealed class BattleTimeSnapshot
    {
        public int TurnNumber { get; }
        public TurnStage Stage { get; }
        public int ActionPhaseCount { get; }
        public int ResolvedActionPhaseCount { get; }
        public int? CurrentActionPhase { get; }

        internal BattleTimeSnapshot(TurnCycle cycle)
        {
            TurnNumber = cycle.TurnNumber;
            Stage = cycle.Stage;
            ActionPhaseCount = cycle.ActionPhaseCount;
            ResolvedActionPhaseCount = cycle.ResolvedActionPhaseCount;
            CurrentActionPhase = cycle.CurrentActionPhase;
        }
    }
}
