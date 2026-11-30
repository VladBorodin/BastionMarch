using System;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class AmmoStorageStateTests
    {
        [Test]
        public void BeltBoxContainsTwoThousandRoundsButOccupiesOnePackageSlot()
        {
            var store = CreateStorage();
            AmmoPackageDefinition box = BeltBox();

            Assert.That(box.RoundsPerPackage, Is.EqualTo(2000));
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
            Assert.That(store.UsedVolumeUnits, Is.EqualTo(8));
            Assert.That(store.FreeVolumeUnits, Is.EqualTo(112));
        }

        [Test]
        public void MixedPackagesConsumeTheirActualFullPackageVolume()
        {
            var store = CreateStorage();
            AmmoPackageDefinition heavy = HeavyShell();
            AmmoPackageDefinition box = BeltBox();

            Assert.That(store.TryStoreFullPackages(heavy, 4), Is.True); // 4 * 25 = 100
            Assert.That(store.TryStoreFullPackages(box, 2), Is.True);   // 2 * 8 = 16
            Assert.That(store.UsedVolumeUnits, Is.EqualTo(116));
            Assert.That(store.StoredPackageIds, Is.EquivalentTo(new[] { heavy.Id, box.Id }));

            Assert.That(store.TryStoreFullPackages(box, 1), Is.False);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(2));
            Assert.That(store.GetFullPackageCount(heavy.Id), Is.EqualTo(4));
            Assert.That(store.FreeVolumeUnits, Is.EqualTo(4));
        }

        [Test]
        public void HeavyShellsOccupyMoreSpaceThanMediumShells()
        {
            AmmoPackageDefinition heavy = HeavyShell();
            AmmoPackageDefinition medium = MediumShell();

            Assert.That(heavy.PackageVolumeUnits, Is.EqualTo(25));
            Assert.That(medium.PackageVolumeUnits, Is.EqualTo(5));

            var store = CreateStorage();

            Assert.That(store.TryStoreFullPackages(heavy, 4), Is.True);
            Assert.That(store.TryStoreFullPackages(medium, 4), Is.True);

            Assert.That(store.UsedVolumeUnits, Is.EqualTo(120));

            // Склад заполнен, ещё один снаряд не помещается.
            Assert.That(store.TryStoreFullPackages(medium, 1), Is.False);
        }

        [Test]
        public void WithdrawalNeverAllowsDoubleSpending()
        {
            var store = CreateStorage();
            AmmoPackageDefinition box = BeltBox();

            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            Assert.That(store.TryWithdrawFullPackages(box.Id, 2), Is.False);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
            Assert.That(store.UsedVolumeUnits, Is.EqualTo(8));

            Assert.That(store.TryWithdrawFullPackages(box.Id, 1), Is.True);
            Assert.That(store.TryWithdrawFullPackages(box.Id, 1), Is.False);
            Assert.That(store.GetFullPackageCount(box.Id), Is.Zero);
            Assert.That(store.UsedVolumeUnits, Is.Zero);
        }

        [Test]
        public void SeparateModuleInstancesDoNotShareInventory()
        {
            ModuleDefinition definition = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.StandardAmmoStorage);
            var first = new ModuleInstance(definition, new GridPosition(0, 0));
            var second = new ModuleInstance(definition, new GridPosition(2, 0));

            Assert.That(first.AmmoStorage, Is.Not.Null);
            Assert.That(second.AmmoStorage, Is.Not.Null);
            Assert.That(first.AmmoStorage, Is.Not.SameAs(second.AmmoStorage));

            AmmoPackageDefinition box = BeltBox();
            Assert.That(first.AmmoStorage.TryStoreFullPackages(box, 2), Is.True);
            Assert.That(first.AmmoStorage.GetFullPackageCount(box.Id), Is.EqualTo(2));
            Assert.That(second.AmmoStorage.GetFullPackageCount(box.Id), Is.Zero);
            Assert.That(second.AmmoStorage.UsedVolumeUnits, Is.Zero);
        }

        [Test]
        public void OrdinaryModuleHasNoAmmoInventory()
        {
            ModuleDefinition definition = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var module = new ModuleInstance(definition, new GridPosition(0, 0));

            Assert.That(module.AmmoStorage, Is.Null);
        }

        [Test]
        public void InvalidCountsAndUnknownPackagesCannotChangeStorage()
        {
            var store = CreateStorage();
            AmmoPackageDefinition box = BeltBox();

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                store.TryStoreFullPackages(box, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                store.TryStoreFullPackages(box, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                store.TryWithdrawFullPackages(box.Id, -2));
            Assert.Throws<ArgumentNullException>(() =>
                store.TryStoreFullPackages(null, 1));
            Assert.Throws<ArgumentException>(() =>
                store.GetFullPackageCount(" "));

            Assert.That(store.TryWithdrawFullPackages("missing", 1), Is.False);
            Assert.That(store.UsedVolumeUnits, Is.Zero);
        }

        [Test]
        public void ConflictingPackageIdentityIsRejectedEvenAfterWithdrawal()
        {
            var store = CreateStorage();
            AmmoPackageDefinition box = BeltBox();
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            Assert.That(store.TryWithdrawFullPackages(box.Id, 1), Is.True);

            // Same stable id, different object: cannot silently change its volume.
            AmmoPackageDefinition conflict = BeltBox();
            Assert.Throws<ArgumentException>(() =>
                store.TryStoreFullPackages(conflict, 1));
            Assert.That(store.UsedVolumeUnits, Is.Zero);
        }

        [Test]
        public void ExactCapacityIsAllowedButOneMorePackageIsNot()
        {
            var store = CreateStorage();
            AmmoPackageDefinition box = BeltBox();

            Assert.That(store.TryStoreFullPackages(box, 15), Is.True); // 15 * 8 = 120
            Assert.That(store.FreeVolumeUnits, Is.Zero);
            Assert.That(store.TryStoreFullPackages(box, 1), Is.False);
            Assert.That(store.TryWithdrawFullPackages(box.Id, 1), Is.True);
            Assert.That(store.FreeVolumeUnits, Is.EqualTo(8));
        }

        [Test]
        public void HugeCountDoesNotOverflowOrMutateStorage()
        {
            var store = CreateStorage();
            AmmoPackageDefinition box = BeltBox();

            Assert.That(store.TryStoreFullPackages(box, int.MaxValue), Is.False);
            Assert.That(store.GetFullPackageCount(box.Id), Is.Zero);
            Assert.That(store.UsedVolumeUnits, Is.Zero);
        }

        private static AmmoStorageState CreateStorage()
        {
            ModuleDefinition definition = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.StandardAmmoStorage);
            return new ModuleInstance(definition, new GridPosition(0, 0)).AmmoStorage;
        }

        internal static AmmoPackageDefinition BeltBox()
        {
            var ammunition = new AmmunitionDefinition(
                "ammo.machinegun", "caliber.machinegun", 0.003m, 12, 1);
            return new AmmoPackageDefinition(
                "package.machinegun-2000", ammunition, 2000, 8,
                fullPackageMassGrams: 28000, fullPackageCost: 2200,
                feedFormatId: "belt-box");
        }

        internal static AmmoPackageDefinition HeavyShell()
        {
            var ammunition = new AmmunitionDefinition(
                "ammo.heavy", "caliber.heavy", 25m, 500000, 900);
            return new AmmoPackageDefinition(
                "package.heavy-single", ammunition, 1, 25,
                fullPackageMassGrams: 500000, fullPackageCost: 900,
                feedFormatId: "single-round");
        }

        internal static AmmoPackageDefinition MediumShell()
        {
            var ammunition = new AmmunitionDefinition(
                "ammo.medium", "caliber.medium", 5m, 30000, 80);
            return new AmmoPackageDefinition(
                "package.medium-single", ammunition, 1, 5,
                fullPackageMassGrams: 30000, fullPackageCost: 80,
                feedFormatId: "single-round");
        }
    }
}
