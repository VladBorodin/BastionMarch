using System;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Owns the initial battle roster and its common clock.
    /// Does not yet coordinate local BastionTurnSessions or execute world actions.
    /// </summary>
    public sealed class BattleSession
    {
        private readonly TurnCycle _cycle;

        public BattleSpace Space { get; }
        public BattleTimeSnapshot CurrentTime { get; private set; }

        public BattleSession(BattleSpace space, int actionPhaseCount = TurnCycle.DefaultActionPhaseCount)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            _cycle = new TurnCycle(TurnCycle.FirstTurnNumber, actionPhaseCount);
            CurrentTime = new BattleTimeSnapshot(_cycle);
        }

        public TurnTransitionResult TryConfirmPlanning(BattleTimeSnapshot expectedTime)
        {
            ValidateExpectedTime(expectedTime);
            return PublishTransition(_cycle.TryConfirmPlanning());
        }

        public TurnTransitionResult TryAdvanceActionPhase(BattleTimeSnapshot expectedTime)
        {
            ValidateExpectedTime(expectedTime);
            return PublishTransition(_cycle.TryAdvanceActionPhase());
        }

        public TurnTransitionResult TryBeginNextTurn(BattleTimeSnapshot expectedTime)
        {
            ValidateExpectedTime(expectedTime);
            // Local crew planning snapshots belong to the future coordinator,
            // not to this battle-wide clock.
            return PublishTransition(_cycle.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>()));
        }

        private void ValidateExpectedTime(BattleTimeSnapshot expectedTime)
        {
            if (expectedTime == null)
                throw new ArgumentNullException(nameof(expectedTime));

            if (!ReferenceEquals(CurrentTime, expectedTime))
                throw new InvalidOperationException("Battle time snapshot is stale or belongs to another session.");
        }

        private TurnTransitionResult PublishTransition(TurnTransitionResult result)
        {
            if (result.IsSuccess)
                CurrentTime = new BattleTimeSnapshot(_cycle);

            return result;
        }
    }
}
