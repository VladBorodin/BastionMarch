using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleRosterTests
    {
        private static readonly Guid SideId = new Guid("10000000-0000-0000-0000-000000000001");

        [Test]
        public void ArrivalEntersAtPhaseEndAndMovesInNextPhase()
        {
            var anchor = Unit();
            var arrival = Unit();
            var battle = Start(anchor);
            var oldSpace = battle.Space;
            var result = Resolve(battle, arrivals: new[] { arrival });

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Space, Is.SameAs(battle.Space));
            Assert.That(battle.Space.ParticipantCount, Is.EqualTo(2));
            Assert.That(oldSpace.TryGetParticipant(arrival.Id, out _), Is.False);
            Assert.That(Get(battle.Space, arrival.Id), Is.SameAs(arrival));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));

            Assert.That(Resolve(battle, moves: new[] { new BattleMoveRequest(arrival.Id, 10m) }).IsSuccess, Is.True);
            Assert.That(Get(battle.Space, arrival.Id).Position.X, Is.EqualTo(10m));
        }

        [Test]
        public void DepartureRemovesParticipantFromCurrentSpaceButNotOldSnapshot()
        {
            var anchor = Unit();
            var unit = Unit();
            var battle = Start(anchor, unit);
            var oldSpace = battle.Space;
            var aim = BattleAimTarget.AtParticipant(unit.Id, new BattlePosition(1m, 1m));
            Assert.That(Resolve(battle, departures: new[] { unit.Id }).IsSuccess, Is.True);
            Assert.That(battle.Space.TryGetParticipant(unit.Id, out _), Is.False);
            Assert.That(Get(oldSpace, unit.Id), Is.SameAs(unit));
            Assert.That(aim.Resolve(oldSpace).IsSuccess, Is.True);
            Assert.That(aim.Resolve(battle.Space).FailureReason, Is.EqualTo(BattleAimFailureReason.ParticipantNotFound));
        }

        [Test]
        public void DepartingUnitMayCompleteFinalMovement()
        {
            var anchor = Unit();
            var unit = Unit();
            var battle = Start(anchor, unit);
            var result = Resolve(battle, moves: new[] { new BattleMoveRequest(unit.Id, 15m) }, departures: new[] { unit.Id });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(Get(result.PreparedMovement.Space, unit.Id).Position.X, Is.EqualTo(15m));
            Assert.That(result.Space.TryGetParticipant(unit.Id, out _), Is.False);
        }

        [Test]
        public void SameParticipantCanReenterInLaterPhase()
        {
            var anchor = Unit();
            var unit = Unit();
            var battle = Start(anchor, unit);
            Assert.That(Resolve(battle, departures: new[] { unit.Id }).IsSuccess, Is.True);
            Assert.That(Resolve(battle, arrivals: new[] { unit }).IsSuccess, Is.True);
            Assert.That(Get(battle.Space, unit.Id), Is.SameAs(unit));
            Assert.That(battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            battle.BeginNextTurn(battle.CurrentTime);
            Assert.That(battle.CurrentTime.TurnNumber, Is.EqualTo(2));
            Assert.That(Get(battle.Space, unit.Id), Is.SameAs(unit));
        }

        [Test]
        public void EmptyChangesPreserveRosterSnapshot()
        {
            var battle = Start(Unit());
            var before = battle.Space;
            var result = Resolve(battle);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Space, Is.SameAs(before));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void DuplicateArrivalRejectsBatch()
        {
            var battle = Start(Unit());
            var unit = Unit();
            AssertRejected(battle, BattleRosterFailureReason.DuplicateArrival, unit.Id, arrivals: new[] { unit, unit });
        }

        [Test]
        public void DuplicateDepartureRejectsBatch()
        {
            var unit = Unit();
            var battle = Start(Unit(), unit);
            AssertRejected(battle, BattleRosterFailureReason.DuplicateDeparture, unit.Id, departures: new[] { unit.Id, unit.Id });
        }

        [Test]
        public void SimultaneousArrivalAndDepartureOfSameIdIsRejected()
        {
            var unit = Unit();
            var battle = Start(Unit(), unit);
            AssertRejected(battle, BattleRosterFailureReason.ConflictingChange, unit.Id,
                arrivals: new[] { unit }, departures: new[] { unit.Id });
        }

        [Test]
        public void ExistingParticipantCannotArriveAgain()
        {
            var unit = Unit();
            var battle = Start(unit);
            AssertRejected(battle, BattleRosterFailureReason.ParticipantAlreadyPresent, unit.Id, arrivals: new[] { unit });
        }

        [Test]
        public void UnknownParticipantCannotDepart()
        {
            var battle = Start(Unit());
            var id = Guid.NewGuid();
            AssertRejected(battle, BattleRosterFailureReason.ParticipantNotFound, id, departures: new[] { id });
        }

        [Test]
        public void BastionCannotBeAddedWithoutLocalSessionOwnership()
        {
            var battle = Start(Unit());
            var bastion = BastionParticipant();
            AssertRejected(battle, BattleRosterFailureReason.BastionMembershipFixed, bastion.Id, arrivals: new[] { bastion });
            Assert.That(battle.TryGetLocalSession(bastion.Id, out _), Is.False);
        }

        [Test]
        public void ManagedBastionCannotDepartThroughStandaloneRosterBatch()
        {
            var bastion = BastionParticipant();
            var battle = Start(bastion, Unit());
            Assert.That(battle.TryGetLocalSession(bastion.Id, out var local), Is.True);
            AssertRejected(battle, BattleRosterFailureReason.BastionMembershipFixed, bastion.Id, departures: new[] { bastion.Id });
            Assert.That(local.LastPhaseResult, Is.Null);
            Assert.That(battle.TryGetLocalSession(bastion.Id, out var current), Is.True);
            Assert.That(current, Is.SameAs(local));
        }

        [Test]
        public void EmptyFinalRosterIsRejected()
        {
            var unit = Unit();
            var battle = Start(unit);
            AssertRejected(battle, BattleRosterFailureReason.EmptyRoster, null, departures: new[] { unit.Id });
        }

        [Test]
        public void SoleStandaloneUnitCanBeReplacedByAnotherAtPhaseEnd()
        {
            var unit = Unit();
            var replacement = Unit();
            var battle = Start(unit);
            Assert.That(Resolve(battle, arrivals: new[] { replacement }, departures: new[] { unit.Id }).IsSuccess, Is.True);
            Assert.That(battle.Space.ParticipantCount, Is.EqualTo(1));
            Assert.That(Get(battle.Space, replacement.Id), Is.SameAs(replacement));
        }

        [Test]
        public void NewArrivalCannotMoveInItsArrivalPhase()
        {
            var battle = Start(Unit());
            var unit = Unit();
            var time = battle.CurrentTime;
            var before = battle.Space;
            var result = Resolve(battle, moves: new[] { new BattleMoveRequest(unit.Id, 5m) }, arrivals: new[] { unit });
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.ParticipantNotFound));
            Assert.That(result.RosterChange, Is.Null);
            Assert.That(result.Space, Is.SameAs(before));
            Assert.That(battle.Space, Is.SameAs(before));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
        }

        [Test]
        public void RejectedRosterDoesNotPublishMovementOrRunLocalPhases()
        {
            var bastion = BastionParticipant();
            var unit = Unit();
            var engineDefinition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.Bastion.TryInstallModule(engineDefinition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            placement.Module.SetPowerMode(ModulePowerMode.Active);
            var battle = Start(bastion, unit);
            Assert.That(battle.TryGetLocalSession(bastion.Id, out var local), Is.True);
            var time = battle.CurrentTime;
            var before = battle.Space;
            var unknown = Guid.NewGuid();
            var moves = new[] { new BattleMoveRequest(unit.Id, 10m) };
            var result = Resolve(battle, moves: moves, departures: new[] { unknown });

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.PreparedMovement.IsSuccess, Is.True);
            Assert.That(result.RosterChange.FailureReason, Is.EqualTo(BattleRosterFailureReason.ParticipantNotFound));
            Assert.That(result.Space, Is.SameAs(before));
            Assert.That(battle.Space, Is.SameAs(before));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Get(battle.Space, unit.Id).Position.X, Is.Zero);
            Assert.That(local.LastPhaseResult, Is.Null);
            Assert.That(placement.Module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(battle.IsFaulted, Is.False);

            Assert.That(Resolve(battle, moves: moves).IsSuccess, Is.True);
            Assert.That(local.LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(Get(battle.Space, unit.Id).Position.X, Is.EqualTo(10m));
            Assert.That(placement.Module.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
        }

        [Test]
        public void StaleTimeCannotRepeatRosterChange()
        {
            var battle = Start(Unit());
            var time = battle.CurrentTime;
            var unit = Unit();
            Assert.That(Resolve(battle, arrivals: new[] { unit }).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => battle.TryResolveSpatialPhase(time,
                Array.Empty<BattleMoveRequest>(), new[] { Unit() }, Array.Empty<Guid>()));
            Assert.That(battle.Space.ParticipantCount, Is.EqualTo(2));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void PlanningCannotPublishRosterChanges()
        {
            var battle = Create(Unit());
            var time = battle.CurrentTime;
            Assert.Throws<InvalidOperationException>(() => Resolve(battle, arrivals: new[] { Unit() }));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(battle.Space.ParticipantCount, Is.EqualTo(1));
        }

        [Test]
        public void MalformedRosterInputsDoNotAdvanceTime()
        {
            var battle = Start(Unit());
            var time = battle.CurrentTime;
            var moves = Array.Empty<BattleMoveRequest>();
            Assert.Throws<ArgumentNullException>(() => battle.TryResolveSpatialPhase(time, moves, null, Array.Empty<Guid>()));
            Assert.Throws<ArgumentNullException>(() => battle.TryResolveSpatialPhase(time, moves, Array.Empty<BattleParticipant>(), null));
            Assert.Throws<ArgumentException>(() => Resolve(battle, arrivals: new BattleParticipant[] { null }));
            Assert.Throws<ArgumentException>(() => Resolve(battle, departures: new[] { Guid.Empty }));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(battle.Space.ParticipantCount, Is.EqualTo(1));
        }

        private static BattleParticipant Unit()
        {
            return new BattleParticipant(Guid.NewGuid(), SideId, "Unit", default, new BattleGeometry(10m, 4m, BattleFacing.Right))
                .WithMovementLimits(new BattleMovementLimits(100m, 40m, 0m));
        }

        private static BattleParticipant BastionParticipant()
        {
            return BattleParticipant.FromBastion(new Bastion("Bastion", 4, 1), SideId, default);
        }

        private static BattleTurnCoordinator Create(params BattleParticipant[] participants)
        {
            return new BattleTurnCoordinator(new BattleSpace(participants), InitialBrigadeWorkProfiles.CreateCatalog());
        }

        private static BattleTurnCoordinator Start(params BattleParticipant[] participants)
        {
            var battle = Create(participants);
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
            return battle;
        }

        private static BattleParticipant Get(BattleSpace space, Guid id)
        {
            Assert.That(space.TryGetParticipant(id, out var participant), Is.True);
            return participant;
        }

        private static BattleSpatialPhaseResult Resolve(BattleTurnCoordinator battle,
            BattleMoveRequest[] moves = null, BattleParticipant[] arrivals = null, Guid[] departures = null)
        {
            return battle.TryResolveSpatialPhase(battle.CurrentTime, moves ?? Array.Empty<BattleMoveRequest>(),
                arrivals ?? Array.Empty<BattleParticipant>(), departures ?? Array.Empty<Guid>());
        }

        private static void AssertRejected(BattleTurnCoordinator battle, BattleRosterFailureReason reason, Guid? failedId,
            BattleParticipant[] arrivals = null, Guid[] departures = null)
        {
            var before = battle.Space;
            var time = battle.CurrentTime;
            var result = Resolve(battle, arrivals: arrivals, departures: departures);
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RosterChange.FailureReason, Is.EqualTo(reason));
            Assert.That(result.RosterChange.FailedParticipantId, Is.EqualTo(failedId));
            Assert.That(result.Space, Is.SameAs(before));
            Assert.That(battle.Space, Is.SameAs(before));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(battle.IsFaulted, Is.False);
        }
    }
}
