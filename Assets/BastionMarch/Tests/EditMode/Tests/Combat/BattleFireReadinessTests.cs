using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.EditModeTests.Support;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleFireReadinessTests
    {
        private Bastion _bastion;
        private BattleParticipant _source;
        private BattleParticipant _target;
        private BastionBattleGridMapping _mapping;
        private BattleTurnCoordinator _battle;
        private BastionTurnSession _local;
        private BrigadeWorkProfileCatalog _profiles;
        private ModuleInstance _gun;
        private Brigade _crew;
        private PhaseGridEnergyBudget _budget;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion("Fire readiness", 6, 1);
            Install(0, new PowerGenerationFeatureDefinition(300, 0));
            _gun = InstallGun(1, 5);
            _crew = AddCrew(_gun, 2);
            _profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            _source = BattleParticipant.FromBastion(_bastion, Guid.NewGuid(), default,
                new BattleGeometry(60m, 10m, BattleFacing.Right));
            _target = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Target", new BattlePosition(100m, 0m),
                new BattleGeometry(20m, 10m, BattleFacing.Left));
            _mapping = new BastionBattleGridMapping(_source, 10m, 10m, default);
        }

        [Test]
        public void ReadyUnderstaffedCrewPassesWithoutSpendingOrAdvancing()
        {
            Start();
            var order = Order();
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy = _budget.RemainingEnergyUnits;
            var result = Assess(order);
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders.Count, Is.EqualTo(1));
            Assert.That(result.Orders[0].Order, Is.SameAs(order));
            Assert.That(result.Orders[0].LaunchPosition, Is.EqualTo(new BattlePosition(-15m, 5m)));
            Assert.That(Mount(_gun).RecordedShotCount, Is.Zero);
            Assert.That(Mount(_gun).IsReadyToFire, Is.True);
            Assert.That(_budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_local.LastPhaseResult, Is.Null);
            Assert.That(Assess(order).IsReady, Is.True);
        }

        [Test]
        public void TwoIndependentWeaponsShareTheBudgetWithoutSpending()
        {
            var other = InstallGun(2, 0);
            Start();
            var energy = _budget.RemainingEnergyUnits;
            var result = Assess(Order(), Order(other, null));
            Assert.That(result.IsReady, Is.True);
            Assert.That(result.Orders.Count, Is.EqualTo(2));
            Assert.That(_budget.RemainingEnergyUnits, Is.EqualTo(energy));
        }

        [Test]
        public void AggregateGridShortageRejectsEvenIndividuallyReadyActions()
        {
            var second = InstallGun(2, 0);
            var third = InstallGun(3, 0);
            Start();
            var firstOrder = Order();
            var secondOrder = Order(second, null);
            var thirdOrder = Order(third, null);
            Assert.That(Assess(firstOrder).IsReady, Is.True);
            Assert.That(Assess(secondOrder).IsReady, Is.True);
            Assert.That(Assess(thirdOrder).IsReady, Is.True);
            var result = Reject(BattleFireReadinessFailureReason.ResourcesNotReady, firstOrder, secondOrder, thirdOrder);
            Assert.That(result.ResourceBatchFailureReason, Is.EqualTo(WeaponActionResourceBatchFailureReason.DirectGridBatchRejected));
        }

        [Test]
        public void EmptyBatchIsRejected()
        {
            Start();
            Reject(BattleFireReadinessFailureReason.EmptyBatch);
        }

        [Test]
        public void MissingBudgetDoesNotOpenOne()
        {
            Start(openBudget: false);
            var result = Assess(Order());
            Assert.That(result.FailureReason, Is.EqualTo(BattleFireReadinessFailureReason.BudgetMissing));
            Assert.That(Mount(_gun).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void UnownedBudgetIsRejected()
        {
            Start();
            _budget = new PhaseGridEnergyBudget(_budget.PowerDistribution, 1, 1, 1);
            Reject(BattleFireReadinessFailureReason.BudgetMismatch, Order());
        }

        [Test]
        public void ClosedBudgetIsRejected()
        {
            // Inject an already closed owned budget before the session claims the Bastion.
            var closedBudget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            closedBudget.Close();
            Start(openBudget: false);
            _budget = closedBudget;
            Assert.That(_bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(_budget));
            Assert.That(_budget.IsClosed, Is.True);
            Reject(BattleFireReadinessFailureReason.BudgetClosed, Order());
        }

        [Test]
        public void DuplicateOrderIsRejected()
        {
            Start();
            var order = Order();
            Reject(BattleFireReadinessFailureReason.DuplicateOrder, order, order);
        }

        [Test]
        public void DuplicateMountIsRejected()
        {
            Start();
            Reject(BattleFireReadinessFailureReason.DuplicateMount, Order(), Order());
        }

        [Test]
        public void DuplicateBrigadeAcrossMountsIsRejected()
        {
            var second = InstallGun(2, 5);
            Start();
            Reject(BattleFireReadinessFailureReason.DuplicateBrigade, Order(), Order(second, _crew.Id));
        }

        [Test]
        public void WrongOrderPhaseRetainsSpatialFailure()
        {
            Start();
            var result = Reject(BattleFireReadinessFailureReason.SpatialRejected, Order(phase: 2));
            Assert.That(result.SpatialFailure.FailureReason, Is.EqualTo(BattleFireOrderFailureReason.WrongPhase));
        }

        [Test]
        public void MissingCrewIsRejectedByExistingAssessor()
        {
            Start();
            var result = Reject(BattleFireReadinessFailureReason.CrewNotReady, Order(_gun, null));
            Assert.That(result.CrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.CrewRequired));
        }

        [Test]
        public void DisbandedCrewIsRejected()
        {
            Start();
            _crew.ApplyCasualties(_crew.CurrentPersonnel);
            var result = Reject(BattleFireReadinessFailureReason.CrewNotReady, Order());
            Assert.That(result.CrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.BrigadeDisbanded));
        }

        [Test]
        public void IncapacitatedLivingCrewStillRejectsStrictReadiness()
        {
            Start();
            _crew.ApplyWounds(0, _crew.CurrentPersonnel);
            var order = Order();
            var result = Reject(BattleFireReadinessFailureReason.CrewNotReady, order);
            Assert.That(result.CrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.InsufficientPersonnel));
            Assert.That(result.FailedOrderId, Is.EqualTo(order.OrderId));
            Assert.That(_crew.IsDisbanded, Is.False);
            Assert.That(_crew.WorkCapablePersonnel, Is.Zero);
            var time = _battle.CurrentTime;
            var phase = _battle.AssessFirePhase(time, Array.Empty<BattleMoveRequest>(),
                new[] { new BattleFireSourceRequest(_mapping, _budget, new[] { order }) },
                Array.Empty<BattleBrigadeTransferRequest>());
            Assert.That(phase.IsReady, Is.False);
            Assert.That(phase.FailureReason, Is.EqualTo(BattleFirePhaseFailureReason.ReadinessRejected));
            Assert.That(phase.ReadinessFailure.CrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.InsufficientPersonnel));
            Assert.That(phase.FailedOrders, Is.Empty);
            Assert.That(_budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.FireJournal, Is.Empty);
            Assert.That(_battle.IsFaulted, Is.False);
        }

        [Test]
        public void CrewAddedAfterPlanningIsNotAConfirmedParticipant()
        {
            Start();
            var other = AddCrew(_gun, 3);
            Reject(BattleFireReadinessFailureReason.BrigadeNotInPlan, Order(_gun, other.Id));
        }

        [Test]
        public void ReservedCrewCannotAlsoFire()
        {
            Start(plan: session => ReservePreparation(session, _crew));
            Reject(BattleFireReadinessFailureReason.BrigadeReserved, Order());
        }

        [Test]
        public void MountReservedByOtherCrewCannotAlsoFire()
        {
            var other = AddCrew(_gun, 3);
            Start(plan: session => ReservePreparation(session, other));
            Reject(BattleFireReadinessFailureReason.MountReserved, Order());
        }

        [Test]
        public void ReservationConflictSelectionIsStableAcrossInputOrder()
        {
            var second = InstallGun(2, 5);
            var secondCrew = AddCrew(second, 3);
            Start(plan: session =>
            {
                ReservePreparation(session, _crew);
                var preparation = new PrepareWeaponMountOrder(Guid.NewGuid(), secondCrew.Id, second.Id, "main");
                Assert.That(session.Draft.TryAddOrderWithReservation(preparation,
                    new PhaseReservation(preparation.OrderId, 1, secondCrew.Id)), Is.True);
            });

            var firstOrder = Order();
            var secondOrder = Order(second, secondCrew.Id);
            var expected = _gun.Id.CompareTo(second.Id) < 0 ? firstOrder : secondOrder;
            var forward = Reject(BattleFireReadinessFailureReason.BrigadeReserved, firstOrder, secondOrder);
            var reverse = Reject(BattleFireReadinessFailureReason.BrigadeReserved, secondOrder, firstOrder);
            Assert.That(forward.FailedOrderId, Is.EqualTo(expected.OrderId));
            Assert.That(reverse.FailedOrderId, Is.EqualTo(expected.OrderId));
            Assert.That(Mount(_gun).RecordedShotCount, Is.Zero);
            Assert.That(Mount(second).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void FutureReservationDoesNotBlockCurrentFireButItsOrderIdStillConflicts()
        {
            var preparation = new PrepareWeaponMountOrder(Guid.NewGuid(), _crew.Id, _gun.Id, "main");
            Start(plan: session => Assert.That(session.Draft.TryAddOrderWithReservation(preparation,
                new PhaseReservation(preparation.OrderId, 2, _crew.Id)), Is.True));
            var order = Order();
            Assert.That(Assess(order).IsReady, Is.True);
            var conflict = new BattleFireOrder(order.SourceParticipantId,
                new WeaponActionResourceRequest(preparation.OrderId, _gun.Id, "main", brigadeId: _crew.Id),
                order.Target, order.TurnNumber, order.ActionPhase, order.LocalLaunchPoint);
            var rejected = Reject(BattleFireReadinessFailureReason.LocalOrderConflict, conflict);
            Assert.That(rejected.FailedOrderId, Is.EqualTo(preparation.OrderId));
            Assert.That(Assess(order).IsReady, Is.True);
        }

        [Test]
        public void IdleMountIsRejectedByResourceAssessment()
        {
            Assert.That(Mount(_gun).TryCancelPreparation(), Is.True);
            Start();
            var result = Reject(BattleFireReadinessFailureReason.ResourcesNotReady, Order());
            Assert.That(result.ResourceFailure.ResourceFailureReason, Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponNotReady));
        }

        [Test]
        public void DestroyedMountIsRejectedByResourceAssessment()
        {
            Start();
            _gun.ApplyDamage(_gun.CurrentDurability);
            var result = Reject(BattleFireReadinessFailureReason.ResourcesNotReady, Order());
            Assert.That(result.ResourceFailure.ResourceFailureReason, Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleUnavailable));
        }

        [Test]
        public void PreviouslyExecutedMountCannotBeApprovedAgain()
        {
            Start();
            var order = Order();
            // Inject only an already-executed ledger marker for this defensive
            // readiness test. Public battle execution must never bypass the coordinator.
            PhaseTestAccess.RecordExecutedWeaponAction(_budget, order.OrderId, _gun.Id, "main", _crew.Id);
            Reject(BattleFireReadinessFailureReason.ActionAlreadyExecuted, Order());
        }

        private void Start(bool openBudget = true, Action<BastionTurnSession> plan = null)
        {
            _battle = new BattleTurnCoordinator(new BattleSpace(new[] { _source, _target }), _profiles);
            Assert.That(_battle.TryGetLocalSession(_source.Id, out _local), Is.True);
            plan?.Invoke(_local);
            Assert.That(_battle.TryConfirmPlanning(_battle.CurrentTime, out _), Is.True);
            _budget = openBudget ? _local.GetCurrentPhaseGridEnergyBudget() : null;
        }

        private void ReservePreparation(BastionTurnSession session, Brigade crew)
        {
            var order = new PrepareWeaponMountOrder(Guid.NewGuid(), crew.Id, _gun.Id, "main");
            Assert.That(session.Draft.TryAddOrderWithReservation(order, new PhaseReservation(order.OrderId, 1, crew.Id)), Is.True);
        }

        private ModuleInstance Install(int x, params IModuleFeatureDefinition[] features)
        {
            var template = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.fire.readiness", "test.fire.readiness", template.Category, template.Type,
                new GridSize(1, 1), template.MassKg, template.Cost, template.MaxDurability,
                template.DamagedDurabilityThreshold, template.CriticalDurabilityThreshold, 10, 10, 0,
                template.CrewRequirement, features);
            var placement = _bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(placement.IsSuccess, Is.True);
            placement.Module.SetPowerMode(ModulePowerMode.Active);
            return placement.Module;
        }

        private ModuleInstance InstallGun(int x, int gunners)
        {
            var weapon = new WeaponMountFeatureDefinition("main", "test.weapon", WeaponDeliveryMode.InstantBeam,
                gunners, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.DirectGrid);
            var module = Install(x, weapon);
            Assert.That(Mount(module).TryBeginPreparation(), Is.True);
            return module;
        }

        private Brigade AddCrew(ModuleInstance module, int personnel)
        {
            var crew = new Brigade(_bastion.BrigadeCount + 1, BrigadeType.Gunner, personnel, 6);
            Assert.That(_bastion.TryAddBrigade(crew), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(crew.Id, module.Id).IsSuccess, Is.True);
            return crew;
        }

        private static WeaponMountState Mount(ModuleInstance module)
        {
            Assert.That(module.TryGetWeaponMount("main", out var mount), Is.True);
            return mount;
        }

        private BattleFireOrder Order(int phase = 1) => Order(_gun, _crew.Id, phase);

        private BattleFireOrder Order(ModuleInstance module, Guid? crewId, int phase = 1)
        {
            var resources = new WeaponActionResourceRequest(Guid.NewGuid(), module.Id, "main", brigadeId: crewId);
            return new BattleFireOrder(_source.Id, resources, BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(5m, 5m)),
                1, phase, new BattlePosition(module.Position.X * 10m + 5m, 5m));
        }

        private BattleFireReadinessResult Assess(params BattleFireOrder[] orders)
        {
            return BattleFireReadinessAssessor.Assess(_battle.Space, _battle.CurrentTime, _local, _mapping, orders, _budget, _profiles);
        }

        private BattleFireReadinessResult Reject(BattleFireReadinessFailureReason expected, params BattleFireOrder[] orders)
        {
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var energy = _budget.RemainingEnergyUnits;
            var result = Assess(orders);
            Assert.That(result.IsReady, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(expected));
            Assert.That(result.Orders, Is.Empty);
            Assert.That(_budget.RemainingEnergyUnits, Is.EqualTo(energy));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            Assert.That(_local.LastPhaseResult, Is.Null);
            return result;
        }
    }
}
