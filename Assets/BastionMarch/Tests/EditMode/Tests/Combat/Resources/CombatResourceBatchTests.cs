using System;
using System.Linq;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class CombatResourceBatchTests
    {
        [Test]
        public void SingleBoxTransfersFromStorageIntoLocalMagazine()
        {
            var store = Store();
            var box = Box();
            var magazine = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);

            var batch = Prepare(new[] { Supply(store, magazine, box) });
            Assert.That(batch.IsApproved, Is.True);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
            Assert.That(magazine.IsLoaded, Is.False);

            AssertCommit(batch);
            Assert.That(store.GetFullPackageCount(box.Id), Is.Zero);
            Assert.That(store.UsedVolumeUnits, Is.Zero);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(magazine.InstalledPackage, Is.SameAs(box));
        }

        [Test]
        public void MissingStockRejectsWithoutLoading()
        {
            var store = Store();
            var box = Box();
            var mag = Magazine();
            var batch = Prepare(new[] { Supply(store, mag, box) });
            AssertRejected(batch, CombatResourceBatchFailureReason.InsufficientPackages);
            Assert.That(mag.IsLoaded, Is.False);
        }

        [Test]
        public void IncompatibleFeedRejectsBeforeWithdrawal()
        {
            var store = Store();
            var box = Box();
            var wrongMag = new WeaponMagazineState(
                new WeaponMagazineDefinition("other-caliber", "belt-box", 2000, 100));
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            AssertRejected(Prepare(new[] { Supply(store, wrongMag, box) }),
                CombatResourceBatchFailureReason.PackageNotCompatible);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
        }

        [Test]
        public void LoadedMagazineCannotReceiveAnotherPackage()
        {
            var store = Store();
            var box = Box();
            var mag = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 2), Is.True);
            Assert.That(mag.TryInstallFullPackage(box), Is.True);
            AssertRejected(Prepare(new[] { Supply(store, mag, box) }),
                CombatResourceBatchFailureReason.PackageNotCompatible);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(2));
        }

        [Test]
        public void ExhaustedMagazineReceivesExactlyOnePackageFromStorage()
        {
            var store = Store();
            var box = Box();
            var mag = Magazine();
            Assert.That(mag.TryInstallFullPackage(Box()), Is.True);
            var original = mag.InstalledPackage;
            Assert.That(mag.TryConsumeRounds(2000), Is.True);
            Assert.That(store.TryStoreFullPackages(box, 2), Is.True);
            var batch = Prepare(new[] { Supply(store, mag, box) });
            Assert.That(batch.IsApproved, Is.True);
            Assert.That(mag.InstalledPackage, Is.SameAs(original));
            Assert.That(mag.RemainingRounds, Is.Zero);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(2));
            AssertCommit(batch);
            Assert.That(mag.InstalledPackage, Is.SameAs(box));
            Assert.That(mag.RemainingRounds, Is.EqualTo(2000));
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
            AssertRejected(Prepare(new[] { Supply(store, mag, box) }),
                CombatResourceBatchFailureReason.PackageNotCompatible);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
        }

        [Test]
        public void CompetingTransfersForLastBoxRejectEntireBatch()
        {
            var store = Store();
            var box = Box();
            var first = Magazine();
            var second = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            var batch = Prepare(new[] {
                Supply(store, first, box), Supply(store, second, box) });
            AssertRejected(batch, CombatResourceBatchFailureReason.InsufficientPackages);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
            Assert.That(first.IsLoaded || second.IsLoaded, Is.False);
        }

        [Test]
        public void TwoBoxesSupplyTwoMagazinesInOneBatch()
        {
            var store = Store();
            var box = Box();
            var first = Magazine();
            var second = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 2), Is.True);
            var batch = Prepare(new[] {
                Supply(store, first, box), Supply(store, second, box) });
            AssertCommit(batch);
            Assert.That(store.GetFullPackageCount(box.Id), Is.Zero);
            Assert.That(first.RemainingRounds, Is.EqualTo(2000));
            Assert.That(second.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void ReorderingRequestsDoesNotChangeAllocation()
        {
            var store = Store();
            var box = Box();
            var a = Magazine();
            var b = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            var first = Supply(store, a, box);
            var second = Supply(store, b, box);
            var normal = Prepare(new[] { first, second });
            var reversed = Prepare(new[] { second, first });
            AssertRejected(normal, CombatResourceBatchFailureReason.InsufficientPackages);
            AssertRejected(reversed, CombatResourceBatchFailureReason.InsufficientPackages);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
        }

        [Test]
        public void IdenticalRequestIdsAreRejected()
        {
            var store = Store();
            var box = Box();
            var id = Guid.NewGuid();
            Assert.That(store.TryStoreFullPackages(box, 2), Is.True);
            var first = new AmmoSupplyRequest(id, store, Magazine(), box);
            var second = new AmmoSupplyRequest(id, store, Magazine(), box);
            AssertRejected(Prepare(new[] { first, second }),
                CombatResourceBatchFailureReason.DuplicateRequestId);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(2));
        }

        [Test]
        public void TwoTransfersToSameMagazineAreContested()
        {
            var store = Store();
            var box = Box();
            var magazine = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 2), Is.True);
            AssertRejected(Prepare(new[] {
                Supply(store, magazine, box), Supply(store, magazine, box) }),
                CombatResourceBatchFailureReason.MagazineContested);
        }

        [Test]
        public void TransferAndSpendSameMagazineAreContested()
        {
            var store = Store();
            var box = Box();
            var magazine = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            var batch = Prepare(new[] { Supply(store, magazine, box) },
                new[] { Spend(magazine, 100) });
            AssertRejected(batch, CombatResourceBatchFailureReason.MagazineContested);
            Assert.That(magazine.IsLoaded, Is.False);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
        }

        [Test]
        public void SourceChangedAfterPrepareRejectsBeforeAllMutations()
        {
            var store = Store();
            var box = Box();
            var magazine = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 2), Is.True);
            var batch = Prepare(new[] { Supply(store, magazine, box) });
            Assert.That(batch.IsApproved, Is.True);
            Assert.That(store.TryWithdrawFullPackages(box.Id, 1), Is.True);
            AssertCommitRejected(batch, CombatResourceBatchFailureReason.StateChanged);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
            Assert.That(magazine.IsLoaded, Is.False);
        }

        [Test]
        public void MagazineChangedAfterPrepareRejectsWithoutWithdrawal()
        {
            var store = Store();
            var box = Box();
            var magazine = Magazine();
            Assert.That(store.TryStoreFullPackages(box, 1), Is.True);
            var batch = Prepare(new[] { Supply(store, magazine, box) });
            Assert.That(magazine.TryInstallFullPackage(box), Is.True);
            AssertCommitRejected(batch, CombatResourceBatchFailureReason.StateChanged);
            Assert.That(store.GetFullPackageCount(box.Id), Is.EqualTo(1));
        }

        [Test]
        public void LocalRoundsCanBeSpentWithoutCreatingAWeaponShot()
        {
            var magazine = LoadedMagazine();
            var batch = Prepare(spends: new[] { Spend(magazine, 100) });
            AssertCommit(batch);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(1900));
        }

        [Test]
        public void LaserCanSpendEnergyWithoutMagazine()
        {
            var accumulator = Accumulator(400);
            var batch = Prepare(spends: new[] { Spend(null, 0, accumulator, 300) });
            AssertCommit(batch);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(100));
        }

        [Test]
        public void PlasmaLikeActionConsumesRoundsAndEnergyTogether()
        {
            var magazine = LoadedMagazine();
            var accumulator = Accumulator(400);
            var batch = Prepare(spends: new[] { Spend(magazine, 20, accumulator, 300) });
            AssertCommit(batch);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(1980));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(100));
        }

        [Test]
        public void InsufficientRoundsNeverDischargesEnergy()
        {
            var magazine = LoadedMagazine();
            var accumulator = Accumulator(400);
            var batch = Prepare(spends: new[] { Spend(magazine, 2001, accumulator, 300) });
            AssertRejected(batch, CombatResourceBatchFailureReason.InsufficientRounds);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(400));
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void InsufficientEnergyNeverConsumesRounds()
        {
            var magazine = LoadedMagazine();
            var accumulator = Accumulator(100);
            var batch = Prepare(spends: new[] { Spend(magazine, 100, accumulator, 300) });
            AssertRejected(batch, CombatResourceBatchFailureReason.InsufficientEnergy);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(100));
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void PulseLimitRejectsEvenWithSufficientStoredEnergy()
        {
            var accumulator = Accumulator(900);
            var batch = Prepare(spends: new[] { Spend(null, 0, accumulator, 501) });
            AssertRejected(batch, CombatResourceBatchFailureReason.DischargeLimitExceeded);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(900));
        }

        [Test]
        public void TwoConsumersCannotSpendSameStoredEnergyTwice()
        {
            var accumulator = Accumulator(400);
            var batch = Prepare(spends: new[] {
                Spend(null, 0, accumulator, 300),
                Spend(null, 0, accumulator, 300) });
            AssertRejected(batch, CombatResourceBatchFailureReason.InsufficientEnergy);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(400));
        }

        [Test]
        public void TwoConsumersShareEnoughEnergyDeterministically()
        {
            var accumulator = Accumulator(800);
            var batch = Prepare(spends: new[] {
                Spend(null, 0, accumulator, 300),
                Spend(null, 0, accumulator, 400) });
            AssertCommit(batch);
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(100));
        }

        [Test]
        public void EnergyChangedAfterPrepareRejectsBeforeAmmoUse()
        {
            var magazine = LoadedMagazine();
            var accumulator = Accumulator(400);
            var batch = Prepare(spends: new[] { Spend(magazine, 100, accumulator, 200) });
            Assert.That(accumulator.TryDischarge(1), Is.True);
            AssertCommitRejected(batch, CombatResourceBatchFailureReason.StateChanged);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(399));
        }

        [Test]
        public void ConsumingSameMagazineInTwoActionsIsContested()
        {
            var magazine = LoadedMagazine();
            var batch = Prepare(spends: new[] { Spend(magazine, 100), Spend(magazine, 100) });
            AssertRejected(batch, CombatResourceBatchFailureReason.MagazineContested);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void AlreadyCommittedBatchCannotBeAppliedAgain()
        {
            var magazine = LoadedMagazine();
            var batch = Prepare(spends: new[] { Spend(magazine, 100) });
            AssertCommit(batch);
            AssertCommitRejected(batch, CombatResourceBatchFailureReason.AlreadyCommitted);
            Assert.That(magazine.RemainingRounds, Is.EqualTo(1900));
        }

        [Test]
        public void EmptyBatchIsRejectedAndInputsAreValidated()
        {
            AssertRejected(Prepare(), CombatResourceBatchFailureReason.EmptyBatch);
            Assert.Throws<ArgumentNullException>(() => CombatResourceBatch.Prepare(
                null, Array.Empty<WeaponResourceSpendRequest>()));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Spend(null, 0, Accumulator(10), -1));
            Assert.Throws<ArgumentException>(() =>
                new WeaponResourceSpendRequest(Guid.NewGuid(), null, 0, null, 0));
            Assert.Throws<ArgumentException>(() =>
                new AmmoSupplyRequest(Guid.Empty, Store(), Magazine(), Box()));
        }

        [Test]
        public void MismatchedPackageIdentityIsNotSilentlyReinterpreted()
        {
            var store = Store();
            var realBox = Box();
            var anotherBox = Box();
            var magazine = Magazine();
            Assert.That(store.TryStoreFullPackages(realBox, 1), Is.True);
            AssertRejected(Prepare(new[] { Supply(store, magazine, anotherBox) }),
                CombatResourceBatchFailureReason.PackageDefinitionMismatch);
            Assert.That(store.GetFullPackageCount(realBox.Id), Is.EqualTo(1));
        }

        private static AmmoStorageState Store() =>
            new AmmoStorageState(new AmmoStorageFeatureDefinition(120, 24));

        private static AmmoPackageDefinition Box()
        {
            var ammo = new AmmunitionDefinition(
                "ammo.belt", "caliber.belt", 0.003m, 12, 1);
            return new AmmoPackageDefinition(
                "box.belt.2000", ammo, 2000, 8, 28000, 2200, "belt-box");
        }

        private static WeaponMagazineState Magazine() =>
            new WeaponMagazineState(new WeaponMagazineDefinition(
                "caliber.belt", "belt-box", 2000, 100));

        private static WeaponMagazineState LoadedMagazine()
        {
            var mag = Magazine();
            Assert.That(mag.TryInstallFullPackage(Box()), Is.True);
            return mag;
        }

        private static EnergyAccumulatorState Accumulator(long stored) =>
            new EnergyAccumulatorState(new EnergyAccumulatorFeatureDefinition(
                "capacitor", 1000, 500, 500), stored);

        private static AmmoSupplyRequest Supply(
            AmmoStorageState store, WeaponMagazineState destination,
            AmmoPackageDefinition package) =>
                new AmmoSupplyRequest(Guid.NewGuid(), store, destination, package);

        private static WeaponResourceSpendRequest Spend(
            WeaponMagazineState magazine, int rounds,
            EnergyAccumulatorState accumulator = null, long energy = 0) =>
                new WeaponResourceSpendRequest(
                    Guid.NewGuid(), magazine, rounds, accumulator, energy);

        private static CombatResourceBatch Prepare(
            AmmoSupplyRequest[] transfers = null,
            WeaponResourceSpendRequest[] spends = null) =>
                CombatResourceBatch.Prepare(
                    transfers ?? Array.Empty<AmmoSupplyRequest>(),
                    spends ?? Array.Empty<WeaponResourceSpendRequest>());

        private static void AssertCommit(CombatResourceBatch batch)
        {
            Assert.That(batch.IsApproved, Is.True);
            Assert.That(batch.TryCommit(out var reason), Is.True);
            Assert.That(reason, Is.EqualTo(CombatResourceBatchFailureReason.None));
            Assert.That(batch.IsCommitted, Is.True);
        }

        private static void AssertRejected(
            CombatResourceBatch batch, CombatResourceBatchFailureReason reason)
        {
            Assert.That(batch.IsApproved, Is.False);
            Assert.That(batch.FailureReason, Is.EqualTo(reason));
            AssertCommitRejected(batch, reason);
        }

        private static void AssertCommitRejected(
            CombatResourceBatch batch, CombatResourceBatchFailureReason reason)
        {
            Assert.That(batch.TryCommit(out var actual), Is.False);
            Assert.That(actual, Is.EqualTo(reason));
        }
    }
}
