using System;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class WeaponMagazineStateTests
    {
        [Test]
        public void BeltBoxRepresentsOneLoadedMagazine()
        {
            var magazine = new WeaponMagazineState(MachineGunMagazine());
            AmmoPackageDefinition box = BeltBox();

            Assert.That(box.RoundsPerPackage, Is.EqualTo(2000));
            Assert.That(magazine.TryInstallFullPackage(box), Is.True);
            Assert.That(magazine.InstalledPackage, Is.SameAs(box));
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(magazine.IsLoaded, Is.True);
            Assert.That(magazine.IsEmpty, Is.False);
        }

        [Test]
        public void BurstConsumesRoundsNotFullPackage()
        {
            var magazine = LoadedMagazine();
            Assert.That(magazine.TryConsumeRounds(100), Is.True);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(1900));
            Assert.That(magazine.TryConsumeRounds(50), Is.True);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(1850));
            Assert.That(magazine.IsLoaded, Is.True);
            Assert.That(magazine.TryRemoveEmptyPackage(), Is.False);
        }

        [Test]
        public void CannotOverdrawOrCreateRounds()
        {
            var magazine = LoadedMagazine();
            Assert.That(magazine.TryConsumeRounds(1999), Is.True);
            Assert.That(magazine.TryConsumeRounds(2), Is.False);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(1));
            Assert.That(magazine.CanSupplyRounds(1), Is.True);
            Assert.That(magazine.CanSupplyRounds(2), Is.False);
            Assert.That(magazine.TryConsumeRounds(1), Is.True);
            Assert.That(magazine.TryConsumeRounds(1), Is.False);
            Assert.That(magazine.RemainingRounds, Is.Zero);
        }

        [Test]
        public void OnlyEmptyContainersCanBeEjected()
        {
            var magazine = new WeaponMagazineState(MachineGunMagazine());
            Assert.That(magazine.TryRemoveEmptyPackage(), Is.False);
            Assert.That(magazine.TryInstallFullPackage(BeltBox()), Is.True);
            Assert.That(magazine.TryRemoveEmptyPackage(), Is.False);
            Assert.That(magazine.TryConsumeRounds(2000), Is.True);
            Assert.That(magazine.IsEmpty, Is.True);
            Assert.That(magazine.TryRemoveEmptyPackage(), Is.True);
            Assert.That(magazine.InstalledPackage, Is.Null);
            Assert.That(magazine.RemainingRounds, Is.Zero);
            Assert.That(magazine.TryRemoveEmptyPackage(), Is.False);
        }

        [Test]
        public void EmptyPackageCanBeReplaced()
        {
            var magazine = LoadedMagazine();
            Assert.That(magazine.TryConsumeRounds(2000), Is.True);
            Assert.That(magazine.TryRemoveEmptyPackage(), Is.True);
            Assert.That(magazine.TryInstallFullPackage(BeltBox()), Is.True);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void ExhaustedPackageCanBeReplacedWithoutManualEjection()
        {
            var magazine = LoadedMagazine();
            var original = magazine.InstalledPackage;
            var replacement = BeltBox();
            Assert.That(magazine.TryConsumeRounds(2000), Is.True);
            Assert.That(magazine.IsLoaded, Is.True);
            Assert.That(magazine.IsEmpty, Is.True);
            Assert.That(magazine.CanInstallFullPackage(replacement), Is.True);
            Assert.That(magazine.InstalledPackage, Is.SameAs(original));
            Assert.That(magazine.TryInstallFullPackage(replacement), Is.True);
            Assert.That(magazine.InstalledPackage, Is.SameAs(replacement));
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void IncompatibleReplacementPreservesExhaustedPackage()
        {
            var magazine = LoadedMagazine();
            var original = magazine.InstalledPackage;
            Assert.That(magazine.TryConsumeRounds(2000), Is.True);
            var incompatible = new AmmoPackageDefinition("package.drum", original.Ammunition,
                2000, 8, 28000, 2200, "drum");
            Assert.That(magazine.CanInstallFullPackage(incompatible), Is.False);
            Assert.That(magazine.TryInstallFullPackage(incompatible), Is.False);
            Assert.That(magazine.InstalledPackage, Is.SameAs(original));
            Assert.That(magazine.RemainingRounds, Is.Zero);
        }

        [Test]
        public void NoSecondPackageWhileFirstInstalled()
        {
            var magazine = LoadedMagazine();
            AmmoPackageDefinition original = magazine.InstalledPackage;
            Assert.That(magazine.TryInstallFullPackage(BeltBox()), Is.False);
            Assert.That(magazine.InstalledPackage, Is.SameAs(original));
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void WrongCaliberAndFeedFormatRejected()
        {
            var magazine = new WeaponMagazineState(MachineGunMagazine());

            var otherRound = new AmmunitionDefinition(
                "ammo.other", "caliber.other", 0.003m, 12, 1);
            var wrongCaliber = new AmmoPackageDefinition(
                "package.other", otherRound, 2000, 8, 28000, 2200,
                "belt-box");

            var correctRound = BeltBox().Ammunition;
            var wrongFeed = new AmmoPackageDefinition(
                "package.drum", correctRound, 2000, 8, 28000, 2200,
                "drum");

            Assert.That(magazine.TryInstallFullPackage(wrongCaliber), Is.False);
            Assert.That(magazine.TryInstallFullPackage(wrongFeed), Is.False);
            Assert.That(magazine.IsLoaded, Is.False);
            Assert.That(magazine.RemainingRounds, Is.Zero);
        }

        [Test]
        public void PackageCannotExceedMagazineCapacity()
        {
            var magazine = new WeaponMagazineState(
                new WeaponMagazineDefinition(
                    "caliber.machinegun", "belt-box", 1000, 100));

            Assert.That(magazine.TryInstallFullPackage(BeltBox()), Is.False);
            Assert.That(magazine.RemainingRounds, Is.Zero);
        }

        [Test]
        public void InvalidMagazineDefinitionRejected()
        {
            Assert.Throws<ArgumentException>(() =>
                new WeaponMagazineDefinition(" ", "belt-box", 2000, 100));
            Assert.Throws<ArgumentException>(() =>
                new WeaponMagazineDefinition("caliber.machinegun", " ", 2000, 100));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new WeaponMagazineDefinition("caliber.machinegun", "belt-box", 0, 100));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new WeaponMagazineDefinition("caliber.machinegun", "belt-box", 2000, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new WeaponMagazineDefinition("caliber.machinegun", "belt-box", 2000, 2001));
            Assert.Throws<ArgumentNullException>(() =>
                new WeaponMagazineState(null));
        }

        [Test]
        public void InvalidRoundRequestsRejected()
        {
            var magazine = new WeaponMagazineState(MachineGunMagazine());
            Assert.Throws<ArgumentNullException>(() =>
                magazine.TryInstallFullPackage(null));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                magazine.CanSupplyRounds(0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                magazine.TryConsumeRounds(-1));
            Assert.That(magazine.CanSupplyRounds(1), Is.False);
        }

        [Test]
        public void DistinctMountStatesDoNotShareMagazine()
        {
            WeaponMountFeatureDefinition definition =
                CreateGunDefinition("main", MachineGunMagazine());
            var first = new WeaponMountState(definition);
            var second = new WeaponMountState(definition);

            Assert.That(first.Magazine, Is.Not.SameAs(second.Magazine));
            Assert.That(first.Magazine.TryInstallFullPackage(BeltBox()), Is.True);
            Assert.That(first.Magazine.TryConsumeRounds(500), Is.True);
            Assert.That(second.Magazine.IsLoaded, Is.False);
            Assert.That(second.Magazine.RemainingRounds, Is.Zero);
        }

        [Test]
        public void ModuleInstancesDoNotShareMagazine()
        {
            ModuleDefinition source = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            WeaponMountFeatureDefinition gun =
                CreateGunDefinition("main", MachineGunMagazine());

            var definition = new ModuleDefinition(
                id: "module.test-magazine",
                nameLocalizationKey: "module.test-magazine",
                category: source.Category,
                type: source.Type,
                size: source.Size,
                massKg: source.MassKg,
                cost: source.Cost,
                maxDurability: source.MaxDurability,
                damagedDurabilityThreshold: source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold: source.CriticalDurabilityThreshold,
                idlePowerConsumption: source.IdlePowerConsumption,
                activePowerConsumption: source.ActivePowerConsumption,
                heatGeneration: source.HeatGeneration,
                crewRequirement: source.CrewRequirement,
                features: new IModuleFeatureDefinition[] { gun });

            var first = new ModuleInstance(definition, new GridPosition(0, 0));
            var second = new ModuleInstance(definition, new GridPosition(1, 0));

            Assert.That(first.TryGetWeaponMount("main", out var a), Is.True);
            Assert.That(second.TryGetWeaponMount("main", out var b), Is.True);
            Assert.That(a.Magazine, Is.Not.SameAs(b.Magazine));
            Assert.That(a.Magazine.TryInstallFullPackage(BeltBox()), Is.True);
            Assert.That(b.Magazine.IsLoaded, Is.False);
        }

        [Test]
        public void EnergyOnlyMountDoesNotCreateMagazine()
        {
            WeaponMountFeatureDefinition laser = CreateGunDefinition(
                "beam", null, energyPerShot: 100);
            var mount = new WeaponMountState(laser);
            Assert.That(laser.Magazine, Is.Null);
            Assert.That(mount.Magazine, Is.Null);
        }

        [Test]
        public void ShotRecordingDoesNotConsumeMagazineByItself()
        {
            var mount = new WeaponMountState(
                CreateGunDefinition("main", MachineGunMagazine()));
            Assert.That(mount.Magazine.TryInstallFullPackage(BeltBox()), Is.True);
            Assert.That(mount.TryBeginPreparation(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);
            Assert.That(mount.TryRecordShot(), Is.True);
            Assert.That(mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(mount.Magazine.RemainingRounds, Is.EqualTo(2000));
        }

        internal static WeaponMagazineDefinition MachineGunMagazine()
        {
            return new WeaponMagazineDefinition(
                "caliber.machinegun", "belt-box", 2000, 100);
        }

        internal static AmmoPackageDefinition BeltBox()
        {
            var ammunition = new AmmunitionDefinition(
                "ammo.machinegun", "caliber.machinegun", 0.003m, 12, 1);
            return new AmmoPackageDefinition(
                "package.machinegun-2000", ammunition, 2000, 8,
                fullPackageMassGrams: 28000,
                fullPackageCost: 2200,
                feedFormatId: "belt-box");
        }

        internal static WeaponMountFeatureDefinition CreateGunDefinition(
            string mountKey,
            WeaponMagazineDefinition magazine,
            int energyPerShot = 0)
        {
            return new WeaponMountFeatureDefinition(
                mountKey: mountKey,
                weaponTypeId: "weapon.resource-test",
                deliveryMode: energyPerShot > 0 && magazine == null
                    ? WeaponDeliveryMode.InstantBeam
                    : WeaponDeliveryMode.DirectProjectile,
                requiredGunners: 0,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: 1,
                cooldownPhases: 1,
                energyPerShot: energyPerShot,
                magazine: magazine);
        }

        private static WeaponMagazineState LoadedMagazine()
        {
            var magazine = new WeaponMagazineState(MachineGunMagazine());
            Assert.That(magazine.TryInstallFullPackage(BeltBox()), Is.True);
            return magazine;
        }
    }
}
