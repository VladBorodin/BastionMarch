using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class WeaponReloadRuntimeModeTests
    {
        [Test]
        public void ManualSelectionChangesRealRemainingReloadPhases()
        {
            var mount = FiredMount();
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.True);
            Assert.That(mount.SelectedReloadSupplyMode,
                Is.EqualTo(WeaponReloadSupplyMode.Manual));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(7));
            Assert.That(mount.CompletedReloadWorkPhases, Is.Zero);
        }

        [Test]
        public void ManualReloadAdvancesOneStepForEachExplicitCrewPhase()
        {
            var mount = FiredMount();
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.True);
            for (int i = 1; i < 7; i++)
            {
                Assert.That(mount.TryApplyReloadPhase(), Is.True);
                Assert.That(mount.RemainingReloadPhases, Is.EqualTo(7 - i));
                Assert.That(mount.CompletedReloadWorkPhases, Is.EqualTo(i));
                Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Recovering));
            }
            Assert.That(mount.TryApplyReloadPhase(), Is.True);
            Assert.That(mount.RemainingReloadPhases, Is.Zero);
            Assert.That(mount.SelectedReloadSupplyMode, Is.Null);
            Assert.That(mount.TryApplyReloadPhase(), Is.False);
        }

        [Test]
        public void MechanizedSelectionPreservesNormalDuration()
        {
            var mount = FiredMount();
            Assert.That(mount.TrySelectReloadSupply(Mechanized(mount)), Is.True);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.TryApplyReloadPhase(), Is.True);
            Assert.That(mount.TryApplyReloadPhase(), Is.True);
            Assert.That(mount.CompletedReloadWorkPhases, Is.EqualTo(2));
            Assert.That(mount.IsReloading, Is.False);
            Assert.That(mount.SelectedReloadSupplyMode, Is.Null);
        }

        [Test]
        public void ModeCanBeChangedBeforeWorkStartsButNotAfter()
        {
            var mount = FiredMount();
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.True);
            Assert.That(mount.TrySelectReloadSupply(Mechanized(mount)), Is.True);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.TryApplyReloadPhase(), Is.True);
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.False);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(mount.SelectedReloadSupplyMode,
                Is.EqualTo(WeaponReloadSupplyMode.Mechanized));
        }

        [Test]
        public void ReaffirmingSameModeAfterWorkIsIdempotent()
        {
            var mount = FiredMount();
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.True);
            mount.TryApplyReloadPhase();
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.True);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(6));
            Assert.That(mount.CompletedReloadWorkPhases, Is.EqualTo(1));
        }

        [Test]
        public void LegacyReloadCannotBeRetimedAfterFirstTick()
        {
            var mount = FiredMount();
            mount.TryApplyReloadPhase();
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.False);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(mount.SelectedReloadSupplyMode, Is.Null);
        }

        [Test]
        public void RejectedSupplyDecisionCannotChangeState()
        {
            var mount = FiredMount();
            var rejected = WeaponReloadSupplyAssessor.Assess(
                mount.Definition, false, false);
            Assert.That(rejected.IsAllowed, Is.False);
            Assert.That(mount.TrySelectReloadSupply(rejected), Is.False);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.SelectedReloadSupplyMode, Is.Null);
        }

        [Test]
        public void CannotSelectModeBeforeShotOrAfterReload()
        {
            var mount = new WeaponMountState(CreateWeapon());
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.False);
            MakeReady(mount);
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.False);
            mount.TryRecordShot();
            mount.TryApplyReloadPhase();
            mount.TryApplyReloadPhase();
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.False);
        }

        [Test]
        public void DecisionFromOtherWeaponCannotChangeDuration()
        {
            var mount = FiredMount();
            var otherWeapon = CreateWeapon(manualPhases: 9);
            var otherDecision = WeaponReloadSupplyAssessor.Assess(
                otherWeapon, false, true);
            Assert.That(mount.TrySelectReloadSupply(otherDecision), Is.False);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
        }

        [Test]
        public void NoManualCapabilityCannotActivateManualMode()
        {
            var mount = FiredMount(CreateWeapon(manual: false));
            var other = FiredMount();
            Assert.That(mount.TrySelectReloadSupply(Manual(other)), Is.False);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
        }

        [Test]
        public void EnergyOnlyMountCannotReceiveAmmoReloadMode()
        {
            var mount = FiredMount(CreateWeapon(withMagazine: false, manual: false));
            var source = FiredMount();
            Assert.That(mount.TrySelectReloadSupply(Manual(source)), Is.False);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
        }

        [Test]
        public void CooldownAndReloadRemainIndependent()
        {
            var mount = FiredMount();
            mount.TrySelectReloadSupply(Manual(mount));
            Assert.That(mount.TryAdvancePassiveCooldownPhase(), Is.True);
            Assert.That(mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(7));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Recovering));
            for (int i = 0; i < 7; i++)
                mount.TryApplyReloadPhase();
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
        }

        [Test]
        public void SecondShotResetsManualSelectionAndWorkCount()
        {
            var mount = FiredMount();
            mount.TrySelectReloadSupply(Manual(mount));
            for (int i = 0; i < 7; i++)
                mount.TryApplyReloadPhase();
            Assert.That(mount.TryAdvancePassiveCooldownPhase(), Is.True);
            MakeReady(mount);
            Assert.That(mount.TryRecordShot(), Is.True);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.CompletedReloadWorkPhases, Is.Zero);
            Assert.That(mount.SelectedReloadSupplyMode, Is.Null);
        }

        [Test]
        public void CrewOrderActuallyAdvancesSelectedManualDurationAcrossTurnBoundary()
        {
            var source = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var weapon = CreateWeapon();
            var definition = new ModuleDefinition(
                "module.manual-reload-runtime", "module.manual-reload-runtime",
                source.Category, source.Type, source.Size, source.MassKg,
                source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold,
                source.IdlePowerConsumption, source.ActivePowerConsumption,
                source.HeatGeneration,
                new CrewRequirement(new[]
                {
                    new ModuleWorkRequirement(WorkType.Mechanical, 2, 3, 12)
                }),
                new IModuleFeatureDefinition[] { weapon });
            var bastion = new Bastion("manual-runtime", 2, 1);
            var placed = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placed.IsSuccess, Is.True);
            var brigade = new Brigade(1, BrigadeType.Gunner, 6, 6, experience: 50);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, placed.Module.Id)
                .IsSuccess, Is.True);

            WeaponMountState mount;
            Assert.That(placed.Module.TryGetWeaponMount("main", out mount), Is.True);
            MakeReady(mount);
            Assert.That(mount.TryRecordShot(), Is.True);
            Assert.That(mount.TrySelectReloadSupply(Manual(mount)), Is.True);

            var session = new BastionTurnSession(
                bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.TryPlanWeaponReload(brigade.Id, placed.Module.Id, "main", 1)
                .IsSuccess, Is.True);
            Assert.That(session.TryPlanWeaponReload(brigade.Id, placed.Module.Id, "main", 2)
                .IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(5));
            Assert.That(mount.CompletedReloadWorkPhases, Is.EqualTo(2));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.TryPlanWeaponReload(brigade.Id, placed.Module.Id, "main", 1)
                .IsSuccess, Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(4));
            Assert.That(mount.SelectedReloadSupplyMode,
                Is.EqualTo(WeaponReloadSupplyMode.Manual));
        }

        [Test]
        public void NullAssessmentThrowsWithoutMutation()
        {
            var mount = FiredMount();
            Assert.Throws<ArgumentNullException>(() => mount.TrySelectReloadSupply(null));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
        }

        private static WeaponReloadSupplyAssessment Manual(WeaponMountState mount) =>
            WeaponReloadSupplyAssessor.Assess(mount.Definition, false, true);

        private static WeaponReloadSupplyAssessment Mechanized(WeaponMountState mount) =>
            WeaponReloadSupplyAssessor.Assess(mount.Definition, true, false);

        private static WeaponMountState FiredMount(WeaponMountFeatureDefinition weapon = null)
        {
            var mount = new WeaponMountState(weapon ?? CreateWeapon());
            MakeReady(mount);
            Assert.That(mount.TryRecordShot(), Is.True);
            return mount;
        }

        private static void MakeReady(WeaponMountState mount)
        {
            Assert.That(mount.TryBeginPreparation(), Is.True);
            while (mount.Stage == WeaponMountStage.Preparing ||
                   mount.Stage == WeaponMountStage.Aiming)
                Assert.That(mount.TryAdvanceActionPhase(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);
        }

        private static WeaponMountFeatureDefinition CreateWeapon(
            bool manual = true, int manualPhases = 7, bool withMagazine = true)
        {
            return new WeaponMountFeatureDefinition(
                mountKey: "main", weaponTypeId: "weapon.manual-runtime",
                deliveryMode: WeaponDeliveryMode.DirectProjectile,
                requiredGunners: 2, preparationPhases: 0, aimingPhases: 0,
                reloadPhases: 2, cooldownPhases: 1, energyPerShot: withMagazine ? 0 : 100,
                magazine: withMagazine
                    ? new WeaponMagazineDefinition("caliber.medium", "single-round", 1, 1)
                    : null,
                canReloadManually: manual,
                manualReloadPhases: manual ? manualPhases : 0);
        }
    }
}
