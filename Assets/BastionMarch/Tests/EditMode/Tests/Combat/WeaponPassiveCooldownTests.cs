using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponPassiveCooldownTests
    {
        [Test]
        public void CoolingDoesNotAutomaticallyReload()
        {
            var setup = CreateSetup(Mount("main", 3, 2));
            WeaponMountState mount = GetMount(setup.Module, "main");
            RecordShot(mount);

            var cycle = new TurnCycle(1, 2);
            TurnPhaseResolver resolver =
                CreateResolver(setup.Bastion, cycle);

            resolver.ResolvePhase(1);

            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(1));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));

            resolver.ResolvePhase(2);

            Assert.That(mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(mount.IsReadyToFire, Is.False);
        }

        [Test]
        public void CoolingWithoutReloadReturnsMountToIdle()
        {
            var setup = CreateSetup(Mount("main", 0, 2));
            WeaponMountState mount = GetMount(setup.Module, "main");
            RecordShot(mount);

            var cycle = new TurnCycle(1, 2);
            TurnPhaseResolver resolver =
                CreateResolver(setup.Bastion, cycle);

            resolver.ResolvePhase(1);

            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(mount.RemainingCooldownPhases,
                Is.EqualTo(1));

            resolver.ResolvePhase(2);

            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(mount.TryBeginPreparation(), Is.True);
        }

        [Test]
        public void CoolingContinuesAcrossTurns()
        {
            var setup = CreateSetup(Mount("main", 0, 3));
            WeaponMountState mount = GetMount(setup.Module, "main");
            RecordShot(mount);

            var cycle = new TurnCycle(1, 2);
            TurnPhaseResolver first =
                CreateResolver(setup.Bastion, cycle);

            first.ResolvePhase(1);
            first.ResolvePhase(2);

            Assert.That(cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(1));

            Assert.That(
                cycle.TryBeginNextTurn(
                    Array.Empty<TurnBrigadeParticipant>()).IsSuccess,
                Is.True);

            TurnPhaseResolver second =
                CreateResolver(setup.Bastion, cycle);

            second.ResolvePhase(1);

            Assert.That(cycle.TurnNumber, Is.EqualTo(2));
            Assert.That(mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.Idle));
        }

        [Test]
        public void DifferentMountsCoolIndependently()
        {
            var setup = CreateSetup(
                Mount("main", 0, 1),
                Mount("secondary", 0, 3));

            WeaponMountState first =
                GetMount(setup.Module, "main");

            WeaponMountState second =
                GetMount(setup.Module, "secondary");

            RecordShot(first);
            RecordShot(second);

            var cycle = new TurnCycle(1, 2);
            TurnPhaseResolver resolver =
                CreateResolver(setup.Bastion, cycle);

            resolver.ResolvePhase(1);

            Assert.That(first.Stage,
                Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(second.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(second.RemainingCooldownPhases,
                Is.EqualTo(2));

            resolver.ResolvePhase(2);

            Assert.That(first.RemainingCooldownPhases, Is.Zero);
            Assert.That(second.RemainingCooldownPhases,
                Is.EqualTo(1));
        }

        [Test]
        public void FailedPhaseDoesNotAdvanceCooldown()
        {
            var setup = CreateSetup(Mount("main", 2, 3));
            WeaponMountState mount = GetMount(setup.Module, "main");
            RecordShot(mount);

            var cycle = new TurnCycle(1, 2);
            TurnPhaseResolver resolver = CreateResolver(
                setup.Bastion,
                cycle,
                new FailingProcessor());

            Assert.Throws<InvalidOperationException>(() =>
                resolver.ResolvePhase(1));

            Assert.That(mount.RemainingCooldownPhases,
                Is.EqualTo(3));
            Assert.That(mount.RemainingReloadPhases,
                Is.EqualTo(2));
            Assert.That(cycle.CurrentActionPhase,
                Is.EqualTo(1));
        }

        [Test]
        public void ResolvingSamePhaseTwiceCannotCoolTwice()
        {
            var setup = CreateSetup(Mount("main", 0, 3));
            WeaponMountState mount = GetMount(setup.Module, "main");
            RecordShot(mount);

            var cycle = new TurnCycle(1, 2);
            TurnPhaseResolver resolver =
                CreateResolver(setup.Bastion, cycle);

            resolver.ResolvePhase(1);

            Assert.That(mount.RemainingCooldownPhases,
                Is.EqualTo(2));

            Assert.Throws<InvalidOperationException>(() =>
                resolver.ResolvePhase(1));

            Assert.That(mount.RemainingCooldownPhases,
                Is.EqualTo(2));
            Assert.That(cycle.CurrentActionPhase,
                Is.EqualTo(2));
        }

        private static WeaponMountFeatureDefinition Mount(
            string key,
            int reload,
            int cooldown)
        {
            return new WeaponMountFeatureDefinition(
                mountKey: key,
                weaponTypeId: "weapon.test-" + key,
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 0,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: reload,
                cooldownPhases: cooldown,
                energyPerShot: 0);
        }

        private static void RecordShot(WeaponMountState mount)
        {
            Assert.That(mount.TryBeginPreparation(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);
            Assert.That(mount.TryRecordShot(), Is.True);
        }

        private static WeaponMountState GetMount(
            ModuleInstance module,
            string key)
        {
            Assert.That(
                module.TryGetWeaponMount(key, out WeaponMountState mount),
                Is.True);

            return mount;
        }

        private static (Bastion Bastion, ModuleInstance Module)
            CreateSetup(params WeaponMountFeatureDefinition[] mounts)
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var definition = new ModuleDefinition(
                id: "module.cooldown-test",
                nameLocalizationKey: "module.cooldown-test",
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
                crewRequirement: source.CrewRequirement,
                features: mounts);

            var bastion = new Bastion("cooldown-test", 2, 1);

            ModulePlacementResult placement =
                bastion.TryInstallModule(
                    definition,
                    new GridPosition(0, 0));

            Assert.That(placement.IsSuccess, Is.True);

            return (bastion, placement.Module);
        }

        private static TurnPhaseResolver CreateResolver(
            Bastion bastion,
            TurnCycle cycle,
            IPersistentWorldPhaseProcessor processor = null)
        {
            var draft = new TurnPlanDraft(
                cycle.TurnNumber,
                cycle.ActionPhaseCount,
                cycle.ActiveBrigades);

            ConfirmedTurnPlan plan =
                ConfirmedTurnPlan.CreateSnapshot(draft);

            Assert.That(
                cycle.TryConfirmPlanning().IsSuccess,
                Is.True);

            return new TurnPhaseResolver(
                cycle,
                plan,
                new OrderExecutionRegistry(),
                brigadeId => null,
                bastion,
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
    }
}
