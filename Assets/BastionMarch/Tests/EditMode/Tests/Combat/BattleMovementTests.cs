using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleMovementTests
    {
        private static readonly Guid FirstId = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondId = new Guid("20000000-0000-0000-0000-000000000002");
        private static readonly Guid FirstSide = new Guid("10000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondSide = new Guid("10000000-0000-0000-0000-000000000002");

        [Test]
        public void LimitsRejectNegativeValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleMovementLimits(-1m, 0m, 0m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleMovementLimits(0m, -1m, 0m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleMovementLimits(0m, 0m, -1m));
        }

        [Test]
        public void RequestRequiresIdentityAndNonzeroDisplacement()
        {
            Assert.Throws<ArgumentException>(() => new BattleMoveRequest(Guid.Empty, 1m));
            Assert.Throws<ArgumentException>(() => new BattleMoveRequest(FirstId, 0m));
        }

        [Test]
        public void LimitsRequireGeometryAndDoNotMutateOriginalParticipant()
        {
            var unknown = new BattleParticipant(FirstId, FirstSide, "Unknown", default);
            Assert.Throws<InvalidOperationException>(() => unknown.WithMovementLimits(new BattleMovementLimits(1m, 1m, 0m)));

            var original = new BattleParticipant(FirstId, FirstSide, "Test", default, new BattleGeometry(10m, 4m, BattleFacing.Right));
            var limits = new BattleMovementLimits(10m, 5m, 2m);
            var configured = original.WithMovementLimits(limits);
            Assert.That(original.MovementLimits, Is.Null);
            Assert.That(configured.MovementLimits, Is.SameAs(limits));
            Assert.That(configured.Id, Is.EqualTo(original.Id));
        }

        [TestCase(BattleFacing.Right, 10)]
        [TestCase(BattleFacing.Left, -10)]
        public void ForwardMovementUsesFacing(BattleFacing facing, int expectedX)
        {
            var participant = Create(FirstId, FirstSide, facing, 0m);
            var session = Start(participant);
            var result = session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(FirstId, 10m) });

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(Get(session, FirstId).Position.X, Is.EqualTo((decimal)expectedX));
            Assert.That(Get(session, FirstId).Geometry.Facing, Is.EqualTo(facing));
            Assert.That(participant.Position.X, Is.Zero);
        }

        [TestCase(BattleFacing.Right, -5)]
        [TestCase(BattleFacing.Left, 5)]
        public void ReverseMovementPreservesFacing(BattleFacing facing, int expectedX)
        {
            var session = Start(Create(FirstId, FirstSide, facing, 0m));
            var result = session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(FirstId, -5m) });

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(Get(session, FirstId).Position.X, Is.EqualTo((decimal)expectedX));
            Assert.That(Get(session, FirstId).Geometry.Facing, Is.EqualTo(facing));
        }

        [Test]
        public void VerticalDisplacementUsesSharedDatum()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Left, 0m));
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(FirstId, 0m, -1.5m) }).IsSuccess, Is.True);
            Assert.That(Get(session, FirstId).Position, Is.EqualTo(new BattlePosition(0m, -1.5m)));
        }

        [Test]
        public void SimultaneousMovementIsIndependentOfRequestOrder()
        {
            var first = Create(FirstId, FirstSide, BattleFacing.Right, 0m);
            var second = Create(SecondId, SecondSide, BattleFacing.Left, 40m);
            var forward = Start(first, second);
            var reverse = Start(first, second);
            var requests = new[] { new BattleMoveRequest(FirstId, 10m), new BattleMoveRequest(SecondId, 10m) };
            var initial = forward.Space;

            Assert.That(forward.TryResolveMovementPhase(forward.CurrentTime, requests).IsSuccess, Is.True);
            Assert.That(reverse.TryResolveMovementPhase(reverse.CurrentTime, requests.Reverse()).IsSuccess, Is.True);
            Assert.That(forward.Space.Participants.Select(item => item.Position), Is.EqualTo(reverse.Space.Participants.Select(item => item.Position)));
            Assert.That(forward.Space.GetDistance(FirstId, SecondId), Is.EqualTo(20d));
            Assert.That(initial.GetDistance(FirstId, SecondId), Is.EqualTo(40d));
            Assert.That(forward.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void InvalidMovementRejectsWholeBatchWithoutAdvancingTime()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Right, 0m), Create(SecondId, SecondSide, BattleFacing.Left, 40m));
            var space = session.Space;
            var time = session.CurrentTime;
            var result = session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(FirstId, 10m), new BattleMoveRequest(SecondId, 11m) });

            AssertRejected(session, result, BattleMovementFailureReason.MovementLimitExceeded, space, time);
            Assert.That(result.FailedParticipantId, Is.EqualTo(SecondId));
            Assert.That(Get(session, FirstId).Position.X, Is.Zero);
            Assert.That(Get(session, SecondId).Position.X, Is.EqualTo(40m));
        }

        [Test]
        public void ReverseAndVerticalLimitsAreCheckedSeparately()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Right, 0m));
            var time = session.CurrentTime;
            var space = session.Space;
            AssertRejected(session, session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(FirstId, -5.01m) }), BattleMovementFailureReason.MovementLimitExceeded, space, time);
            AssertRejected(session, session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(FirstId, 0m, 2.01m) }), BattleMovementFailureReason.MovementLimitExceeded, space, time);
        }

        [Test]
        public void DuplicateRequestsAreRejectedBeforeAnyMutation()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Right, 0m));
            var time = session.CurrentTime;
            var space = session.Space;
            var result = session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(FirstId, 1m), new BattleMoveRequest(FirstId, 2m) });
            AssertRejected(session, result, BattleMovementFailureReason.DuplicateParticipant, space, time);
        }

        [Test]
        public void UnknownParticipantCannotMove()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Right, 0m));
            var result = session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(SecondId, 1m) });
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.ParticipantNotFound));
            Assert.That(result.FailedParticipantId, Is.EqualTo(SecondId));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.EqualTo(1));
        }

        [Test]
        public void UnconfiguredOrStationaryParticipantCannotMove()
        {
            var original = new BattleParticipant(FirstId, FirstSide, "Static", default, new BattleGeometry(10m, 4m, BattleFacing.Right));
            var unconfigured = Start(original);
            var stationary = Start(original.WithMovementLimits(new BattleMovementLimits(0m, 0m, 0m)));
            var requests = new[] { new BattleMoveRequest(FirstId, 1m) };

            Assert.That(unconfigured.TryResolveMovementPhase(unconfigured.CurrentTime, requests).FailureReason, Is.EqualTo(BattleMovementFailureReason.MovementNotConfigured));
            Assert.That(stationary.TryResolveMovementPhase(stationary.CurrentTime, requests).FailureReason, Is.EqualTo(BattleMovementFailureReason.MovementLimitExceeded));
        }

        [Test]
        public void CoordinateOverflowRejectsMovement()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Right, decimal.MaxValue - 5m));
            var space = session.Space;
            var time = session.CurrentTime;
            var result = session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(FirstId, 10m) });
            AssertRejected(session, result, BattleMovementFailureReason.CoordinateOverflow, space, time);
        }

        [Test]
        public void MovementRequiresActivePhaseAndCurrentTimeToken()
        {
            var session = new BattleSession(new BattleSpace(new[] { Create(FirstId, FirstSide, BattleFacing.Right, 0m) }));
            var planning = session.CurrentTime;
            var requests = new[] { new BattleMoveRequest(FirstId, 1m) };
            AssertRejected(session, session.TryResolveMovementPhase(planning, requests), BattleMovementFailureReason.ActionPhaseNotActive, session.Space, planning);
            Assert.That(session.TryConfirmPlanning(planning).IsSuccess, Is.True);
            var phase = session.CurrentTime;
            Assert.That(session.TryResolveMovementPhase(phase, requests).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => session.TryResolveMovementPhase(phase, requests));
            Assert.That(Get(session, FirstId).Position.X, Is.EqualTo(1m));
        }

        [Test]
        public void EmptyBatchAdvancesPhaseWithoutReplacingSpace()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Right, 0m));
            var space = session.Space;
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(session.Space, Is.SameAs(space));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(session.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void MovementPersistsAcrossTurnBoundary()
        {
            var session = Start(Create(FirstId, FirstSide, BattleFacing.Right, 0m));
            var requests = new[] { new BattleMoveRequest(FirstId, 3m) };
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, requests).IsSuccess, Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, requests).IsSuccess, Is.True);
            Assert.That(session.TryBeginNextTurn(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, requests).IsSuccess, Is.True);
            Assert.That(session.CurrentTime.TurnNumber, Is.EqualTo(2));
            Assert.That(Get(session, FirstId).Position.X, Is.EqualTo(9m));
        }

        [Test]
        public void ReboundMappingFollowsBastionAndCrewWithoutCopyingDomainObjects()
        {
            var bastion = new Bastion(FirstId, "Test", 2, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            var brigade = new Brigade(1, BrigadeType.Gunner, 3, 3);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, placement.Module.Id).IsSuccess, Is.True);
            var participant = BattleParticipant.FromBastion(bastion, FirstSide, default, new BattleGeometry(10m, 4m, BattleFacing.Right))
                .WithMovementLimits(new BattleMovementLimits(10m, 5m, 2m));
            var mapping = new BastionBattleGridMapping(participant, 2m, 2m, default);
            var session = Start(participant);

            Assert.That(mapping.TryGetModuleBattleBounds(placement.Module.Id, out var before), Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(FirstId, 5m, 1m) }).IsSuccess, Is.True);
            var current = mapping.Rebind(session.Space);
            Assert.That(current.Participant.Bastion, Is.SameAs(bastion));
            Assert.That(current.Participant.Geometry, Is.SameAs(participant.Geometry));
            Assert.That(current.TryGetModuleBattleBounds(placement.Module.Id, out var after), Is.True);
            Assert.That(after.Min, Is.EqualTo(new BattlePosition(before.Min.X + 5m, before.Min.Y + 1m)));
            Assert.That(current.TryGetBrigadeBattleBounds(brigade.Id, out var crew), Is.True);
            Assert.That(crew.Min, Is.EqualTo(after.Min));
            Assert.That(mapping.TryGetModuleBattleBounds(placement.Module.Id, out var oldBounds), Is.True);
            Assert.That(oldBounds.Min, Is.EqualTo(before.Min));
            Assert.That(bastion.TryGetBrigade(brigade.Id, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(brigade));
        }

        private static BattleParticipant Create(Guid id, Guid side, BattleFacing facing, decimal x)
        {
            return new BattleParticipant(id, side, "Test participant", new BattlePosition(x, 0m), new BattleGeometry(10m, 4m, facing))
                .WithMovementLimits(new BattleMovementLimits(10m, 5m, 2m));
        }

        private static BattleSession Start(params BattleParticipant[] participants)
        {
            var session = new BattleSession(new BattleSpace(participants));
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            return session;
        }

        private static BattleParticipant Get(BattleSession session, Guid id)
        {
            Assert.That(session.Space.TryGetParticipant(id, out var participant), Is.True);
            return participant;
        }

        private static void AssertRejected(BattleSession session, BattleMovementResult result, BattleMovementFailureReason reason, BattleSpace space, BattleTimeSnapshot time)
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(reason));
            Assert.That(result.Space, Is.SameAs(space));
            Assert.That(session.Space, Is.SameAs(space));
            Assert.That(session.CurrentTime, Is.SameAs(time));
        }
    }
}
