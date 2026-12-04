using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleFirePhaseTests
    {
        private BattleTurnCoordinator _battle;
        private Shooter _first;
        private Shooter _second;
        private BattleParticipant _target;

        [SetUp]
        public void SetUp()
        {
            _first = CreateShooter(new Guid("10000000-0000-0000-0000-000000000001"), 100m, BattleFacing.Right);
            _second = CreateShooter(new Guid("10000000-0000-0000-0000-000000000002"), 300m, BattleFacing.Left);
            _target = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Target", new BattlePosition(500m, 0m),
                new BattleGeometry(20m, 10m, BattleFacing.Right)).WithMovementLimits(new BattleMovementLimits(100m, 50m, 0m));
        }

        [Test]
        public void IndependentBastionsApproveInStableSourceOrderWithoutSpending()
        {
            Start();
            var first = Order(_first);
            var second = Order(_second);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy1 = _first.Budget.RemainingEnergyUnits;
            var energy2 = _second.Budget.RemainingEnergyUnits;
            var result = Assess(Source(_second, second), Source(_first, first));
            Assert.That(result.IsReady, Is.True);
            CollectionAssert.AreEqual(new[] { first.OrderId, second.OrderId }, result.Orders.Select(item => item.Order.OrderId));
            Assert.That(result.Orders[0].LaunchPosition, Is.EqualTo(new BattlePosition(95m, 5m)));
            Assert.That(result.Orders[1].LaunchPosition, Is.EqualTo(new BattlePosition(305m, 5m)));
            Assert.That(result.PreparedMovement.Space, Is.SameAs(space));
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy1));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(energy2));
            AssertUnchanged(time, space);
            Assert.That(Assess(Source(_first, first), Source(_second, second)).IsReady, Is.True);
        }

        [Test]
        public void AllSourcesUseTheSameProjectedTargetPosition()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = _battle.AssessFirePhase(time, new[] { new BattleMoveRequest(_target.Id, 10m) },
                new[] { Source(_first, Order(_first)), Source(_second, Order(_second)) }, Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders[0].ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(505m, 5m)));
            Assert.That(result.Orders[1].ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(505m, 5m)));
            Assert.That(result.PreparedMovement.Space.TryGetParticipant(_target.Id, out var projected), Is.True);
            Assert.That(projected.Position.X, Is.EqualTo(510m));
            AssertUnchanged(time, space);
        }

        [Test]
        public void WorldPointDoesNotFollowMovingParticipant()
        {
            Start();
            var point = new BattlePosition(495m, 5m);
            var result = _battle.AssessFirePhase(_battle.CurrentTime, new[] { new BattleMoveRequest(_target.Id, 10m) },
                new[] { Source(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(point))) }, Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders[0].ResolvedAim.BattlePoint, Is.EqualTo(point));
        }

        [Test]
        public void RejectedMovementDoesNotApproveFireOrAdvanceTime()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = _battle.AssessFirePhase(time, new[] { new BattleMoveRequest(_target.Id, 101m) },
                new[] { Source(_first, Order(_first)) }, Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.MovementRejected));
            Assert.That(result.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.MovementLimitExceeded));
            Assert.That(result.Orders, Is.Empty);
            AssertUnchanged(time, space);
        }

        [Test]
        public void AFailureInSecondBastionDoesNotPublishFirstApproval()
        {
            Start();
            Assert.That(_second.Mount.TryCancelPreparation(), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var order = Order(_second);
            var energy1 = _first.Budget.RemainingEnergyUnits;
            var energy2 = _second.Budget.RemainingEnergyUnits;
            var result = Assess(Source(_first, Order(_first)), Source(_second, order));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.FailedOrderId, Is.EqualTo(order.OrderId));
            Assert.That(result.ReadinessFailure.ResourceFailure.ResourceFailureReason, Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponNotReady));
            Assert.That(result.Orders, Is.Empty);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy1));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(energy2));
            AssertUnchanged(time, space);
        }

        [Test]
        public void DuplicateSourceIsRejectedRatherThanSplittingItsResources()
        {
            Start();
            var result = Assess(Source(_first, Order(_first)), Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.DuplicateSource));
            Assert.That(result.FailedSourceId, Is.EqualTo(_first.Participant.Id));
            Assert.That(result.Orders, Is.Empty);
        }

        [Test]
        public void DuplicateOrderIdentityAcrossBastionsIsRejected()
        {
            Start();
            var id = Guid.NewGuid();
            var result = Assess(Source(_second, Order(_second, id)), Source(_first, Order(_first, id)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.DuplicateOrder));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.FailedOrderId, Is.EqualTo(id));
            Assert.That(result.Orders, Is.Empty);
        }

        [Test]
        public void SourceOutsideThisBattleCannotParticipate()
        {
            Start();
            var stranger = CreateShooter(Guid.NewGuid(), 700m, BattleFacing.Right);
            var result = Assess(Source(stranger, Order(stranger)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.SourceNotManaged));
            Assert.That(result.FailedSourceId, Is.EqualTo(stranger.Participant.Id));
        }

        [Test]
        public void MissingBudgetIsReportedWithoutOpeningOne()
        {
            Start(openBudgets: false);
            var result = Assess(Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMissing));
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void EnergyBudgetOfAnotherBastionCannotAuthorizeFire()
        {
            Start();
            var result = Assess(new BattleFireSourceRequest(_first.Mapping, _second.Budget, new[] { Order(_first) }));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMismatch));
        }

        [Test]
        public void EmptySourceBatchIsRejectedButNoFireSourcesIsValid()
        {
            Start();
            var empty = Assess();
            Assert.That(empty.IsReady, Is.True);
            Assert.That(empty.Orders, Is.Empty);
            var result = Assess(Source(_first));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(result.ReadinessFailure.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.EmptyBatch));
        }

        [Test]
        public void ABrigadeCannotFireAndTransferInTheSamePhase()
        {
            Start();
            var order = Order(_first);
            var external = new BattleParticipant(Guid.NewGuid(), _first.Participant.SideId, "Crew", default);
            var transfer = BattleBrigadeTransferRequest.Send(_first.Participant.Id, _first.Crew.Id, _first.Gun.Id, external);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = _battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(),
                new[] { Source(_first, order) }, new[] { transfer });
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.TransferConflict));
            Assert.That(result.FailedOrderId, Is.EqualTo(order.OrderId));
            Assert.That(_first.Participant.Bastion.IsBrigadeExternal(_first.Crew.Id), Is.False);
            AssertUnchanged(time, space);
        }

        [Test]
        public void UnrelatedTransferDoesNotBlockAnotherBastionsFire()
        {
            Start();
            var external = new BattleParticipant(Guid.NewGuid(), _second.Participant.SideId, "Crew", default);
            var transfer = BattleBrigadeTransferRequest.Send(_second.Participant.Id, _second.Crew.Id, _second.Gun.Id, external);
            var result = _battle.AssessFirePhase(_battle.CurrentTime, Array.Empty<BattleMoveRequest>(),
                new[] { Source(_first, Order(_first)) }, new[] { transfer });
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders.Count, Is.EqualTo(1));
            Assert.That(_second.Participant.Bastion.IsBrigadeExternal(_second.Crew.Id), Is.False);
        }

        [Test]
        public void StaleOrForeignTimeCannotAssessCurrentBattle()
        {
            Start();
            var foreign = new BattleSession(_battle.Space);
            Assert.That(foreign.TryConfirmPlanning(foreign.CurrentTime).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.AssessFirePhase(foreign.CurrentTime,
                Array.Empty<BattleMoveRequest>(), Array.Empty<BattleFireSourceRequest>(), Array.Empty<BattleBrigadeTransferRequest>()));
            var previous = _battle.CurrentTime;
            Assert.That(_battle.TryResolvePhase(previous, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.AssessFirePhase(previous,
                Array.Empty<BattleMoveRequest>(), Array.Empty<BattleFireSourceRequest>(), Array.Empty<BattleBrigadeTransferRequest>()));
        }

        [Test]
        public void SourceRequestCopiesOrdersAndRejectsNullItems()
        {
            Start();
            var original = Order(_first);
            var array = new[] { original };
            var source = new BattleFireSourceRequest(_first.Mapping, _first.Budget, array);
            array[0] = Order(_first);
            Assert.That(source.Orders[0], Is.SameAs(original));
            Assert.Throws<ArgumentNullException>(() => new BattleFireSourceRequest(null, _first.Budget, array));
            Assert.Throws<ArgumentNullException>(() => new BattleFireSourceRequest(_first.Mapping, _first.Budget, null));
            Assert.Throws<ArgumentException>(() => new BattleFireSourceRequest(_first.Mapping, _first.Budget, new BattleFireOrder[] { null }));
        }

        [Test]
        public void AssessmentRejectsMalformedInputsBeforeMutation()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var moves = Array.Empty<BattleMoveRequest>();
            var sources = Array.Empty<BattleFireSourceRequest>();
            var transfers = Array.Empty<BattleBrigadeTransferRequest>();
            Assert.Throws<ArgumentNullException>(() => _battle.AssessFirePhase(time, null, sources, transfers));
            Assert.Throws<ArgumentNullException>(() => _battle.AssessFirePhase(time, moves, null, transfers));
            Assert.Throws<ArgumentNullException>(() => _battle.AssessFirePhase(time, moves, sources, null));
            Assert.Throws<ArgumentException>(() => _battle.AssessFirePhase(time, new BattleMoveRequest[] { null }, sources, transfers));
            Assert.Throws<ArgumentException>(() => _battle.AssessFirePhase(time, moves, new BattleFireSourceRequest[] { null }, transfers));
            Assert.Throws<ArgumentException>(() => _battle.AssessFirePhase(time, moves, sources, new BattleBrigadeTransferRequest[] { null }));
            AssertUnchanged(time, space);
        }

        [Test]
        public void WrongFactorOnStationaryShooterRejectsReadinessAndPhaseWithoutFault()
        {
            Start(openBudgets: false);
            _first.Budget = _first.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 2);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy = _first.Budget.RemainingEnergyUnits;
            var order = Order(_first);

            var local = BattleFireReadinessAssessor.Assess(space, time, _first.Local, _first.Mapping,
                new[] { order }, _first.Budget, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(local.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMismatch));

            var result = Assess(Source(_first, order));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.PhasePowerRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_first.Participant.Id));
            Assert.That(result.Orders, Is.Empty);
            AssertPhasePowerRejected(time, _first.Participant.Id);
            AssertPhasePowerRejected(time, _first.Participant.Id);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_first.Budget.IsClosed, Is.False);
            AssertUnchanged(time, space);
        }

        [Test]
        public void IncompatibleBudgetOnIdleSecondBastionRejectsEveryPhaseEntryPoint()
        {
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out _first.Budget), Is.True);
            _second.Budget = _second.Participant.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 2);
            var firstEnergy = _first.Budget.RemainingEnergyUnits;
            var secondEnergy = _second.Budget.RemainingEnergyUnits;

            var result = Assess(Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.PhasePowerRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            Assert.That(result.Orders, Is.Empty);
            Assert.That(Assess().IsReady, Is.False);
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out var refused), Is.False);
            Assert.That(refused, Is.Null);
            var spatial = _battle.TryResolveSpatialPhase(time, Array.Empty<BattleMoveRequest>(),
                Array.Empty<BattleParticipant>(), Array.Empty<Guid>());
            Assert.That(spatial.IsSuccess, Is.False);
            Assert.That(spatial.PreparedMovement.FailureReason, Is.EqualTo(BattleMovementFailureReason.PhasePowerBudgetIncompatible));
            Assert.That(spatial.PreparedMovement.FailedParticipantId, Is.EqualTo(_second.Participant.Id));
            Assert.That(spatial.RosterChange, Is.Null);
            Assert.That(_first.Budget.RemainingEnergyUnits, Is.EqualTo(firstEnergy));
            Assert.That(_second.Budget.RemainingEnergyUnits, Is.EqualTo(secondEnergy));
            AssertUnchanged(time, space);
        }

        [Test]
        public void ClosedCurrentBudgetRejectsWithoutFaultOrRegeneration()
        {
            Start();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            _second.Budget.Close();
            var result = Assess(Source(_first, Order(_first)));
            Assert.That(result.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.PhasePowerRejected));
            Assert.That(result.FailedSourceId, Is.EqualTo(_second.Participant.Id));
            AssertPhasePowerRejected(time, _second.Participant.Id);
            Assert.That(_second.Budget.IsClosed, Is.True);
            Assert.That(_first.Budget.IsClosed, Is.False);
            AssertUnchanged(time, space);
        }

        [Test]
        public void CoordinatorOpensCanonicalBudgetAndReusesRemainingEnergy()
        {
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out _first.Budget), Is.True);
            Assert.That(_first.Budget.EnergyUnitsPerPowerUnitPerPhase, Is.EqualTo(BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase));
            Assert.That(_first.Budget.TrySpendForDirectGrid(10), Is.True);
            var energy = _first.Budget.RemainingEnergyUnits;
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out var reused), Is.True);
            Assert.That(reused, Is.SameAs(_first.Budget));
            Assert.That(reused.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _target.Id, out var absent), Is.False);
            Assert.That(absent, Is.Null);
            Assert.That(Assess(Source(_first, Order(_first))).IsReady, Is.True);
            AssertUnchanged(time, space);
            Assert.That(_battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(_first.Budget.IsClosed, Is.True);
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(_battle.CurrentTime, Is.Not.SameAs(time));
            Assert.Throws<InvalidOperationException>(() => _battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out _));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
        }

        [Test]
        public void OpeningBudgetRejectsForeignTokenBeforePowerChanges()
        {
            Start(openBudgets: false);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var other = new BattleSession(space);
            Assert.That(other.TryConfirmPlanning(other.CurrentTime).IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => _battle.TryOpenPhaseGridEnergyBudget(other.CurrentTime, _first.Participant.Id, out _));
            AssertUnchanged(time, space);
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _first.Participant.Id, out var budget), Is.True);
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.Zero);
        }

        private void AssertPhasePowerRejected(BattleTimeSnapshot time, Guid participantId)
        {
            var result = _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>());
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PhasePowerBudgetIncompatible));
            Assert.That(result.FailedParticipantId, Is.EqualTo(participantId));
        }

        private void Start(bool openBudgets = true)
        {
            _battle = new BattleTurnCoordinator(new BattleSpace(new[] { _first.Participant, _second.Participant, _target }),
                InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(_battle.TryGetLocalSession(_first.Participant.Id, out _first.Local), Is.True);
            Assert.That(_battle.TryGetLocalSession(_second.Participant.Id, out _second.Local), Is.True);
            Assert.That(_battle.TryConfirmPlanning(_battle.CurrentTime, out _), Is.True);
            if (openBudgets)
            {
                Assert.That(_battle.TryOpenPhaseGridEnergyBudget(_battle.CurrentTime, _first.Participant.Id, out _first.Budget), Is.True);
                Assert.That(_battle.TryOpenPhaseGridEnergyBudget(_battle.CurrentTime, _second.Participant.Id, out _second.Budget), Is.True);
            }
        }

        private BattleFirePhaseResult Assess(params BattleFireSourceRequest[] sources) => _battle.AssessFirePhase(_battle.CurrentTime,
            Array.Empty<BattleMoveRequest>(), sources, Array.Empty<BattleBrigadeTransferRequest>());

        private BattleFireOrder Order(Shooter source, Guid? id = null, BattleAimTarget aim = null) => new BattleFireOrder(source.Participant.Id,
            new WeaponActionResourceRequest(id ?? Guid.NewGuid(), source.Gun.Id, "main", brigadeId: source.Crew.Id),
            aim ?? BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m)), 1, 1, new BattlePosition(15m, 5m));

        private static BattleFireSourceRequest Source(Shooter shooter, params BattleFireOrder[] orders) =>
            new BattleFireSourceRequest(shooter.Mapping, shooter.Budget, orders);

        private void AssertUnchanged(BattleTimeSnapshot time, BattleSpace space)
        {
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.That(_first.Local.LastPhaseResult, Is.Null);
            Assert.That(_second.Local.LastPhaseResult, Is.Null);
            Assert.That(_first.Mount.RecordedShotCount, Is.Zero);
            Assert.That(_second.Mount.RecordedShotCount, Is.Zero);
        }

        private static Shooter CreateShooter(Guid id, decimal x, BattleFacing facing)
        {
            var bastion = new Bastion(id, "Shooter", 4, 1);
            Install(bastion, 0, new PowerGenerationFeatureDefinition(300, 0));
            var gun = Install(bastion, 1, new WeaponMountFeatureDefinition("main", "test.weapon", WeaponDeliveryMode.InstantBeam,
                5, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.DirectGrid));
            var crew = new Brigade(1, BrigadeType.Gunner, 2, 6);
            Assert.That(bastion.TryAddBrigade(crew), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(crew.Id, gun.Id).IsSuccess, Is.True);
            Assert.That(gun.TryGetWeaponMount("main", out var mount), Is.True);
            Assert.That(mount.TryBeginPreparation(), Is.True);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(x, 0m), new BattleGeometry(40m, 10m, facing));
            return new Shooter { Participant = participant, Gun = gun, Mount = mount, Crew = crew,
                Mapping = new BastionBattleGridMapping(participant, 10m, 10m, default) };
        }

        private static ModuleInstance Install(Bastion bastion, int x, params IModuleFeatureDefinition[] features)
        {
            var original = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.fire.phase", "test.fire.phase", original.Category, original.Type,
                new GridSize(1, 1), original.MassKg, original.Cost, original.MaxDurability,
                original.DamagedDurabilityThreshold, original.CriticalDurabilityThreshold, 10, 10, 0, original.CrewRequirement, features);
            var placed = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(placed.IsSuccess, Is.True);
            placed.Module.SetPowerMode(ModulePowerMode.Active);
            return placed.Module;
        }

        private sealed class Shooter
        {
            public BattleParticipant Participant;
            public ModuleInstance Gun;
            public WeaponMountState Mount;
            public Brigade Crew;
            public BastionBattleGridMapping Mapping;
            public BastionTurnSession Local;
            public PhaseGridEnergyBudget Budget;
        }
    }
}
