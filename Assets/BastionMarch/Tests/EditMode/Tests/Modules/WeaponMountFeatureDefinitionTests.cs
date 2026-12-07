using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Modules
{
    [TestFixture]
    public sealed class WeaponMountFeatureDefinitionTests
    {
        [Test]
        public void BallisticMountStoresParameters()
        {
            WeaponMountFeatureDefinition mount = CreateMount();

            Assert.That(mount.MountKey, Is.EqualTo("main"));
            Assert.That(mount.WeaponTypeId, Is.EqualTo("weapon.200mm"));
            Assert.That(mount.DeliveryMode,
                Is.EqualTo(WeaponDeliveryMode.BallisticProjectile));
            Assert.That(mount.RequiredGunners, Is.EqualTo(5));
            Assert.That(mount.PreparationPhases, Is.EqualTo(2));
            Assert.That(mount.AimingPhases, Is.EqualTo(1));
            Assert.That(mount.ReloadPhases, Is.EqualTo(3));
            Assert.That(mount.CooldownPhases, Is.Zero);
            Assert.That(mount.EnergyPerShot, Is.Zero);
            Assert.That(mount.DeliveryProfile, Is.Null);
            Assert.That(mount.ImpactProfile, Is.Null);
            Assert.That(mount.AccuracyProfile, Is.Null);
        }

        [TestCase(0)]
        [TestCase(15)]
        [TestCase(180)]
        public void AccuracyProfileStoresValidBaseDeviation(int degrees)
        {
            var profile = new WeaponAccuracyProfile(degrees);
            Assert.That(profile.BaseDeviationDegrees, Is.EqualTo(degrees));
        }

        [TestCase(-1)]
        [TestCase(181)]
        public void AccuracyProfileRejectsInvalidBaseDeviation(int degrees)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponAccuracyProfile(degrees));
        }

        [Test]
        public void BeamMountSupportsAutomatedOperation()
        {
            var mount = new WeaponMountFeatureDefinition(
                mountKey: "beam",
                weaponTypeId: "weapon.heavy-laser",
                deliveryMode: WeaponDeliveryMode.InstantBeam,
                requiredGunners: 0,
                preparationPhases: 2,
                aimingPhases: 1,
                reloadPhases: 0,
                cooldownPhases: 2,
                energyPerShot: 100);

            Assert.That(mount.RequiredGunners, Is.Zero);
            Assert.That(mount.ReloadPhases, Is.Zero);
            Assert.That(mount.EnergyPerShot, Is.EqualTo(100));
            Assert.That(mount.CooldownPhases, Is.EqualTo(2));
        }

        [TestCase(WeaponDeliveryMode.DirectProjectile)]
        [TestCase(WeaponDeliveryMode.BallisticProjectile)]
        [TestCase(WeaponDeliveryMode.GuidedProjectile)]
        public void ProjectileDeliveryProfileUsesDistancePerPhase(WeaponDeliveryMode mode)
        {
            var profile = new WeaponDeliveryProfile(mode, 1000m, 250m);
            Assert.That(profile.Mode, Is.EqualTo(mode));
            Assert.That(profile.MaximumRange, Is.EqualTo(1000m));
            Assert.That(profile.TravelDistancePerPhase, Is.EqualTo(250m));
            Assert.That(profile.IsInstantaneous, Is.False);
        }

        [Test]
        public void BeamDeliveryProfileHasRangeWithoutTravelDistance()
        {
            var profile = new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 1000m);
            Assert.That(profile.MaximumRange, Is.EqualTo(1000m));
            Assert.That(profile.TravelDistancePerPhase, Is.Null);
            Assert.That(profile.IsInstantaneous, Is.True);
        }

        [Test]
        public void ImpactProfilesKeepIndependentGameEffectComponents()
        {
            var shell = new WeaponImpactProfile(12, 24, 0);
            Assert.That(shell.KineticUnits, Is.EqualTo(12));
            Assert.That(shell.ExplosiveUnits, Is.EqualTo(24));
            Assert.That(shell.ThermalUnits, Is.Zero);
            var beam = new WeaponImpactProfile(0, 0, 18);
            Assert.That(beam.KineticUnits, Is.Zero);
            Assert.That(beam.ExplosiveUnits, Is.Zero);
            Assert.That(beam.ThermalUnits, Is.EqualTo(18));
        }

        [Test]
        public void InvalidImpactProfilesAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponImpactProfile(-1, 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponImpactProfile(1, -1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponImpactProfile(1, 1, -1));
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(0, 0, 0));
        }

        [Test]
        public void InvalidDeliveryProfileIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDeliveryProfile((WeaponDeliveryMode)999, 100m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 0m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, -1m));
            Assert.Throws<ArgumentException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 100m, 10m));
            Assert.Throws<ArgumentException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 100m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 100m, 0m));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 100m, -1m));
        }

        [Test]
        public void MountRequiresMatchingDeliveryMode()
        {
            var profile = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 1000m, 250m);
            Assert.Throws<ArgumentException>(() => new WeaponMountFeatureDefinition("main", "test.weapon",
                WeaponDeliveryMode.InstantBeam, 0, 0, 0, 0, 0, 0, deliveryProfile: profile));
            var mount = new WeaponMountFeatureDefinition("main", "test.weapon",
                WeaponDeliveryMode.BallisticProjectile, 0, 0, 0, 0, 0, 0, deliveryProfile: profile);
            Assert.That(mount.DeliveryProfile, Is.SameAs(profile));
        }

        [Test]
        public void InvalidConfigurationIsRejected()
        {
            Assert.Throws<ArgumentException>(() => CreateMount(mountKey: ""));

            Assert.Throws<ArgumentException>(() => CreateMount(weaponTypeId: ""));

            Assert.Throws<ArgumentOutOfRangeException>(() => CreateMount(requiredGunners: -1));

            Assert.Throws<ArgumentOutOfRangeException>(() => CreateMount(preparationPhases: -1));

            Assert.Throws<ArgumentOutOfRangeException>(() => CreateMount(aimingPhases: -1));

            Assert.Throws<ArgumentOutOfRangeException>(() => CreateMount(reloadPhases: -1));

            Assert.Throws<ArgumentOutOfRangeException>(() => CreateMount(cooldownPhases: -1));

            Assert.Throws<ArgumentOutOfRangeException>(() => CreateMount(energyPerShot: -1));

            Assert.Throws<ArgumentOutOfRangeException>(() => CreateMount(deliveryMode: (WeaponDeliveryMode)999));
        }

        [Test]
        public void ModuleDefinitionExposesWeaponMount()
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            WeaponMountFeatureDefinition mount = CreateMount();

            var armedDefinition = new ModuleDefinition(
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
                features: new IModuleFeatureDefinition[] { mount });

            bool found = armedDefinition.TryGetFeature(
                out WeaponMountFeatureDefinition retrieved);

            Assert.That(found, Is.True);
            Assert.That(retrieved, Is.SameAs(mount));
        }

        private static WeaponMountFeatureDefinition CreateMount(
            string mountKey = "main",
            string weaponTypeId = "weapon.200mm",
            WeaponDeliveryMode deliveryMode =
                WeaponDeliveryMode.BallisticProjectile,
            int requiredGunners = 5,
            int preparationPhases = 2,
            int aimingPhases = 1,
            int reloadPhases = 3,
            int cooldownPhases = 0,
            int energyPerShot = 0)
        {
            return new WeaponMountFeatureDefinition(
                mountKey,
                weaponTypeId,
                deliveryMode,
                requiredGunners,
                preparationPhases,
                aimingPhases,
                reloadPhases,
                cooldownPhases,
                energyPerShot);
        }
    }
}
