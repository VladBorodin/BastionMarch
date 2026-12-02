using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleSessionTests
    {
        [Test]
        public void SessionStartsAtFirstTurnPlanning()
        {
            var session = CreateSession();

            Assert.That(session.CurrentTime.TurnNumber, Is.EqualTo(1));
            Assert.That(session.CurrentTime.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(session.CurrentTime.ActionPhaseCount, Is.EqualTo(TurnCycle.DefaultActionPhaseCount));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.Null);
        }

        [Test]
        public void SessionRetainsSharedRosterIncludingStandaloneParticipants()
        {
            var bastion = new Bastion("Test bastion", 2, 1);
            var first = BattleParticipant.FromBastion(bastion, Guid.NewGuid(), default);
            var second = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Mobile unit", new BattlePosition(100m, 0m));
            var space = new BattleSpace(new[] { first, second });
            var session = new BattleSession(space);

            Assert.That(session.Space, Is.SameAs(space));
            Assert.That(session.Space.ParticipantCount, Is.EqualTo(2));
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.Space.TryGetParticipant(first.Id, out var actual), Is.True);
            Assert.That(actual.Bastion, Is.SameAs(bastion));
            Assert.That(session.Space.TryGetParticipant(second.Id, out var mobile), Is.True);
            Assert.That(mobile, Is.SameAs(second));
            Assert.That(mobile.Position, Is.EqualTo(second.Position));
        }

        [Test]
        public void PlanningConfirmationStartsFirstSharedPhase()
        {
            var session = CreateSession();
            var planning = session.CurrentTime;

            var result = session.TryConfirmPlanning(planning);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(session.CurrentTime.Stage, Is.EqualTo(TurnStage.ActionResolution));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(session.CurrentTime, Is.Not.SameAs(planning));
            Assert.That(planning.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(planning.CurrentActionPhase, Is.Null);
        }

        [Test]
        public void AdvanceUsesConfiguredNumberOfPhases()
        {
            var session = CreateSession(3);
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);

            for (int phase = 1; phase <= 3; phase++)
            {
                Assert.That(session.CurrentTime.CurrentActionPhase, Is.EqualTo(phase));
                Assert.That(session.TryAdvanceActionPhase(session.CurrentTime).IsSuccess, Is.True);
            }

            Assert.That(session.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.Null);
        }

        [Test]
        public void NextTurnRetainsPhaseCountAndRoster()
        {
            var session = CreateSession(1);
            var space = session.Space;
            session.TryConfirmPlanning(session.CurrentTime);
            session.TryAdvanceActionPhase(session.CurrentTime);
            var end = session.CurrentTime;

            var result = session.TryBeginNextTurn(end);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(session.CurrentTime.TurnNumber, Is.EqualTo(2));
            Assert.That(session.CurrentTime.ActionPhaseCount, Is.EqualTo(1));
            Assert.That(session.CurrentTime.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.Null);
            Assert.That(session.Space, Is.SameAs(space));
            Assert.That(end.TurnNumber, Is.EqualTo(1));
            Assert.That(end.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void ReplayingPhaseSnapshotDoesNotAdvanceTwice()
        {
            var session = CreateSession();
            session.TryConfirmPlanning(session.CurrentTime);
            var firstPhase = session.CurrentTime;
            session.TryAdvanceActionPhase(firstPhase);
            var secondPhase = session.CurrentTime;

            Assert.Throws<InvalidOperationException>(() => session.TryAdvanceActionPhase(firstPhase));
            Assert.That(session.CurrentTime, Is.SameAs(secondPhase));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void PreviousTurnSnapshotCannotAdvanceNewTurn()
        {
            var session = CreateSession(1);
            session.TryConfirmPlanning(session.CurrentTime);
            var oldPhase = session.CurrentTime;
            session.TryAdvanceActionPhase(oldPhase);
            session.TryBeginNextTurn(session.CurrentTime);
            session.TryConfirmPlanning(session.CurrentTime);
            var newPhase = session.CurrentTime;

            Assert.Throws<InvalidOperationException>(() => session.TryAdvanceActionPhase(oldPhase));
            Assert.That(session.CurrentTime, Is.SameAs(newPhase));
            Assert.That(newPhase.TurnNumber, Is.EqualTo(2));
            Assert.That(newPhase.CurrentActionPhase, Is.EqualTo(1));
        }

        [Test]
        public void ForeignSnapshotCannotControlAnotherSession()
        {
            var first = CreateSession();
            var second = CreateSession();
            var time = second.CurrentTime;

            Assert.Throws<InvalidOperationException>(() => second.TryConfirmPlanning(first.CurrentTime));
            Assert.That(second.CurrentTime, Is.SameAs(time));
        }

        [Test]
        public void InvalidStageTransitionsLeaveSnapshotUnchanged()
        {
            var session = CreateSession();
            var planning = session.CurrentTime;

            Assert.That(session.TryAdvanceActionPhase(planning).FailureReason, Is.EqualTo(TurnTransitionFailureReason.ActionResolutionNotActive));
            Assert.That(session.TryBeginNextTurn(planning).FailureReason, Is.EqualTo(TurnTransitionFailureReason.TurnEndNotReached));
            Assert.That(session.CurrentTime, Is.SameAs(planning));

            session.TryConfirmPlanning(planning);
            var phase = session.CurrentTime;
            Assert.That(session.TryConfirmPlanning(phase).FailureReason, Is.EqualTo(TurnTransitionFailureReason.PlanningAlreadyConfirmed));
            Assert.That(session.TryBeginNextTurn(phase).FailureReason, Is.EqualTo(TurnTransitionFailureReason.TurnEndNotReached));
            Assert.That(session.CurrentTime, Is.SameAs(phase));
        }

        [Test]
        public void CompletedTurnCannotAdvanceAnotherPhase()
        {
            var session = CreateSession(1);
            session.TryConfirmPlanning(session.CurrentTime);
            session.TryAdvanceActionPhase(session.CurrentTime);
            var end = session.CurrentTime;

            Assert.That(session.TryAdvanceActionPhase(end).IsSuccess, Is.False);
            Assert.That(session.CurrentTime, Is.SameAs(end));
        }

        [Test]
        public void MissingTimeTokenIsRejectedWithoutMutation()
        {
            var session = CreateSession();
            var time = session.CurrentTime;

            Assert.Throws<ArgumentNullException>(() => session.TryConfirmPlanning(null));
            Assert.Throws<ArgumentNullException>(() => session.TryAdvanceActionPhase(null));
            Assert.Throws<ArgumentNullException>(() => session.TryBeginNextTurn(null));
            Assert.That(session.CurrentTime, Is.SameAs(time));
        }

        [Test]
        public void InvalidSessionConfigurationIsRejected()
        {
            var space = CreateSession().Space;

            Assert.Throws<ArgumentNullException>(() => new BattleSession(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleSession(space, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleSession(space, -1));
        }

        private static BattleSession CreateSession(int actionPhaseCount = TurnCycle.DefaultActionPhaseCount)
        {
            var participant = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Test unit", default);
            return new BattleSession(new BattleSpace(new[] { participant }), actionPhaseCount);
        }
    }
}
