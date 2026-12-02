using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Owns the current spatial roster and its common clock.
    /// Resolves spatial movement, but does not yet coordinate local BastionTurnSessions.
    /// </summary>
    public sealed class BattleSession
    {
        private readonly TurnCycle _cycle;
        private readonly BrigadeWorkProfileCatalog _propulsionProfiles;

        public BattleSpace Space { get; private set; }
        public BattleTimeSnapshot CurrentTime { get; private set; }

        // Null preserves explicit scenario-only limits until local sessions are coordinated.
        public BattleSession(BattleSpace space, int actionPhaseCount = TurnCycle.DefaultActionPhaseCount,
            BrigadeWorkProfileCatalog propulsionProfiles = null)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            _propulsionProfiles = propulsionProfiles;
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

        public BattleMovementResult TryResolveMovementPhase(BattleTimeSnapshot expectedTime, IEnumerable<BattleMoveRequest> requests)
        {
            ValidateExpectedTime(expectedTime);

            if (requests == null)
                throw new ArgumentNullException(nameof(requests));

            if (CurrentTime.Stage != TurnStage.ActionResolution)
                return BattleMovementResult.Rejected(Space, BattleMovementFailureReason.ActionPhaseNotActive);

            BattleMovementResult result = BattleMovementBatch.Prepare(Space, requests, _propulsionProfiles);

            if (!result.IsSuccess)
                return result;

            ValidateExpectedTime(expectedTime);
            TurnTransitionResult transition = _cycle.TryAdvanceActionPhase();

            if (!transition.IsSuccess)
                throw new InvalidOperationException("Prepared movement phase could not advance.");

            Space = result.Space;
            PublishTransition(transition);
            return result;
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
