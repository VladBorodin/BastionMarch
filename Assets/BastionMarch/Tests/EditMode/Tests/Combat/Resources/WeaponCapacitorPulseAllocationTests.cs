using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class WeaponCapacitorPulseAllocationTests
    {
        [Test]
        public void ExplicitSharedModeStoresAccumulatorKey()
        {
            var weapon = Weapon(WeaponEnergySupplyMode.SharedAccumulator, "bank");
            Assert.That(weapon.EnergySupplyMode, Is.EqualTo(WeaponEnergySupplyMode.SharedAccumulator));
            Assert.That(weapon.EnergyAccumulatorKey, Is.EqualTo("bank"));
        }

        [Test]
        public void SharedModeRequiresAccumulatorKey()
        {
            Assert.Throws<ArgumentException>(() => Weapon(WeaponEnergySupplyMode.SharedAccumulator, null));
        }

        [Test]
        public void ExistingLocalAndDirectModesStayDistinct()
        {
            var local = Weapon(WeaponEnergySupplyMode.LocalAccumulator, "breech");
            var grid = Weapon(WeaponEnergySupplyMode.DirectGrid, null);
            Assert.That(local.EnergySupplyMode, Is.EqualTo(WeaponEnergySupplyMode.LocalAccumulator));
            Assert.That(grid.EnergySupplyMode, Is.EqualTo(WeaponEnergySupplyMode.DirectGrid));
        }

        [Test]
        public void OldSingleModuleAssessorDoesNotPretendToKnowSharedConnection()
        {
            var t = SetupShared();
            Assert.That(WeaponEnergyReadinessAssessor.Assess(t.Weapon1, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.SharedAccumulatorConnectionRequired));
        }

        [Test]
        public void LocalBreechCapacitorUsesOnlyInstalledModuleEnergy()
        {
            var t = SetupLocal();
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1));
            AssertCommit(batch);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(400));
            Assert.That(Mount(t.Weapon1).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void LocalBreechDoesNotNeedPowerGridAfterBeingCharged()
        {
            var t = SetupLocal();
            t.Weapon1.SetPowerMode(ModulePowerMode.Offline);
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1));
            AssertCommit(batch);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(400));
        }

        [Test]
        public void LocalBreechMustNotReceiveASeparateSharedLink()
        {
            var t = SetupLocal();
            var external = new WeaponCapacitorLink(Guid.NewGuid(), "breech", t.Weapon1.Id, "main");
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1, external)),
                WeaponCapacitorAllocationFailureReason.LocalWeaponMustNotUseLink);
        }

        [Test]
        public void SharedCapacitorRoomSuppliesOneConnectedWeapon()
        {
            var t = SetupShared();
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1));
            AssertCommit(batch);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(400));
            Assert.That(Mount(t.Weapon1).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void TwoConnectedWeaponsShareEnoughStoredCharge()
        {
            var t = SetupShared(stored: 800, secondWeapon: true);
            var batch = Prepare(t.Bastion,
                Pulse(t.Weapon1, t.Link1), Pulse(t.Weapon2, t.Link2));
            AssertCommit(batch);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(200));
        }

        [Test]
        public void TwoWeaponsCannotSpendLastChargeTwice()
        {
            var t = SetupShared(stored: 500, secondWeapon: true);
            var batch = Prepare(t.Bastion,
                Pulse(t.Weapon1, t.Link1), Pulse(t.Weapon2, t.Link2));
            AssertRejected(batch, WeaponCapacitorAllocationFailureReason.InsufficientEnergy);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(500));
        }

        [Test]
        public void ReversingRequestOrderDoesNotChangeAllocationOutcome()
        {
            var t = SetupShared(stored: 500, secondWeapon: true);
            var a = Pulse(t.Weapon1, t.Link1);
            var b = Pulse(t.Weapon2, t.Link2);
            AssertRejected(Prepare(t.Bastion, a, b),
                WeaponCapacitorAllocationFailureReason.InsufficientEnergy);
            AssertRejected(Prepare(t.Bastion, b, a),
                WeaponCapacitorAllocationFailureReason.InsufficientEnergy);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(500));
        }

        [Test]
        public void SharedCapacitorCanDischargeWhileGeneratorIsUnavailable()
        {
            var t = SetupShared();
            t.Bank.SetPowerMode(ModulePowerMode.Offline);
            t.Weapon1.SetPowerMode(ModulePowerMode.Offline);
            AssertCommit(Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1)));
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(400));
        }

        [Test]
        public void BrokenConnectionRejectsSharedDischarge()
        {
            var t = SetupShared();
            Assert.That(t.Link1.TrySetConnected(false), Is.True);
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1)),
                WeaponCapacitorAllocationFailureReason.SharedConnectionBroken);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(700));
        }

        [Test]
        public void RestoredConnectionCanSupplyAgain()
        {
            var t = SetupShared();
            t.Link1.TrySetConnected(false);
            Assert.That(t.Link1.TrySetConnected(true), Is.True);
            AssertCommit(Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1)));
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(400));
        }

        [Test]
        public void SharedRequestWithoutLinkIsRejected()
        {
            var t = SetupShared();
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1)),
                WeaponCapacitorAllocationFailureReason.SharedConnectionMissing);
        }

        [Test]
        public void LinkCannotBeReusedForAnotherWeapon()
        {
            var t = SetupShared(secondWeapon: true);
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon2, t.Link1)),
                WeaponCapacitorAllocationFailureReason.SharedConnectionMismatch);
        }

        [Test]
        public void WrongAccumulatorKeyDoesNotConnectToBank()
        {
            var t = SetupShared();
            var wrong = new WeaponCapacitorLink(t.Bank.Id, "wrong", t.Weapon1.Id, "main");
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1, wrong)),
                WeaponCapacitorAllocationFailureReason.SharedConnectionMismatch);
        }

        [Test]
        public void ExternalBastionCapacitorCannotSupplyWeapon()
        {
            var t = SetupShared();
            var foreignSource = new WeaponCapacitorLink(Guid.NewGuid(), "bank", t.Weapon1.Id, "main");
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1, foreignSource)),
                WeaponCapacitorAllocationFailureReason.SourceModuleMissing);
        }

        [Test]
        public void SharedLinkCannotPointBackToItsOwnModule()
        {
            var t = SetupShared();
            Assert.Throws<ArgumentException>(() => new WeaponCapacitorLink(
                t.Weapon1.Id, "bank", t.Weapon1.Id, "main"));
        }

        [Test]
        public void DestroyedBankCannotSupplyStoredCharge()
        {
            var t = SetupShared();
            t.Bank.ApplyDamage(1_000_000);
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1)),
                WeaponCapacitorAllocationFailureReason.SourceModuleUnavailable);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(700));
        }

        [Test]
        public void SourceRemovedAfterPrepareRejectsBeforeAnyDischarge()
        {
            var t = SetupShared();
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1));
            Assert.That(batch.IsApproved, Is.True);
            Assert.That(t.Bastion.TryRemoveModule(t.Bank.Id, out _), Is.True);
            AssertCommitRejected(batch, WeaponCapacitorAllocationFailureReason.StateChanged);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(700));
        }

        [Test]
        public void LinkDisconnectAfterPrepareRejectsBeforeDischarge()
        {
            var t = SetupShared();
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1));
            t.Link1.TrySetConnected(false);
            AssertCommitRejected(batch, WeaponCapacitorAllocationFailureReason.StateChanged);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(700));
        }

        [Test]
        public void EnergyChangedAfterPrepareRejectsInsteadOfDoubleSpending()
        {
            var t = SetupShared();
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1));
            Assert.That(t.Energy.TryDischarge(1), Is.True);
            AssertCommitRejected(batch, WeaponCapacitorAllocationFailureReason.StateChanged);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(699));
        }

        [Test]
        public void PulseDischargeLimitIsCheckedEvenWithEnoughEnergy()
        {
            var t = SetupShared(stored: 700, maxDischarge: 200);
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1)),
                WeaponCapacitorAllocationFailureReason.DischargeLimitExceeded);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(700));
        }

        [TestCase(false, 299L, false)]
        [TestCase(false, 300L, true)]
        [TestCase(true, 299L, false)]
        [TestCase(true, 300L, true)]
        public void PulseDischargeBoundaryRemainsStrictForBothModes(bool shared, long limit, bool approved)
        {
            var t = shared ? SetupShared(maxDischarge: limit) : SetupLocal(maxDischarge: limit);
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1));
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(700));
            if (approved)
                AssertCommit(batch);
            else
                AssertRejected(batch, WeaponCapacitorAllocationFailureReason.DischargeLimitExceeded);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(approved ? 400 : 700));
        }

        [Test]
        public void WeaponMustBeReadyBeforeEnergyCanBeSpent()
        {
            var t = SetupShared(prepareWeapon: false);
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1)),
                WeaponCapacitorAllocationFailureReason.WeaponNotReady);
        }

        [Test]
        public void DuplicateWeaponInSameBatchIsNotAllowed()
        {
            var t = SetupShared();
            AssertRejected(Prepare(t.Bastion,
                Pulse(t.Weapon1, t.Link1), Pulse(t.Weapon1, t.Link1)),
                WeaponCapacitorAllocationFailureReason.DuplicateWeapon);
        }

        [Test]
        public void DuplicateRequestIdentityIsRejected()
        {
            var t = SetupShared(secondWeapon: true);
            Guid id = Guid.NewGuid();
            var a = new WeaponCapacitorPulseRequest(id, t.Weapon1.Id, "main", t.Link1);
            var b = new WeaponCapacitorPulseRequest(id, t.Weapon2.Id, "main", t.Link2);
            AssertRejected(Prepare(t.Bastion, a, b),
                WeaponCapacitorAllocationFailureReason.DuplicateRequest);
        }

        [Test]
        public void CommittedEnergyAllocationCannotBeReplayed()
        {
            var t = SetupShared();
            var batch = Prepare(t.Bastion, Pulse(t.Weapon1, t.Link1));
            AssertCommit(batch);
            AssertCommitRejected(batch, WeaponCapacitorAllocationFailureReason.AlreadyCommitted);
            Assert.That(t.Energy.StoredEnergyUnits, Is.EqualTo(400));
        }

        [Test]
        public void DirectGridModeCannotConsumeCapacitorWithThisAllocator()
        {
            var t = SetupLocal(WeaponEnergySupplyMode.DirectGrid);
            AssertRejected(Prepare(t.Bastion, Pulse(t.Weapon1)),
                WeaponCapacitorAllocationFailureReason.UnsupportedEnergyMode);
        }

        [Test]
        public void EmptyAndNullInputsAreRejectedSafely()
        {
            var t = SetupShared();
            AssertRejected(Prepare(t.Bastion), WeaponCapacitorAllocationFailureReason.EmptyBatch);
            Assert.Throws<ArgumentNullException>(() =>
                WeaponCapacitorPulseAllocation.Prepare(null, new WeaponCapacitorPulseRequest[0]));
            Assert.Throws<ArgumentNullException>(() =>
                WeaponCapacitorPulseAllocation.Prepare(t.Bastion, null));
            Assert.Throws<ArgumentException>(() =>
                new WeaponCapacitorPulseRequest(Guid.Empty, t.Weapon1.Id, "main"));
            Assert.Throws<ArgumentException>(() =>
                new WeaponCapacitorLink(Guid.Empty, "bank", t.Weapon1.Id, "main"));
        }

        private sealed class SetupData
        {
            public Bastion Bastion;
            public ModuleInstance Bank;
            public ModuleInstance Weapon1;
            public ModuleInstance Weapon2;
            public EnergyAccumulatorState Energy;
            public WeaponCapacitorLink Link1;
            public WeaponCapacitorLink Link2;
        }

        private static SetupData SetupShared(
            long stored = 700, long maxDischarge = 1000,
            bool secondWeapon = false, bool prepareWeapon = true)
        {
            var bastion = new Bastion("shared-capacitor-tests", 6, 1);
            var cap = new EnergyAccumulatorFeatureDefinition(
                "bank", 10000, 10000, maxDischarge);
            var bank = bastion.TryInstallModule(
                Module("module.shared-bank", cap), new GridPosition(0, 0));
            var gun1 = bastion.TryInstallModule(
                Module("module.shared-gun", Weapon(WeaponEnergySupplyMode.SharedAccumulator, "bank")),
                new GridPosition(1, 0));
            Assert.That(bank.IsSuccess && gun1.IsSuccess, Is.True);
            var result = new SetupData
            {
                Bastion = bastion, Bank = bank.Module, Weapon1 = gun1.Module,
                Link1 = new WeaponCapacitorLink(bank.Module.Id, "bank", gun1.Module.Id, "main")
            };
            Assert.That(bank.Module.TryGetEnergyAccumulator("bank", out var energy), Is.True);
            result.Energy = energy;
            if (stored > 0)
                Assert.That(energy.TryChargeForPhase(1, 1, stored), Is.True);
            if (prepareWeapon)
                MakeReady(gun1.Module);

            if (secondWeapon)
            {
                var gun2 = bastion.TryInstallModule(
                    Module("module.shared-gun", Weapon(WeaponEnergySupplyMode.SharedAccumulator, "bank")),
                    new GridPosition(2, 0));
                Assert.That(gun2.IsSuccess, Is.True);
                result.Weapon2 = gun2.Module;
                result.Link2 = new WeaponCapacitorLink(bank.Module.Id, "bank", gun2.Module.Id, "main");
                if (prepareWeapon)
                    MakeReady(gun2.Module);
            }
            return result;
        }

        private static SetupData SetupLocal(
            WeaponEnergySupplyMode mode = WeaponEnergySupplyMode.LocalAccumulator, long maxDischarge = 1000)
        {
            var bastion = new Bastion("breech-capacitor-tests", 3, 1);
            var capacitor = new EnergyAccumulatorFeatureDefinition(
                "breech", 1000, 1000, maxDischarge);
            var gun = bastion.TryInstallModule(
                Module("module.integrated-weapon", capacitor,
                    Weapon(mode, mode == WeaponEnergySupplyMode.LocalAccumulator ? "breech" : null)),
                new GridPosition(0, 0));
            Assert.That(gun.IsSuccess, Is.True);
            Assert.That(gun.Module.TryGetEnergyAccumulator("breech", out var energy), Is.True);
            Assert.That(energy.TryChargeForPhase(1, 1, 700), Is.True);
            MakeReady(gun.Module);
            return new SetupData { Bastion = bastion, Weapon1 = gun.Module, Energy = energy };
        }

        private static WeaponMountFeatureDefinition Weapon(
            WeaponEnergySupplyMode mode, string key)
        {
            return new WeaponMountFeatureDefinition(
                mountKey: "main", weaponTypeId: "weapon.energy-test",
                deliveryMode: WeaponDeliveryMode.InstantBeam,
                requiredGunners: 0, preparationPhases: 0, aimingPhases: 0,
                reloadPhases: 0, cooldownPhases: 0,
                energyPerShot: 300, energySupplyMode: mode,
                energyAccumulatorKey: key);
        }

        private static ModuleDefinition Module(
            string id, params IModuleFeatureDefinition[] features)
        {
            ModuleDefinition baseDefinition = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            return new ModuleDefinition(
                id: id, nameLocalizationKey: id,
                category: baseDefinition.Category, type: baseDefinition.Type,
                size: baseDefinition.Size, massKg: baseDefinition.MassKg,
                cost: baseDefinition.Cost, maxDurability: baseDefinition.MaxDurability,
                damagedDurabilityThreshold: baseDefinition.DamagedDurabilityThreshold,
                criticalDurabilityThreshold: baseDefinition.CriticalDurabilityThreshold,
                idlePowerConsumption: baseDefinition.IdlePowerConsumption,
                activePowerConsumption: baseDefinition.ActivePowerConsumption,
                heatGeneration: baseDefinition.HeatGeneration,
                crewRequirement: baseDefinition.CrewRequirement,
                features: features);
        }

        private static WeaponMountState Mount(ModuleInstance module)
        {
            Assert.That(module.TryGetWeaponMount("main", out var mount), Is.True);
            return mount;
        }

        private static void MakeReady(ModuleInstance module)
        {
            var mount = Mount(module);
            Assert.That(mount.TryBeginPreparation(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);
        }

        private static WeaponCapacitorPulseRequest Pulse(
            ModuleInstance weapon, WeaponCapacitorLink link = null) =>
            new WeaponCapacitorPulseRequest(Guid.NewGuid(), weapon.Id, "main", link);

        private static WeaponCapacitorPulseAllocation Prepare(
            Bastion bastion, params WeaponCapacitorPulseRequest[] requests) =>
            WeaponCapacitorPulseAllocation.Prepare(bastion, requests);

        private static void AssertCommit(WeaponCapacitorPulseAllocation allocation)
        {
            Assert.That(allocation.IsApproved, Is.True);
            Assert.That(allocation.TryCommit(out var failure), Is.True);
            Assert.That(failure, Is.EqualTo(WeaponCapacitorAllocationFailureReason.None));
            Assert.That(allocation.IsCommitted, Is.True);
        }

        private static void AssertRejected(
            WeaponCapacitorPulseAllocation allocation,
            WeaponCapacitorAllocationFailureReason expected)
        {
            Assert.That(allocation.IsApproved, Is.False);
            Assert.That(allocation.FailureReason, Is.EqualTo(expected));
            AssertCommitRejected(allocation, expected);
        }

        private static void AssertCommitRejected(
            WeaponCapacitorPulseAllocation allocation,
            WeaponCapacitorAllocationFailureReason expected)
        {
            Assert.That(allocation.TryCommit(out var reason), Is.False);
            Assert.That(reason, Is.EqualTo(expected));
        }
    }
}
