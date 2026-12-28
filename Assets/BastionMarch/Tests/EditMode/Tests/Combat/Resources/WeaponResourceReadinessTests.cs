using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class WeaponResourceReadinessTests
    {
        [Test]
        public void WeaponMustBePreparedFirst()
        {
            var mount = MagazineGun();
            Assert.That(mount.Magazine.TryInstallFullPackage(
                WeaponMagazineStateTests.BeltBox()), Is.True);

            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponNotReady));
        }

        [Test]
        public void IndependentAmmunitionCheckReportsSupplyBeforePreparationWithoutChangingState()
        {
            var mount = MagazineGun();
            Assert.That(WeaponResourceReadinessAssessor.AssessAmmunition(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.MagazineNotLoaded));
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponNotReady));
            Assert.That(mount.Magazine.TryInstallFullPackage(WeaponMagazineStateTests.BeltBox()), Is.True);
            Assert.That(WeaponResourceReadinessAssessor.AssessAmmunition(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(mount.Magazine.TryConsumeRounds(1950), Is.True);
            Assert.That(WeaponResourceReadinessAssessor.AssessAmmunition(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientRounds));
            Assert.That(WeaponResourceReadinessAssessor.AssessAmmunition(mount, 50),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.Throws<ArgumentNullException>(() => WeaponResourceReadinessAssessor.AssessAmmunition(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => WeaponResourceReadinessAssessor.AssessAmmunition(mount, 0));
            Assert.That(mount.Magazine.RemainingRounds, Is.EqualTo(50));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(mount.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void UnconfiguredWeaponDoesNotPretendToHaveResources()
        {
            var mount = new WeaponMountState(
                WeaponMagazineStateTests.CreateGunDefinition("main", null));
            MakeReady(mount);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.ResourceProfileNotConfigured));
        }

        [Test]
        public void MagazineRequiresAmmoAndSupportsShorterBurst()
        {
            var mount = MagazineGun();
            MakeReady(mount);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.MagazineNotLoaded));

            Assert.That(mount.Magazine.TryInstallFullPackage(
                WeaponMagazineStateTests.BeltBox()), Is.True);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));

            Assert.That(mount.Magazine.TryConsumeRounds(1950), Is.True);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientRounds));
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount,
                requestedRounds: 50),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
        }

        [Test]
        public void EnergyOnlyWeaponNeedsAnAccumulator()
        {
            var mount = Laser(3000);
            MakeReady(mount);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.EnergySourceMissing));
        }

        [Test]
        public void LaserChecksDischargeLimitSeparatelyFromStoredCharge()
        {
            var mount = Laser(3000);
            MakeReady(mount);

            EnergyAccumulatorState lowPulse = Energy(
                stored: 6000, maxDischarge: 2000);
            Assert.That(WeaponResourceReadinessAssessor.Assess(
                    mount, lowPulse),
                Is.EqualTo(WeaponResourceReadinessFailureReason.DischargeLimitExceeded));

            EnergyAccumulatorState lowCharge = Energy(
                stored: 2000, maxDischarge: 5000);
            Assert.That(WeaponResourceReadinessAssessor.Assess(
                    mount, lowCharge),
                Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientEnergy));

            EnergyAccumulatorState ready = Energy(
                stored: 6000, maxDischarge: 5000);
            Assert.That(WeaponResourceReadinessAssessor.Assess(
                    mount, ready),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
        }

        [Test]
        public void CombinedWeaponRequiresBothAmmoAndPulseEnergy()
        {
            var mount = new WeaponMountState(
                WeaponMagazineStateTests.CreateGunDefinition(
                    "plasma", WeaponMagazineStateTests.MachineGunMagazine(),
                    energyPerShot: 300));
            MakeReady(mount);

            var source = Energy(stored: 500, maxDischarge: 500);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount, source),
                Is.EqualTo(WeaponResourceReadinessFailureReason.MagazineNotLoaded));

            Assert.That(mount.Magazine.TryInstallFullPackage(
                WeaponMagazineStateTests.BeltBox()), Is.True);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount),
                Is.EqualTo(WeaponResourceReadinessFailureReason.EnergySourceMissing));
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount, source),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));

            Assert.That(source.TryDischarge(300), Is.True);
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount, source),
                Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientEnergy));
        }

        [Test]
        public void AssessmentNeverConsumesRoundsChargeOrShot()
        {
            var mount = new WeaponMountState(
                WeaponMagazineStateTests.CreateGunDefinition(
                    "plasma", WeaponMagazineStateTests.MachineGunMagazine(),
                    energyPerShot: 300));
            MakeReady(mount);
            Assert.That(mount.Magazine.TryInstallFullPackage(
                WeaponMagazineStateTests.BeltBox()), Is.True);
            var source = Energy(stored: 500, maxDischarge: 500);

            Assert.That(WeaponResourceReadinessAssessor.Assess(mount, source),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(WeaponResourceReadinessAssessor.Assess(mount, source),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            Assert.That(mount.Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(source.StoredEnergyUnits, Is.EqualTo(500));
            Assert.That(mount.RecordedShotCount, Is.Zero);
        }

        [Test]
        public void InvalidOverridesAndEnergyOnlyRoundsAreRejected()
        {
            var mount = Laser(300);
            MakeReady(mount);
            var source = Energy(stored: 500, maxDischarge: 500);

            Assert.Throws<ArgumentNullException>(() =>
                WeaponResourceReadinessAssessor.Assess(null));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WeaponResourceReadinessAssessor.Assess(
                    mount, source, requestedRounds: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WeaponResourceReadinessAssessor.Assess(
                    mount, source, requestedRounds: -1));

            Assert.That(WeaponResourceReadinessAssessor.Assess(
                    mount, source, requestedRounds: 1),
                Is.EqualTo(WeaponResourceReadinessFailureReason.MagazineNotConfigured));
            Assert.That(source.StoredEnergyUnits, Is.EqualTo(500));
        }

        private static WeaponMountState MagazineGun()
        {
            return new WeaponMountState(
                WeaponMagazineStateTests.CreateGunDefinition(
                    "main", WeaponMagazineStateTests.MachineGunMagazine()));
        }

        private static WeaponMountState Laser(int energyPerShot)
        {
            return new WeaponMountState(
                WeaponMagazineStateTests.CreateGunDefinition(
                    "beam", null, energyPerShot));
        }

        private static EnergyAccumulatorState Energy(
            long stored,
            long maxDischarge)
        {
            return new EnergyAccumulatorState(
                new EnergyAccumulatorFeatureDefinition(
                    "pulse", 10000, 1000, maxDischarge),
                initialStoredEnergyUnits: stored);
        }

        private static void MakeReady(WeaponMountState mount)
        {
            Assert.That(mount.TryBeginPreparation(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);
        }
    }
}
