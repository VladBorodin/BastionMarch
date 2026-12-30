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

            CommitPreparedMovementPhase(expectedTime, result);
            return result;
        }

        // The coordinator prepares movement before executing any local phase.
        // Do not re-assess propulsion after those phases have changed the world.
        internal void CommitPreparedMovementPhase(BattleTimeSnapshot expectedTime, BattleMovementResult result,
            bool endTurnAfterPhase = false)
        {
            ValidateExpectedTime(expectedTime);

            if (CurrentTime.Stage != TurnStage.ActionResolution || result == null || !result.IsSuccess)
                throw new InvalidOperationException("Only approved movement in an active phase can be committed.");

            TurnTransitionResult transition = _cycle.TryAdvanceActionPhase(null, endTurnAfterPhase);

            if (!transition.IsSuccess)
                throw new InvalidOperationException("Prepared movement phase could not advance.");

            Space = result.Space;
            PublishTransition(transition);
        }

        public TurnTransitionResult TryBeginNextTurn(BattleTimeSnapshot expectedTime) =>
            TryBeginNextTurn(expectedTime, CurrentTime.ActionPhaseCount);

        internal TurnTransitionResult TryBeginNextTurn(BattleTimeSnapshot expectedTime, int actionPhaseCount)
        {
            ValidateExpectedTime(expectedTime);
            // Local crew planning snapshots belong to the future coordinator,
            // not to this battle-wide clock.
            return PublishTransition(_cycle.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>(), null, actionPhaseCount));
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
