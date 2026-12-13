using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponMountReloadAssessorTests
    {
        private Bastion _bastion;
        private ModuleInstance _module;
        private Brigade _brigade;
        private WeaponMountState _mount;
        private ReloadWeaponMountOrder _order;

        [SetUp]
        public void SetUp()
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var weapon = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.reload-test",
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 5,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: 2,
                cooldownPhases: 3,
                energyPerShot: 0);

            var definition = new ModuleDefinition(
                id: "module.reload-test",
                nameLocalizationKey: "module.reload-test",
                category: source.Category,
                type: source.Type,
                size: source.Size,
                massKg: source.MassKg,
                cost: source.Cost,
                maxDurability: source.MaxDurability,
                damagedDurabilityThreshold:
                    source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold:
                    source.CriticalDurabilityThreshold,
                idlePowerConsumption: source.IdlePowerConsumption,
                activePowerConsumption: source.ActivePowerConsumption,
                heatGeneration: source.HeatGeneration,
                crewRequirement: new CrewRequirement(new[]
                {
                    new ModuleWorkRequirement(WorkType.Mechanical, 2, 3, 12)
                }),
                features: new IModuleFeatureDefinition[] { weapon });

            _bastion = new Bastion("reload-test", 2, 1);

            ModulePlacementResult placement =
                _bastion.TryInstallModule(
                    definition,
                    new GridPosition(0, 0));

            Assert.That(placement.IsSuccess, Is.True);

            _module = placement.Module;

            Assert.That(
                _module.TryGetWeaponMount("main", out _mount),
                Is.True);

            _brigade = new Brigade(1, BrigadeType.Gunner, 6, 6, experience: 50);

            Assert.That(_bastion.TryAddBrigade(_brigade), Is.True);

            Assert.That(
                _bastion.TryDeployBrigadeToModule(
                    _brigade.Id, _module.Id).IsSuccess,
                Is.True);

            _order = OrderFor(_brigade.Id);
        }

        [Test]
        public void EligibleCrewCanReloadWithoutAssessmentMutation()
        {
            RecordShot();

            WeaponMountReloadFailureReason result =
                WeaponMountReloadAssessor.Assess(_bastion, _order);

            Assert.That(result,
                Is.EqualTo(WeaponMountReloadFailureReason.None));

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(3));

            Assert.That(_mount.TryApplyReloadPhase(), Is.True);

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(3));
        }

        [Test]
        public void IncapacitatedLivingCrewCannotReloadWeapon()
        {
            RecordShot();
            _brigade.ApplyWounds(0, _brigade.CurrentPersonnel);
            Assert.That(_brigade.IsDisbanded, Is.False);
            Assert.That(WeaponMountReloadAssessor.Assess(_bastion, _order),
                Is.EqualTo(WeaponMountReloadFailureReason.InsufficientPersonnel));
            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
        }

        [Test]
        public void MountCannotReloadBeforeShotOrAfterReloadComplete()
        {
            Assert.That(
                WeaponMountReloadAssessor.Assess(_bastion, _order),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.MountNotReloading));

            RecordShot();

            Assert.That(_mount.TryApplyReloadPhase(), Is.True);
            Assert.That(_mount.TryApplyReloadPhase(), Is.True);

            Assert.That(_mount.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));

            Assert.That(
                WeaponMountReloadAssessor.Assess(_bastion, _order),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.MountNotReloading));
        }

        [Test]
        public void UnknownMountAndModuleAreRejected()
        {
            RecordShot();

            var missingMount = new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                _brigade.Id,
                _module.Id,
                "missing");

            Assert.That(
                WeaponMountReloadAssessor.Assess(
                    _bastion, missingMount),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.WeaponMountNotFound));

            var missingModule = new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                _brigade.Id,
                Guid.NewGuid(),
                "main");

            Assert.That(
                WeaponMountReloadAssessor.Assess(
                    _bastion, missingModule),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.ModuleNotFound));
        }

        [Test]
        public void CrewMustBeDeployedToWeaponCompartment()
        {
            RecordShot();

            var other = new Brigade(
                2, BrigadeType.Gunner, 6, 6);

            Assert.That(_bastion.TryAddBrigade(other), Is.True);

            Assert.That(
                WeaponMountReloadAssessor.Assess(
                    _bastion, OrderFor(other.Id)),
                Is.EqualTo(
                    WeaponMountReloadFailureReason.BrigadeNotDeployed));
        }

        [Test]
        public void UnderstaffedCrewCanReloadWeapon()
        {
            RecordShot();

            var smallCrew = new Brigade(3, BrigadeType.Gunner, 3, 3);

            Assert.That(_bastion.TryAddBrigade(smallCrew), Is.True);

            Assert.That(
                _bastion.TryDeployBrigadeToModule(smallCrew.Id, _module.Id).IsSuccess,
                Is.True);

            Assert.That(
                WeaponMountReloadAssessor.Assess(_bastion, OrderFor(smallCrew.Id)),
                Is.EqualTo(WeaponMountReloadFailureReason.None));

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
        }

        [Test]
        public void ResolverExecutesReloadAndCooldownTogether()
        {
            RecordShot();

            var run = CreateRun(null, (_order, 1));

            PhaseResolutionResult result =
                run.Resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(result.RejectedOrderCount, Is.Zero);

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(2));
            Assert.That(_mount.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));

            Assert.That(run.Registry.TryGet(
                _order.OrderId, out var execution), Is.True);

            Assert.That(execution.IsCompleted, Is.True);
            Assert.That(run.Cycle.CurrentActionPhase, Is.EqualTo(2));
        }

        private TurnBrigadeParticipant[] Participants()
        {
            return _bastion.Brigades
                .Select(brigade => new TurnBrigadeParticipant(
                    brigade.Id,
                    brigade.Number))
                .ToArray();
        }

        private (
            TurnCycle Cycle,
            OrderExecutionRegistry Registry,
            TurnPhaseResolver Resolver)
            CreateRun(
                IPersistentWorldPhaseProcessor processor = null,
                params (ReloadWeaponMountOrder Order, int Phase)[] scheduled)
        {
            var cycle = new TurnCycle(
                1,
                2,
                Participants());

            var registry = new OrderExecutionRegistry();

            TurnPhaseResolver resolver = CreateResolver(
                cycle,
                registry,
                processor,
                scheduled);

            return (cycle, registry, resolver);
        }

        private TurnPhaseResolver CreateResolver(
            TurnCycle cycle,
            OrderExecutionRegistry registry,
            IPersistentWorldPhaseProcessor processor,
            params (ReloadWeaponMountOrder Order, int Phase)[] scheduled)
        {
            var draft = new TurnPlanDraft(
                cycle.TurnNumber,
                cycle.ActionPhaseCount,
                cycle.ActiveBrigades);

            foreach (var item in scheduled)
            {
                Assert.That(
                    draft.TryAddOrderWithReservation(
                        item.Order,
                        new PhaseReservation(
                            item.Order.OrderId,
                            item.Phase,
                            item.Order.BrigadeId)),
                    Is.True);
            }

            ConfirmedTurnPlan plan =
                ConfirmedTurnPlan.CreateSnapshot(draft);

            Assert.That(
                cycle.TryConfirmPlanning().IsSuccess,
                Is.True);

            return new TurnPhaseResolver(
                cycle,
                plan,
                registry,
                brigadeId => null,
                _bastion,
                persistentWorldProcessor: processor);
        }

        private sealed class FailingProcessor
            : IPersistentWorldPhaseProcessor
        {
            public PersistentWorldPhaseResult PreparePhase(
                PersistentWorldPhaseContext context)
            {
                throw new InvalidOperationException(
                    "Test persistent preparation failure.");
            }
        }

        private ReloadWeaponMountOrder OrderFor(Guid brigadeId)
        {
            return new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                brigadeId,
                _module.Id,
                "main");
        }

        private void RecordShot()
        {
            Assert.That(_mount.TryBeginPreparation(), Is.True);
            Assert.That(_mount.IsReadyToFire, Is.True);
            Assert.That(_mount.TryRecordShot(), Is.True);
        }

        [Test]
        public void ReloadProgressContinuesAcrossTurns()
        {
            RecordShot();

            var first = CreateRun(null, (_order, 1));

            first.Resolver.ResolvePhase(1);
            first.Resolver.ResolvePhase(2);

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(1));

            Assert.That(first.Cycle.TryBeginNextTurn(
                Participants()).IsSuccess, Is.True);

            var nextOrder = OrderFor(_brigade.Id);

            TurnPhaseResolver nextResolver = CreateResolver(
                first.Cycle,
                first.Registry,
                null,
                (nextOrder, 1));

            PhaseResolutionResult result = nextResolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(_mount.RemainingReloadPhases, Is.Zero);
            Assert.That(_mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(_mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(first.Cycle.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void TwoCrewOrdersOnSameMountAreContested()
        {
            RecordShot();

            var second = new Brigade(
                2, BrigadeType.Gunner, 6, 6);

            Assert.That(_bastion.TryAddBrigade(second), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(
                second.Id, _module.Id).IsSuccess, Is.True);

            var secondOrder = OrderFor(second.Id);

            var run = CreateRun(
                null,
                (_order, 1),
                (secondOrder, 1));

            PhaseResolutionResult result =
                run.Resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(result.RejectedOrderCount, Is.EqualTo(2));

            Assert.That(result.OrderEntries.All(entry =>
                entry.WeaponReloadFailureReason ==
                    WeaponMountReloadFailureReason.MountContested),
                Is.True);

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(2));
            Assert.That(run.Registry.Count, Is.EqualTo(2));
        }

        [Test]
        public void InvalidMountDoesNotBlockValidReload()
        {
            RecordShot();

            var second = new Brigade(
                2, BrigadeType.Gunner, 6, 6);

            Assert.That(_bastion.TryAddBrigade(second), Is.True);
            Assert.That(_bastion.TryDeployBrigadeToModule(
                second.Id, _module.Id).IsSuccess, Is.True);

            var invalid = new ReloadWeaponMountOrder(
                Guid.NewGuid(),
                second.Id,
                _module.Id,
                "missing");

            var run = CreateRun(
                null,
                (_order, 1),
                (invalid, 1));

            PhaseResolutionResult result =
                run.Resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));

            Assert.That(result.OrderEntries.Any(entry =>
                entry.WeaponReloadFailureReason ==
                    WeaponMountReloadFailureReason.WeaponMountNotFound),
                Is.True);

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(2));
        }

        [Test]
        public void InvalidatedReloadOrderFailsBeforeWorldMutation()
        {
            RecordShot();

            var run = CreateRun(null, (_order, 1));

            // После подтверждения плана отсек захвачен.
            _module.SetControlState(ModuleControlState.Occupied);

            PhaseResolutionResult result =
                run.Resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));

            Assert.That(result.OrderEntries.Single()
                    .WeaponReloadFailureReason,
                Is.EqualTo(
                    WeaponMountReloadFailureReason
                        .ModuleNotFriendlyControlled));

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(2));

            Assert.That(run.Registry.TryGet(
                _order.OrderId, out var execution), Is.True);

            Assert.That(execution.IsFailed, Is.True);
        }

        [Test]
        public void ReloadOrderWithoutShotIsRejected()
        {
            var run = CreateRun(null, (_order, 1));

            PhaseResolutionResult result =
                run.Resolver.ResolvePhase(1);

            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));
            Assert.That(result.CommittedOrderCount, Is.Zero);

            Assert.That(result.OrderEntries.Single()
                    .WeaponReloadFailureReason,
                Is.EqualTo(
                    WeaponMountReloadFailureReason.MountNotReloading));

            Assert.That(_mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(_mount.RemainingReloadPhases, Is.Zero);
        }

        [Test]
        public void FailedPersistentPreparationDoesNotReloadOrCool()
        {
            RecordShot();

            var run = CreateRun(
                new FailingProcessor(),
                (_order, 1));

            Assert.Throws<InvalidOperationException>(() =>
                run.Resolver.ResolvePhase(1));

            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(3));

            Assert.That(run.Registry.Count, Is.Zero);
            Assert.That(run.Cycle.CurrentActionPhase, Is.EqualTo(1));
        }

        [Test]
        public void WithoutReloadOrdersOnlyCooldownAdvances()
        {
            RecordShot();

            var run = CreateRun();

            PhaseResolutionResult result =
                run.Resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(_mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(_mount.RemainingCooldownPhases, Is.EqualTo(2));
        }
    }
}
