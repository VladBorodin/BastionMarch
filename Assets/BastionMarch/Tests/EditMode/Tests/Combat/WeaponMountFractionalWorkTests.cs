using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponMountFractionalWorkTests
    {
        [Test]
        public void PartialPreparationWorkAccumulatesAcrossPhases()
        {
            var mount = CreateMount();

            Assert.That(mount.TryApplyPreparationPhase(0.5m), Is.True);

            Assert.That(mount.PreparationProgress, Is.Zero);
            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.5m));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Preparing));

            Assert.That(mount.TryApplyPreparationPhase(0.5m), Is.True);

            Assert.That(mount.PreparationProgress, Is.EqualTo(1));
            Assert.That(mount.PreparationWorkFraction, Is.Zero);

            mount.TryApplyPreparationPhase(0.5m);
            mount.TryApplyPreparationPhase(0.5m);

            Assert.That(mount.PreparationProgress, Is.EqualTo(2));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Aiming));
        }

        [Test]
        public void PartialAimingWorkDoesNotPrematurelyEnableFiring()
        {
            var mount = CreateMount(preparation: 0);

            Assert.That(mount.TryApplyPreparationPhase(0.4m), Is.True);

            Assert.That(mount.AimingProgress, Is.Zero);
            Assert.That(mount.AimingWorkFraction, Is.EqualTo(0.4m));
            Assert.That(mount.IsReadyToFire, Is.False);

            Assert.That(mount.TryApplyPreparationPhase(0.6m), Is.True);

            Assert.That(mount.AimingProgress, Is.EqualTo(1));
            Assert.That(mount.AimingWorkFraction, Is.Zero);
            Assert.That(mount.IsReadyToFire, Is.True);
        }

        [Test]
        public void HighEfficiencyCanAcceleratePreparation()
        {
            var mount = CreateMount(preparation: 5);

            for (int i = 0; i < 4; i++)
                Assert.That(mount.TryApplyPreparationPhase(1.25m), Is.True);

            Assert.That(mount.PreparationProgress, Is.EqualTo(5));
            Assert.That(mount.PreparationWorkFraction, Is.Zero);
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Aiming));
        }

        [Test]
        public void PreparationSurplusDoesNotAdvanceAimingInSamePhase()
        {
            var mount = CreateMount(preparation: 1);

            Assert.That(mount.TryApplyPreparationPhase(1.25m), Is.True);

            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(mount.PreparationWorkFraction, Is.Zero);
            Assert.That(mount.AimingProgress, Is.Zero);
            Assert.That(mount.AimingWorkFraction, Is.Zero);
            Assert.That(mount.IsReadyToFire, Is.False);
        }

        [Test]
        public void CancellingPreparationDiscardsFractionalProgress()
        {
            var mount = CreateMount(preparation: 1);

            mount.TryApplyPreparationPhase(0.5m);

            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.5m));
            Assert.That(mount.TryCancelPreparation(), Is.True);
            Assert.That(mount.PreparationWorkFraction, Is.Zero);

            mount.TryApplyPreparationPhase(1m);
            mount.TryApplyPreparationPhase(0.5m);

            Assert.That(mount.AimingWorkFraction, Is.EqualTo(0.5m));
            Assert.That(mount.TryCancelPreparation(), Is.True);

            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(mount.PreparationProgress, Is.Zero);
            Assert.That(mount.AimingProgress, Is.Zero);
            Assert.That(mount.PreparationWorkFraction, Is.Zero);
            Assert.That(mount.AimingWorkFraction, Is.Zero);
        }

        [Test]
        public void UnderstaffedReloadRequiresAdditionalPhases()
        {
            var mount = FiredMount();

            Assert.That(mount.TryApplyReloadPhase(0.5m), Is.True);

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.CompletedReloadWorkPhases, Is.Zero);
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.5m));

            Assert.That(mount.TryApplyReloadPhase(0.5m), Is.True);

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(mount.CompletedReloadWorkPhases, Is.EqualTo(1));
            Assert.That(mount.ReloadWorkFraction, Is.Zero);

            mount.TryApplyReloadPhase(0.5m);
            mount.TryApplyReloadPhase(0.5m);

            Assert.That(mount.RemainingReloadPhases, Is.Zero);
            Assert.That(mount.CompletedReloadWorkPhases, Is.EqualTo(2));
            Assert.That(mount.ReloadWorkFraction, Is.Zero);
            Assert.That(mount.IsReloading, Is.False);
        }

        [Test]
        public void FractionalReloadDoesNotSlowPassiveCooldown()
        {
            var mount = FiredMount();

            Assert.That(mount.TryApplyReloadPhase(0.25m), Is.True);
            Assert.That(mount.TryAdvancePassiveCooldownPhase(), Is.True);

            Assert.That(mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.25m));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Recovering));

            for (int i = 0; i < 7; i++)
                Assert.That(mount.TryApplyReloadPhase(0.25m), Is.True);

            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
        }

        [Test]
        public void FractionalReloadWorkPreventsChangingSupplyMode()
        {
            var mount = FiredMount();

            var manual = WeaponReloadSupplyAssessor.Assess(mount.Definition, false, true);
            var mechanized = WeaponReloadSupplyAssessor.Assess(mount.Definition, true, false);

            Assert.That(mount.TrySelectReloadSupply(manual), Is.True);
            Assert.That(mount.TryApplyReloadPhase(0.5m), Is.True);

            Assert.That(mount.CompletedReloadWorkPhases, Is.Zero);
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.5m));

            Assert.That(mount.TrySelectReloadSupply(mechanized), Is.False);
            Assert.That(mount.TrySelectReloadSupply(manual), Is.True);

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(7));
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.5m));
            Assert.That(mount.SelectedReloadSupplyMode, Is.EqualTo(WeaponReloadSupplyMode.Manual));
        }

        [Test]
        public void NextShotStartsNewReloadWithoutPreviousFraction()
        {
            var mount = FiredMount();

            mount.TryApplyReloadPhase(1.25m);
            mount.TryApplyReloadPhase(1.25m);
            mount.TryAdvancePassiveCooldownPhase();

            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(mount.ReloadWorkFraction, Is.Zero);

            MakeReady(mount);

            Assert.That(mount.TryRecordShot(), Is.True);

            Assert.That(mount.RecordedShotCount, Is.EqualTo(2));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.CompletedReloadWorkPhases, Is.Zero);
            Assert.That(mount.ReloadWorkFraction, Is.Zero);
        }

        [Test]
        public void InvalidWorkUnitsAreRejectedWithoutMutation()
        {
            var mount = CreateMount();

            Assert.Throws<ArgumentOutOfRangeException>(
                () => mount.TryApplyPreparationPhase(0m));

            Assert.Throws<ArgumentOutOfRangeException>(
                () => mount.TryApplyPreparationPhase(-0.5m));

            Assert.Throws<ArgumentOutOfRangeException>(
                () => mount.TryApplyPreparationPhase(1.26m));

            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(mount.PreparationProgress, Is.Zero);
            Assert.That(mount.PreparationWorkFraction, Is.Zero);

            MakeReady(mount);
            mount.TryRecordShot();

            Assert.Throws<ArgumentOutOfRangeException>(
                () => mount.TryApplyReloadPhase(0m));

            Assert.Throws<ArgumentOutOfRangeException>(
                () => mount.TryApplyReloadPhase(1.26m));

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.ReloadWorkFraction, Is.Zero);
        }

        private static WeaponMountState CreateMount(
            int preparation = 2,
            int aiming = 1,
            int reload = 2,
            int cooldown = 1)
        {
            var definition = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.fractional-work-test",
                deliveryMode: WeaponDeliveryMode.DirectProjectile,
                requiredGunners: 5,
                preparationPhases: preparation,
                aimingPhases: aiming,
                reloadPhases: reload,
                cooldownPhases: cooldown,
                energyPerShot: 0,
                magazine: new WeaponMagazineDefinition(
                    "caliber.test", "single-round", 1, 1),
                canReloadManually: true,
                manualReloadPhases: 7);

            return new WeaponMountState(definition);
        }

        private static WeaponMountState FiredMount()
        {
            var mount = CreateMount();

            MakeReady(mount);

            Assert.That(mount.TryRecordShot(), Is.True);

            return mount;
        }

        private static void MakeReady(WeaponMountState mount)
        {
            Assert.That(mount.TryBeginPreparation(), Is.True);

            while (mount.Stage == WeaponMountStage.Preparing ||
                   mount.Stage == WeaponMountStage.Aiming)
            {
                Assert.That(mount.TryAdvanceActionPhase(), Is.True);
            }

            Assert.That(mount.IsReadyToFire, Is.True);
        }
    }
}