using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Coordinates one local session per Bastion with one shared battle clock.
    /// Movement is prepared from the start-of-phase state before local execution.
    /// A world-wide rollback is not available; unexpected commit errors fault the battle.
    /// </summary>
    public sealed class BattleTurnCoordinator
    {
        private readonly BattleSession _battle;
        private readonly BrigadeWorkProfileCatalog _profiles;
        private readonly SortedDictionary<Guid, BastionTurnSession> _localSessions = new();

        public BattleSpace Space => _battle.Space;
        public BattleTimeSnapshot CurrentTime => _battle.CurrentTime;
        public bool IsFaulted { get; private set; }

        public BattleTurnCoordinator(BattleSpace space, BrigadeWorkProfileCatalog profiles,
            int actionPhaseCount = TurnCycle.DefaultActionPhaseCount)
        {
            _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            _battle = new BattleSession(space, actionPhaseCount, profiles);

            foreach (BattleParticipant participant in space.Participants)
            {
                if (participant.Bastion == null)
                    continue;

                var session = new BastionTurnSession(participant.Bastion, profiles, actionPhaseCount);
                session.BindToBattle();
                _localSessions.Add(participant.Id, session);
            }
        }

        // Planning and local result inspection are still handled by BastionTurnSession.
        // Its public transition methods are disabled while managed by this coordinator.
        public bool TryGetLocalSession(Guid participantId, out BastionTurnSession session)
        {
            return _localSessions.TryGetValue(participantId, out session);
        }

        public bool TryConfirmPlanning(BattleTimeSnapshot expectedTime, out Guid? failedParticipantId)
        {
            ValidateBoundary(expectedTime, TurnStage.Planning);
            failedParticipantId = null;

            foreach (var item in _localSessions)
            {
                if (!TurnPlanValidator.Assess(item.Value.Cycle, item.Value.Draft).IsValid)
                {
                    failedParticipantId = item.Key;
                    return false;
                }
            }

            try
            {
                foreach (BastionTurnSession session in _localSessions.Values)
                {
                    if (!session.ConfirmPlanningForBattle().IsSuccess)
                        throw new InvalidOperationException("Prepared local plan could not be confirmed.");
                }

                if (!_battle.TryConfirmPlanning(expectedTime).IsSuccess)
                    throw new InvalidOperationException("Prepared battle planning could not be confirmed.");

                ValidateAlignment();
                return true;
            }
            catch
            {
                IsFaulted = true;
                throw;
            }
        }

        public BattleMovementResult TryResolvePhase(BattleTimeSnapshot expectedTime, IEnumerable<BattleMoveRequest> requests)
        {
            return TryResolveSpatialPhase(expectedTime, requests, Array.Empty<BattleParticipant>(), Array.Empty<Guid>()).PreparedMovement;
        }

        // Arrivals enter after this phase's movement and local actions. Departures
        // may complete a final movement before leaving. No independent time transition.
        public BattleSpatialPhaseResult TryResolveSpatialPhase(BattleTimeSnapshot expectedTime,
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures)
        {
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);

            if (requests == null)
                throw new ArgumentNullException(nameof(requests));

            if (arrivals == null)
                throw new ArgumentNullException(nameof(arrivals));

            if (departures == null)
                throw new ArgumentNullException(nameof(departures));

            // Materialize external input before taking any power snapshots.
            BattleMoveRequest[] moves = requests.ToArray();
            BattleParticipant[] entering = arrivals.ToArray();
            Guid[] leaving = departures.ToArray();

            if (entering.Any(item => item == null))
                throw new ArgumentException("Arrivals cannot contain null.", nameof(arrivals));

            if (leaving.Any(id => id == Guid.Empty))
                throw new ArgumentException("Departure id cannot be empty.", nameof(departures));

            ValidateBoundary(expectedTime, TurnStage.ActionResolution);
            int phase = expectedTime.CurrentActionPhase.Value;
            const long factor = BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase;
            var distributions = new Dictionary<Guid, BastionPowerDistributionResult>();

            try
            {
                foreach (var item in _localSessions)
                    distributions.Add(item.Key, item.Value.Bastion.PreviewPhasePowerDistribution(expectedTime.TurnNumber, phase, factor));
            }
            catch
            {
                IsFaulted = true;
                throw;
            }

            BattleMovementResult movement = BattleMovementBatch.Prepare(Space, moves, _profiles, distributions);
            ValidateBoundary(expectedTime, TurnStage.ActionResolution);

            if (!movement.IsSuccess)
                return new BattleSpatialPhaseResult(Space, movement, null);

            BattleRosterChangeResult roster = BattleRosterBatch.Prepare(movement.Space, entering, leaving);

            if (!roster.IsSuccess)
                return new BattleSpatialPhaseResult(Space, movement, roster);

            try
            {
                // Publish every approved power snapshot before any local phase.
                // Movement, continuous consumers and pulse/charging budgets agree.
                foreach (var item in _localSessions)
                    item.Value.Bastion.CommitPreparedPhasePower(expectedTime.TurnNumber, phase, factor, distributions[item.Key]);

                foreach (BastionTurnSession session in _localSessions.Values)
                {
                    var result = session.ResolveCurrentPhaseForBattle();

                    if (result.TurnNumber != expectedTime.TurnNumber || result.ActionPhase != expectedTime.CurrentActionPhase)
                        throw new InvalidOperationException("Local phase result does not match battle time.");
                }

                _battle.CommitPreparedMovementPhase(expectedTime, BattleMovementResult.Approved(roster.Space));
                ValidateAlignment();
                return new BattleSpatialPhaseResult(Space, movement, roster);
            }
            catch
            {
                IsFaulted = true;
                throw;
            }
        }

        public void BeginNextTurn(BattleTimeSnapshot expectedTime)
        {
            ValidateBoundary(expectedTime, TurnStage.TurnEnd);

            if (expectedTime.TurnNumber == int.MaxValue)
                throw new OverflowException("Battle turn number cannot advance.");

            try
            {
                foreach (BastionTurnSession session in _localSessions.Values)
                {
                    if (!session.BeginNextTurnForBattle().IsSuccess)
                        throw new InvalidOperationException("Local session could not begin the next turn.");
                }

                if (!_battle.TryBeginNextTurn(expectedTime).IsSuccess)
                    throw new InvalidOperationException("Battle could not begin the next turn.");

                ValidateAlignment();
            }
            catch
            {
                IsFaulted = true;
                throw;
            }
        }

        private void ValidateBoundary(BattleTimeSnapshot expectedTime, TurnStage stage)
        {
            if (IsFaulted)
                throw new InvalidOperationException("Faulted battle cannot be advanced.");

            if (expectedTime == null)
                throw new ArgumentNullException(nameof(expectedTime));

            if (!ReferenceEquals(CurrentTime, expectedTime))
                throw new InvalidOperationException("Battle time snapshot is stale or belongs to another session.");

            if (CurrentTime.Stage != stage)
                throw new InvalidOperationException("Requested operation is not valid at this battle stage.");

            ValidateAlignment();
        }

        private void ValidateAlignment()
        {
            foreach (BastionTurnSession session in _localSessions.Values)
            {
                TurnCycle cycle = session.Cycle;
                BattleTimeSnapshot time = CurrentTime;

                if (cycle.TurnNumber != time.TurnNumber || cycle.Stage != time.Stage ||
                    cycle.ActionPhaseCount != time.ActionPhaseCount || cycle.CurrentActionPhase != time.CurrentActionPhase)
                    throw new InvalidOperationException("Local session time does not match battle time.");
            }
        }
    }
}
