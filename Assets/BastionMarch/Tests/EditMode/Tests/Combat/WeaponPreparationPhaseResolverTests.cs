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
    public sealed class WeaponPreparationPhaseResolverTests
    {
        private Bastion _bastion;
        private ModuleInstance _armed;
        private Brigade _first;
        private Brigade _second;
        private TurnCycle _cycle;
        private OrderExecutionRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var definition = new ModuleDefinition(
                id: "module.weapon-phase-test",
                nameLocalizationKey: "module.weapon-phase-test",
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
                features: new IModuleFeatureDefinition[]
                {
                    Mount("main"),
                    Mount("secondary")
                });

            _bastion = new Bastion("weapon-phase-test", 2, 1);

            ModulePlacementResult placement =
                _bastion.TryInstallModule(
                    definition, new GridPosition(0, 0));

            Assert.That(placement.IsSuccess, Is.True);
            _armed = placement.Module;

            _first = new Brigade(1, BrigadeType.Gunner, 6, 6, experience: 50);
            _second = new Brigade(2, BrigadeType.Gunner, 6, 6, experience: 50);

            Assert.That(_bastion.TryAddBrigade(_first), Is.True);
            Assert.That(_bastion.TryAddBrigade(_second), Is.True);

            Assert.That(_bastion.TryDeployBrigadeToModule(
                _first.Id, _armed.Id).IsSuccess, Is.True);

            Assert.That(_bastion.TryDeployBrigadeToModule(
                _second.Id, _armed.Id).IsSuccess, Is.True);

            _cycle = new TurnCycle(
                1, 2, Participants());

            _registry = new OrderExecutionRegistry();
        }

        [Test]
        public void TargetedPreparationPersistsAcrossTurnsAndRetargetsWithoutMechanicalReset()
        {
            var targetId = Guid.NewGuid();
            var firstTarget = BattleAimTarget.AtParticipant(targetId, new BattlePosition(1m, 1m));
            var equivalent = BattleAimTarget.AtParticipant(targetId, new BattlePosition(1m, 1m));
            var nextTarget = BattleAimTarget.AtParticipant(targetId, new BattlePosition(2m, 1m));
            PrepareWeaponMountOrder Aim(BattleAimTarget target) =>
                new PrepareWeaponMountOrder(Guid.NewGuid(), _first.Id, _armed.Id, "main", target);

            var firstTurn = CreateResolver(null, (Aim(firstTarget), 1), (Aim(equivalent), 2));
            firstTurn.ResolvePhase(1);
            firstTurn.ResolvePhase(2);
            var mount = GetMount("main");
            Assert.That(mount.PreparationProgress, Is.EqualTo(2));
            Assert.That(mount.BoundAimTarget, Is.SameAs(firstTarget));
            Assert.That(_cycle.TryBeginNextTurn(Participants()).IsSuccess, Is.True);

            var nextTurn = CreateResolver(null, (Aim(equivalent), 1), (Aim(nextTarget), 2));
            nextTurn.ResolvePhase(1);
            Assert.That(mount.IsReadyToFire, Is.True);
            Assert.That(mount.HasCompatibleAim(equivalent), Is.True);
            Assert.That(mount.HasCompatibleAim(nextTarget), Is.False);
            nextTurn.ResolvePhase(2);
            Assert.That(mount.PreparationProgress, Is.EqualTo(2));
            Assert.That(mount.IsReadyToFire, Is.True);
            Assert.That(mount.BoundAimTarget, Is.SameAs(nextTarget));
            Assert.That(mount.HasCompatibleAim(equivalent), Is.False);
            Assert.That(mount.TryRecordShot(), Is.True);
            Assert.That(mount.BoundAimTarget, Is.Null);
        }

        [Test]
        public void RetargetingClearsFractionalAimingButPreservesMechanicalWork()
        {
            var mount = GetMount("main");
            var first = BattleAimTarget.AtWorldPoint(new BattlePosition(1m, 1m));
            var next = BattleAimTarget.AtWorldPoint(new BattlePosition(2m, 1m));
            Assert.That(mount.TryApplyPreparationPhase(1m, first), Is.True);
            Assert.That(mount.TryApplyPreparationPhase(1m, first), Is.True);
            Assert.That(mount.TryApplyPreparationPhase(0.75m, first), Is.True);
            Assert.That(mount.AimingWorkFraction, Is.EqualTo(0.75m));
            Assert.That(mount.TryApplyPreparationPhase(0.5m, next), Is.True);
            Assert.That(mount.PreparationProgress, Is.EqualTo(2));
            Assert.That(mount.AimingProgress, Is.Zero);
            Assert.That(mount.AimingWorkFraction, Is.EqualTo(0.5m));
            Assert.That(mount.TryApplyPreparationPhase(0.5m), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);
            Assert.That(mount.BoundAimTarget, Is.SameAs(next));
            Assert.That(mount.TryCancelPreparation(), Is.True);
            Assert.That(mount.BoundAimTarget, Is.Null);
        }

        [Test]
        public void OrdersAdvancePreparationInSeparatePhases()
        {
            var first = Order(_first);
            var second = Order(_first);

            TurnPhaseResolver resolver = CreateResolver(
                null,
                (first, 1),
                (second, 2));

            PhaseResolutionResult phase1 = resolver.ResolvePhase(1);
            WeaponMountState mount = GetMount("main");

            Assert.That(phase1.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Preparing));
            Assert.That(mount.PreparationProgress, Is.EqualTo(1));

            PhaseResolutionResult phase2 = resolver.ResolvePhase(2);

            Assert.That(phase2.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(mount.PreparationProgress, Is.EqualTo(2));
            Assert.That(mount.AimingProgress, Is.Zero);
            Assert.That(_registry.Count, Is.EqualTo(2));
            Assert.That(_cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void DifferentBrigadesCanPrepareSameMountInSeparatePhases()
        {
            TurnPhaseResolver resolver = CreateResolver(null, (Order(_second), 2), (Order(_first), 1));

            var first = resolver.ResolvePhase(1);
            Assert.That(first.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(first.RejectedOrderCount, Is.Zero);
            Assert.That(GetMount("main").PreparationProgress, Is.EqualTo(1));

            var second = resolver.ResolvePhase(2);
            Assert.That(second.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(second.RejectedOrderCount, Is.Zero);
            Assert.That(GetMount("main").PreparationProgress, Is.EqualTo(2));
            Assert.That(GetMount("main").Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(_registry.Count, Is.EqualTo(2));
            Assert.That(_cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
        }

        [Test]
        public void NextTurnContinuesExistingWeaponPreparation()
        {
            TurnPhaseResolver firstTurn = CreateResolver(
                null,
                (Order(_first), 1),
                (Order(_first), 2));

            firstTurn.ResolvePhase(1);
            firstTurn.ResolvePhase(2);

            Assert.That(_cycle.TryBeginNextTurn(
                Participants()).IsSuccess, Is.True);

            TurnPhaseResolver nextTurn = CreateResolver(
                null,
                (Order(_first), 1));

            PhaseResolutionResult result = nextTurn.ResolvePhase(1);

            WeaponMountState mount = GetMount("main");

            Assert.That(result.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(mount.AimingProgress, Is.EqualTo(1));
            Assert.That(_cycle.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void InvalidatedOrderFailsWithoutAdvancingWeapon()
        {
            var order = Order(_first);
            TurnPhaseResolver resolver = CreateResolver(null, (order, 1));

            // Условия изменились после подтверждения плана.
            _armed.SetControlState(ModuleControlState.Occupied);

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));
            Assert.That(result.OrderEntries.Single()
                    .WeaponPreparationFailureReason,
                Is.EqualTo(WeaponMountPreparationFailureReason
                    .ModuleNotFriendlyControlled));

            Assert.That(GetMount("main").Stage,
                Is.EqualTo(WeaponMountStage.Idle));

            Assert.That(_registry.TryGet(
                order.OrderId, out var execution), Is.True);
            Assert.That(execution.IsFailed, Is.True);
            Assert.That(execution.CompletedPhases, Is.Zero);
        }

        [Test]
        public void TwoBrigadesCannotPrepareSameMountInSamePhase()
        {
            TurnPhaseResolver resolver = CreateResolver(
                null,
                (Order(_first), 1),
                (Order(_second), 1));

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(result.RejectedOrderCount, Is.EqualTo(2));

            Assert.That(result.OrderEntries.All(entry =>
                entry.WeaponPreparationFailureReason ==
                    WeaponMountPreparationFailureReason.MountContested),
                Is.True);

            Assert.That(GetMount("main").PreparationProgress, Is.Zero);
            Assert.That(GetMount("main").Stage,
                Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(_registry.Count, Is.EqualTo(2));
        }

        [Test]
        public void DifferentMountsCanAdvanceInSamePhase()
        {
            TurnPhaseResolver resolver = CreateResolver(
                null,
                (Order(_first, "main"), 1),
                (Order(_second, "secondary"), 1));

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.EqualTo(2));
            Assert.That(result.RejectedOrderCount, Is.Zero);

            Assert.That(GetMount("main").PreparationProgress,
                Is.EqualTo(1));
            Assert.That(GetMount("secondary").PreparationProgress,
                Is.EqualTo(1));
        }

        [Test]
        public void InvalidMountDoesNotBlockValidOrder()
        {
            TurnPhaseResolver resolver = CreateResolver(
                null,
                (Order(_first, "main"), 1),
                (Order(_second, "missing"), 1));

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));

            Assert.That(result.OrderEntries.Any(entry =>
                entry.WeaponPreparationFailureReason ==
                    WeaponMountPreparationFailureReason.WeaponMountNotFound),
                Is.True);

            Assert.That(GetMount("main").PreparationProgress,
                Is.EqualTo(1));
        }

        [Test]
        public void PersistentPreparationFailureDoesNotMutateWeapon()
        {
            TurnPhaseResolver resolver = CreateResolver(
                new FailingProcessor(),
                (Order(_first), 1));

            Assert.Throws<InvalidOperationException>(() =>
                resolver.ResolvePhase(1));

            Assert.That(GetMount("main").Stage,
                Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(GetMount("main").PreparationProgress,
                Is.Zero);
            Assert.That(_registry.Count, Is.Zero);
            Assert.That(_cycle.CurrentActionPhase, Is.EqualTo(1));
        }

        [Test]
        public void AlreadyReadyWeaponRejectsFurtherPreparation()
        {
            WeaponMountState mount = GetMount("main");

            Assert.That(mount.TryBeginPreparation(), Is.True);
            Assert.That(mount.TryAdvanceActionPhase(), Is.True);
            Assert.That(mount.TryAdvanceActionPhase(), Is.True);
            Assert.That(mount.TryAdvanceActionPhase(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);

            TurnPhaseResolver resolver = CreateResolver(
                null,
                (Order(_first), 1));

            PhaseResolutionResult result = resolver.ResolvePhase(1);

            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));
            Assert.That(result.OrderEntries.Single()
                    .WeaponPreparationFailureReason,
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.MountUnavailable));

            Assert.That(mount.IsReadyToFire, Is.True);
            Assert.That(mount.RecordedShotCount, Is.Zero);
        }

        private TurnPhaseResolver CreateResolver(
            IPersistentWorldPhaseProcessor processor,
            params (PrepareWeaponMountOrder Order, int Phase)[] scheduled)
        {
            var draft = new TurnPlanDraft(
                _cycle.TurnNumber,
                _cycle.ActionPhaseCount,
                _cycle.ActiveBrigades);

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

            Assert.That(_cycle.TryConfirmPlanning().IsSuccess, Is.True);

            return new TurnPhaseResolver(
                _cycle,
                plan,
                _registry,
                brigadeId => null,
                _bastion,
                persistentWorldProcessor: processor);
        }

        private PrepareWeaponMountOrder Order(
            Brigade brigade,
            string mountKey = "main")
        {
            return new PrepareWeaponMountOrder(
                Guid.NewGuid(),
                brigade.Id,
                _armed.Id,
                mountKey);
        }

        private WeaponMountState GetMount(string mountKey)
        {
            Assert.That(
                _armed.TryGetWeaponMount(mountKey, out var mount),
                Is.True);

            return mount;
        }

        private TurnBrigadeParticipant[] Participants()
        {
            return new[]
            {
                new TurnBrigadeParticipant(_first.Id, _first.Number),
                new TurnBrigadeParticipant(_second.Id, _second.Number)
            };
        }

        private static WeaponMountFeatureDefinition Mount(string key)
        {
            return new WeaponMountFeatureDefinition(
                mountKey: key,
                weaponTypeId: "weapon.test-" + key,
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 5,
                preparationPhases: 2,
                aimingPhases: 1,
                reloadPhases: 2,
                cooldownPhases: 1,
                energyPerShot: 0);
        }

        private sealed class FailingProcessor
            : IPersistentWorldPhaseProcessor
        {
            public PersistentWorldPhaseResult PreparePhase(
                PersistentWorldPhaseContext context)
            {
                throw new InvalidOperationException(
                    "Test preparation failure.");
            }
        }
    }
}