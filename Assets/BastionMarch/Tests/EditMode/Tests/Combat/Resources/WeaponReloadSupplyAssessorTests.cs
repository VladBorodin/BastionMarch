using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class WeaponReloadSupplyAssessorTests
    {
        [Test]
        public void LegacyDefinitionKeepsManualFallbackDisabled()
        {
            WeaponMountFeatureDefinition weapon = CreateWeapon(manual: false);
            Assert.That(weapon.CanReloadManually, Is.False);
            Assert.That(weapon.ManualReloadPhases, Is.Zero);
        }

        [Test]
        public void ManualFallbackConfigurationIsStored()
        {
            WeaponMountFeatureDefinition weapon = CreateWeapon();
            Assert.That(weapon.CanReloadManually, Is.True);
            Assert.That(weapon.ReloadPhases, Is.EqualTo(2));
            Assert.That(weapon.ManualReloadPhases, Is.EqualTo(7));
        }

        [Test]
        public void ManualFallbackRequiresAmmunitionMagazine()
        {
            Assert.Throws<ArgumentException>(() => CreateWeapon(withMagazine: false));
        }

        [Test]
        public void EnabledManualFallbackRequiresPositiveDuration()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CreateWeapon(manualReloadPhases: 0));
        }

        [Test]
        public void DisabledManualFallbackMustNotSpecifyDuration()
        {
            Assert.Throws<ArgumentException>(() =>
                CreateWeapon(manual: false, manualReloadPhases: 7));
        }

        [Test]
        public void NegativeManualDurationIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CreateWeapon(manualReloadPhases: -1));
        }

        [Test]
        public void MechanizedDeliveryUsesNormalDuration()
        {
            var assessment = WeaponReloadSupplyAssessor.Assess(
                CreateWeapon(), true, false);
            Assert.That(assessment.IsAllowed, Is.True);
            Assert.That(assessment.SelectedMode, Is.EqualTo(WeaponReloadSupplyMode.Mechanized));
            Assert.That(assessment.RequiredReloadPhases, Is.EqualTo(2));
            Assert.That(assessment.FailureReason, Is.EqualTo(WeaponReloadSupplyFailureReason.None));
        }

        [Test]
        public void BrokenMechanizedDeliveryCanUseSlowerManualFallback()
        {
            var assessment = WeaponReloadSupplyAssessor.Assess(
                CreateWeapon(), false, true);
            Assert.That(assessment.IsAllowed, Is.True);
            Assert.That(assessment.SelectedMode, Is.EqualTo(WeaponReloadSupplyMode.Manual));
            Assert.That(assessment.RequiredReloadPhases, Is.EqualTo(7));
        }

        [Test]
        public void BrokenMechanizedDeliveryRejectsUnsupportedManualFallback()
        {
            var assessment = WeaponReloadSupplyAssessor.Assess(
                CreateWeapon(manual: false), false, true);
            AssertRejected(assessment, WeaponReloadSupplyFailureReason.ManualReloadNotSupported);
        }

        [Test]
        public void MissingManualDeliveryRejectsFallback()
        {
            var assessment = WeaponReloadSupplyAssessor.Assess(
                CreateWeapon(), false, false);
            AssertRejected(assessment, WeaponReloadSupplyFailureReason.ManualDeliveryUnavailable);
        }

        [Test]
        public void MechanizedDeliveryTakesPrecedenceWhenBothAreAvailable()
        {
            var assessment = WeaponReloadSupplyAssessor.Assess(
                CreateWeapon(), true, true);
            Assert.That(assessment.SelectedMode, Is.EqualTo(WeaponReloadSupplyMode.Mechanized));
            Assert.That(assessment.RequiredReloadPhases, Is.EqualTo(2));
        }

        [Test]
        public void EnergyOnlyWeaponHasNoManualAmmunitionFallback()
        {
            WeaponMountFeatureDefinition energyWeapon = CreateWeapon(
                manual: false, withMagazine: false, energyPerShot: 100);
            var assessment = WeaponReloadSupplyAssessor.Assess(
                energyWeapon, true, true);
            AssertRejected(assessment, WeaponReloadSupplyFailureReason.AmmunitionFeedNotConfigured);
        }

        [Test]
        public void AssessmentDoesNotChangeWeaponMagazineOrReloadState()
        {
            WeaponMountFeatureDefinition weapon = CreateWeapon();
            var mount = new WeaponMountState(weapon);
            Assert.That(mount.Magazine.IsLoaded, Is.False);
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));

            var assessment = WeaponReloadSupplyAssessor.Assess(weapon, false, true);

            Assert.That(assessment.IsAllowed, Is.True);
            Assert.That(mount.Magazine.IsLoaded, Is.False);
            Assert.That(mount.RemainingReloadPhases, Is.Zero);
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
        }

        [Test]
        public void SupplyDecisionCanChangeWithoutModifyingDefinition()
        {
            WeaponMountFeatureDefinition weapon = CreateWeapon();
            var normal = WeaponReloadSupplyAssessor.Assess(weapon, true, false);
            var fallback = WeaponReloadSupplyAssessor.Assess(weapon, false, true);
            Assert.That(normal.RequiredReloadPhases, Is.EqualTo(2));
            Assert.That(fallback.RequiredReloadPhases, Is.EqualTo(7));
            Assert.That(weapon.ReloadPhases, Is.EqualTo(2));
            Assert.That(weapon.ManualReloadPhases, Is.EqualTo(7));
        }

        [Test]
        public void AssessorRejectsNullDefinition()
        {
            Assert.Throws<ArgumentNullException>(() =>
                WeaponReloadSupplyAssessor.Assess(null, false, false));
        }

        private static void AssertRejected(
            WeaponReloadSupplyAssessment assessment,
            WeaponReloadSupplyFailureReason reason)
        {
            Assert.That(assessment.IsAllowed, Is.False);
            Assert.That(assessment.SelectedMode, Is.Null);
            Assert.That(assessment.RequiredReloadPhases, Is.Zero);
            Assert.That(assessment.FailureReason, Is.EqualTo(reason));
        }

        private static WeaponMountFeatureDefinition CreateWeapon(
            bool manual = true,
            int? manualReloadPhases = null,
            bool withMagazine = true,
            int energyPerShot = 0)
        {
            WeaponMagazineDefinition magazine = withMagazine
                ? new WeaponMagazineDefinition(
                    compatibilityKey: "caliber.medium",
                    feedFormatId: "single-round",
                    capacityRounds: 1,
                    defaultRoundsPerAction: 1)
                : null;

            return new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.test-medium",
                deliveryMode: WeaponDeliveryMode.DirectProjectile,
                requiredGunners: 2,
                preparationPhases: 1,
                aimingPhases: 1,
                reloadPhases: 2,
                cooldownPhases: 1,
                energyPerShot: energyPerShot,
                magazine: magazine,
                canReloadManually: manual,
                manualReloadPhases: manualReloadPhases ?? (manual ? 7 : 0));
        }
    }
}
