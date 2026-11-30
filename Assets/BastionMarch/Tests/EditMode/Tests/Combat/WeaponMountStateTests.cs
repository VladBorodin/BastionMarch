using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponMountStateTests
    {
        [Test]
        public void NewMountStartsIdleAndCannotFire()
        {
            var state = new WeaponMountState(CreateDefinition());

            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(state.IsReadyToFire, Is.False);
            Assert.That(state.TryRecordShot(), Is.False);
            Assert.That(state.TryAdvanceActionPhase(), Is.False);
            Assert.That(state.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void PreparationAndAimingAdvanceByPhase()
        {
            var state = new WeaponMountState(CreateDefinition());

            Assert.That(state.TryBeginPreparation(), Is.True);
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Preparing));

            Assert.That(state.TryAdvanceActionPhase(), Is.True);
            Assert.That(state.PreparationProgress, Is.EqualTo(1));
            Assert.That(state.TryRecordShot(), Is.False);

            state.TryAdvanceActionPhase();

            Assert.That(state.PreparationProgress, Is.EqualTo(2));
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Aiming));

            state.TryAdvanceActionPhase();

            Assert.That(state.AimingProgress, Is.EqualTo(1));
            Assert.That(state.IsReadyToFire, Is.True);
            Assert.That(state.TryAdvanceActionPhase(), Is.False);
        }

        [Test]
        public void ReloadAndCooldownProgressInParallel()
        {
            var state = new WeaponMountState(CreateDefinition());
            MakeReady(state);

            Assert.That(state.TryRecordShot(), Is.True);
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(state.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(state.RemainingCooldownPhases, Is.EqualTo(2));

            Assert.That(state.TryApplyReloadPhase(), Is.True);
            Assert.That(state.TryAdvancePassiveCooldownPhase(), Is.True);

            Assert.That(state.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(state.RemainingCooldownPhases, Is.EqualTo(1));

            Assert.That(state.TryApplyReloadPhase(), Is.True);
            Assert.That(state.TryAdvancePassiveCooldownPhase(), Is.True);

            Assert.That(state.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(state.RemainingCooldownPhases, Is.Zero);
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Recovering));

            Assert.That(state.TryApplyReloadPhase(), Is.True);

            Assert.That(state.RemainingReloadPhases, Is.Zero);
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(state.TryApplyReloadPhase(), Is.False);
        }

        [Test]
        public void ZeroDurationStagesAreSkipped()
        {
            var state = new WeaponMountState(CreateDefinition(
                preparation: 0,
                aiming: 0,
                reload: 0,
                cooldown: 0));

            Assert.That(state.TryBeginPreparation(), Is.True);
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(state.TryAdvanceActionPhase(), Is.False);

            Assert.That(state.TryRecordShot(), Is.True);
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(state.RecordedShotCount, Is.EqualTo(1));
        }

        [Test]
        public void CancellationResetsPreparation()
        {
            var state = new WeaponMountState(CreateDefinition());

            state.TryBeginPreparation();
            state.TryAdvanceActionPhase();

            Assert.That(state.TryCancelPreparation(), Is.True);
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(state.PreparationProgress, Is.Zero);
            Assert.That(state.AimingProgress, Is.Zero);

            Assert.That(state.TryBeginPreparation(), Is.True);
            Assert.That(state.PreparationProgress, Is.Zero);
        }

        [Test]
        public void RecoveringMountCannotPrepareOrFire()
        {
            var state = new WeaponMountState(CreateDefinition());
            MakeReady(state);

            state.TryRecordShot();

            Assert.That(state.TryBeginPreparation(), Is.False);
            Assert.That(state.TryRecordShot(), Is.False);
            Assert.That(state.TryCancelPreparation(), Is.False);
            Assert.That(state.RecordedShotCount, Is.EqualTo(1));
        }

        [Test]
        public void ModuleInstancesHaveIndependentWeaponStates()
        {
            ModuleDefinition definition =
                CreateArmedModule(CreateDefinition());

            var first = new ModuleInstance(
                definition, new GridPosition(0, 0));

            var second = new ModuleInstance(
                definition, new GridPosition(1, 0));

            Assert.That(first.TryGetWeaponMount("main", out var a), Is.True);
            Assert.That(second.TryGetWeaponMount("main", out var b), Is.True);

            Assert.That(a, Is.Not.SameAs(b));
            Assert.That(a.Definition, Is.SameAs(b.Definition));

            a.TryBeginPreparation();
            a.TryAdvanceActionPhase();

            Assert.That(a.PreparationProgress, Is.EqualTo(1));
            Assert.That(b.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(b.PreparationProgress, Is.Zero);
        }

        [Test]
        public void ModuleSupportsDistinctMountsAndRejectsDuplicateKeys()
        {
            WeaponMountFeatureDefinition main = CreateDefinition("main");
            WeaponMountFeatureDefinition secondary = CreateDefinition("secondary");

            ModuleDefinition valid =
                CreateArmedModule(main, secondary);

            var instance = new ModuleInstance(
                valid, new GridPosition(0, 0));

            Assert.That(instance.WeaponMounts.Count, Is.EqualTo(2));
            Assert.That(instance.TryGetWeaponMount("main", out var a), Is.True);
            Assert.That(instance.TryGetWeaponMount("secondary", out var b), Is.True);
            Assert.That(a, Is.Not.SameAs(b));
            Assert.That(instance.TryGetWeaponMount("missing", out _), Is.False);

            ModuleDefinition invalid =
                CreateArmedModule(main, CreateDefinition("main"));

            Assert.Throws<ArgumentException>(() =>
                new ModuleInstance(invalid, new GridPosition(0, 0)));
        }

        private static void MakeReady(WeaponMountState state)
        {
            Assert.That(state.TryBeginPreparation(), Is.True);

            while (state.Stage == WeaponMountStage.Preparing ||
                   state.Stage == WeaponMountStage.Aiming)
            {
                Assert.That(state.TryAdvanceActionPhase(), Is.True);
            }

            Assert.That(state.IsReadyToFire, Is.True);
        }

        private static WeaponMountFeatureDefinition CreateDefinition(
            string mountKey = "main",
            int preparation = 2,
            int aiming = 1,
            int reload = 3,
            int cooldown = 2)
        {
            return new WeaponMountFeatureDefinition(
                mountKey: mountKey,
                weaponTypeId: "weapon.test",
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 5,
                preparationPhases: preparation,
                aimingPhases: aiming,
                reloadPhases: reload,
                cooldownPhases: cooldown,
                energyPerShot: 0);
        }

        private static ModuleDefinition CreateArmedModule(
            params WeaponMountFeatureDefinition[] mounts)
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            return new ModuleDefinition(
                id: "module.test-armed",
                nameLocalizationKey: "module.test-armed",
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
        }

        [Test]
        public void GenericActionPhaseCannotReloadRecoveringMount()
        {
            var state = new WeaponMountState(CreateDefinition());
            MakeReady(state);

            Assert.That(state.TryRecordShot(), Is.True);

            Assert.That(state.TryAdvanceActionPhase(), Is.False);

            Assert.That(state.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(state.RemainingCooldownPhases, Is.EqualTo(2));
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Recovering));
        }

        [Test]
        public void ReloadCanFinishBeforeCooldown()
        {
            var state = new WeaponMountState(CreateDefinition(
                reload: 1,
                cooldown: 3));

            Assert.That(state.TryApplyReloadPhase(), Is.False);

            MakeReady(state);
            Assert.That(state.TryRecordShot(), Is.True);

            Assert.That(state.TryApplyReloadPhase(), Is.True);

            Assert.That(state.RemainingReloadPhases, Is.Zero);
            Assert.That(state.RemainingCooldownPhases, Is.EqualTo(3));
            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Recovering));

            Assert.That(state.TryApplyReloadPhase(), Is.False);

            for (int i = 0; i < 3; i++)
            {
                Assert.That(
                    state.TryAdvancePassiveCooldownPhase(),
                    Is.True);
            }

            Assert.That(state.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(state.TryBeginPreparation(), Is.True);
        }
    }
}