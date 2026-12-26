using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Display values from the common battle clock. Unlike BattleTimeSnapshot,
    /// this object is not an authority token for advancing the simulation.
    /// </summary>
    public sealed class BattlePhasePresentationState
    {
        public int TurnNumber { get; }
        public TurnStage Stage { get; }
        public int ActionPhaseCount { get; }
        public int? CurrentActionPhase { get; }

        internal BattlePhasePresentationState(BattleTimeSnapshot time)
        {
            TurnNumber = time.TurnNumber;
            Stage = time.Stage;
            ActionPhaseCount = time.ActionPhaseCount;
            CurrentActionPhase = time.CurrentActionPhase;
        }
    }
}
