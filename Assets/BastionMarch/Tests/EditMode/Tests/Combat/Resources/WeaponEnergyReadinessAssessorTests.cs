using System;
using System.Collections.Generic;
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
    public sealed class WeaponEnergyReadinessAssessorTests
    {
        [Test]
        public void LegacyBallisticGunUsesNoPulseEnergy()
        {
            var gun = Gun(energyPerShot: 0);
            Assert.That(gun.EnergySupplyMode, Is.EqualTo(WeaponEnergySupplyMode.None));
            Assert.That(gun.EnergyAccumulatorKey, Is.Null);
        }

        [Test]
        public void LegacyLaserRetainsAccumulatorModeWithoutInventingABinding()
        {
            var gun = Gun(energyPerShot: 100);
            Assert.That(gun.EnergySupplyMode,
                Is.EqualTo(WeaponEnergySupplyMode.LocalAccumulator));
            Assert.That(gun.EnergyAccumulatorKey, Is.Null);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(Module(gun), "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.AccumulatorKeyNotConfigured));
        }

        [Test]
        public void ExplicitDirectGridGunStoresItsSourceMode()
        {
            var gun = Gun(energyPerShot: 20, mode: WeaponEnergySupplyMode.DirectGrid);
            Assert.That(gun.EnergySupplyMode, Is.EqualTo(WeaponEnergySupplyMode.DirectGrid));
            Assert.That(gun.EnergyPerShot, Is.EqualTo(20));
            Assert.That(gun.EnergyAccumulatorKey, Is.Null);
        }

        [Test]
        public void ExplicitCapacitorGunStoresItsLocalKey()
        {
            var gun = Gun(energyPerShot: 100,
                mode: WeaponEnergySupplyMode.LocalAccumulator, key: "pulse");
            Assert.That(gun.EnergyAccumulatorKey, Is.EqualTo("pulse"));
        }

        [Test]
        public void InvalidEnergyModeIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Gun(
                energyPerShot: 100, mode: (WeaponEnergySupplyMode)500));
        }

        [Test]
        public void ZeroEnergyCannotDemandGridOrAccumulator()
        {
            Assert.Throws<ArgumentException>(() => Gun(
                0, WeaponEnergySupplyMode.DirectGrid));
            Assert.Throws<ArgumentException>(() => Gun(
                0, WeaponEnergySupplyMode.LocalAccumulator, "pulse"));
        }

        [Test]
        public void PositivePulseCannotClaimItNeedsNoEnergy()
        {
            Assert.Throws<ArgumentException>(() => Gun(
                10, WeaponEnergySupplyMode.None));
        }

        [Test]
        public void ExplicitCapacitorModeNeedsNonemptyLocalKey()
        {
            Assert.Throws<ArgumentException>(() => Gun(
                10, WeaponEnergySupplyMode.LocalAccumulator));
            Assert.Throws<ArgumentException>(() => Gun(
                10, WeaponEnergySupplyMode.LocalAccumulator, " "));
        }

        [Test]
        public void GridAndNoneModesCannotBindAccumulatorKey()
        {
            Assert.Throws<ArgumentException>(() => Gun(
                10, WeaponEnergySupplyMode.DirectGrid, "pulse"));
            Assert.Throws<ArgumentException>(() => Gun(
                0, WeaponEnergySupplyMode.None, "pulse"));
        }

        [Test]
        public void LegacyGunCanExplicitlyNameAnAccumulatorForMigration()
        {
            var gun = Gun(energyPerShot: 20, key: "pulse");
            Assert.That(gun.EnergySupplyMode,
                Is.EqualTo(WeaponEnergySupplyMode.LocalAccumulator));
            Assert.That(gun.EnergyAccumulatorKey, Is.EqualTo("pulse"));
        }

        [Test]
        public void NullModuleIsRejected()
        {
            Assert.Throws<ArgumentNullException>(() =>
                WeaponEnergyReadinessAssessor.Assess(null, "main"));
        }

        [Test]
        public void BlankKeyAndNegativeGrantAreRejected()
        {
            var module = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid));
            Assert.Throws<ArgumentException>(() =>
                WeaponEnergyReadinessAssessor.Assess(module, " "));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WeaponEnergyReadinessAssessor.Assess(module, "main", -1));
        }

        [Test]
        public void UnknownWeaponMountIsReported()
        {
            var module = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid));
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "missing", 100),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.MountMissing));
        }

        [Test]
        public void MechanicalGunNeedsNoPulseEvenWithPowerOffline()
        {
            var module = Module(Gun(0));
            module.SetPowerMode(ModulePowerMode.Offline);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.None));
        }

        [Test]
        public void DirectGridTurretCannotDrawPowerWhileOnStandby()
        {
            var module = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid));
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main", 50),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.GridNotActive));
        }

        [Test]
        public void DirectGridTurretNeedsAnActualPulseGrant()
        {
            var module = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid));
            module.SetPowerMode(ModulePowerMode.Active);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.InsufficientGridPulseGrant));
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main", 19),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.InsufficientGridPulseGrant));
        }

        [Test]
        public void SufficientExternalGridGrantMakesSourceReady()
        {
            var module = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid));
            module.SetPowerMode(ModulePowerMode.Active);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main", 20),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.None));
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main", 99),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.None));
        }

        [Test]
        public void GridTurretStopsWhenGridIsLostDespiteGenerousGrant()
        {
            var module = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid));
            module.SetPowerMode(ModulePowerMode.Active);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main", 20),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.None));
            module.SetPowerMode(ModulePowerMode.Offline);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main", 200),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.GridNotActive));
        }

        [Test]
        public void RealPowerDistributionCanDownshiftAnUnpoweredGridTurret()
        {
            var prototype = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid));
            var bastion = new Bastion("grid-test", 4, 1);
            var placement = bastion.TryInstallModule(
                prototype.Definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            placement.Module.SetPowerMode(ModulePowerMode.Active);

            // No generator exists, so nominally requesting Active cannot
            // actually guarantee effective Active after distribution.
            bastion.ResolvePowerDistribution();
            Assert.That(placement.Module.EffectivePowerMode,
                Is.Not.EqualTo(ModulePowerMode.Active));
            Assert.That(WeaponEnergyReadinessAssessor.Assess(
                    placement.Module, "main", 100),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.GridNotActive));
        }

        [Test]
        public void LocalCapacitorGunDoesNotNeedCurrentGridPowerToFire()
        {
            var module = Module(Gun(100, WeaponEnergySupplyMode.LocalAccumulator, "pulse"),
                Accumulator("pulse", charge: 120, discharge: 120));
            module.TryGetEnergyAccumulator("pulse", out var capacitor);
            Assert.That(capacitor.TryChargeForPhase(1, 1, 100), Is.True);
            module.SetPowerMode(ModulePowerMode.Offline);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.None));
            Assert.That(capacitor.StoredEnergyUnits, Is.EqualTo(100));
        }

        [Test]
        public void UnchargedCapacitorIsNotReady()
        {
            var module = Module(Gun(100, WeaponEnergySupplyMode.LocalAccumulator, "pulse"),
                Accumulator("pulse"));
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.InsufficientAccumulatorCharge));
        }

        [Test]
        public void CapacitorDischargeLimitIsSeparateFromStoredAmount()
        {
            var module = Module(Gun(100, WeaponEnergySupplyMode.LocalAccumulator, "pulse"),
                Accumulator("pulse", charge: 120, discharge: 80));
            module.TryGetEnergyAccumulator("pulse", out var capacitor);
            capacitor.TryChargeForPhase(1, 1, 100);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.AccumulatorDischargeLimitExceeded));
        }

        [Test]
        public void SlowCapacitorBecomesReadyOnlyAfterThreeChargingPhases()
        {
            var module = Module(Gun(100, WeaponEnergySupplyMode.LocalAccumulator, "pulse"),
                Accumulator("pulse", charge: 40, discharge: 120));
            module.TryGetEnergyAccumulator("pulse", out var capacitor);
            Assert.That(capacitor.TryChargeForPhase(1, 1, 40), Is.True);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.InsufficientAccumulatorCharge));
            Assert.That(capacitor.TryChargeForPhase(1, 2, 40), Is.True);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.InsufficientAccumulatorCharge));
            Assert.That(capacitor.TryChargeForPhase(2, 1, 20), Is.True);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.None));
        }

        [Test]
        public void BoundAccumulatorMustExistOnTheSameModule()
        {
            var gun = Gun(100, WeaponEnergySupplyMode.LocalAccumulator, "pulse");
            var armed = Module(gun);
            var other = Module(Gun(0), Accumulator("pulse"));
            other.TryGetEnergyAccumulator("pulse", out var otherAccumulator);
            otherAccumulator.TryChargeForPhase(1, 1, 100);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(armed, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.AccumulatorMissing));
        }

        [Test]
        public void KeyNamesAreCaseSensitiveAndWrongKeyCannotSupplyPulse()
        {
            var module = Module(Gun(100, WeaponEnergySupplyMode.LocalAccumulator, "Pulse"),
                Accumulator("pulse"));
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.AccumulatorMissing));
        }

        [Test]
        public void GridModeNeverFallsBackToAChargedCapacitor()
        {
            var module = Module(Gun(20, WeaponEnergySupplyMode.DirectGrid),
                Accumulator("pulse"));
            module.TryGetEnergyAccumulator("pulse", out var capacitor);
            capacitor.TryChargeForPhase(1, 1, 100);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.GridNotActive));
            module.SetPowerMode(ModulePowerMode.Active);
            Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                Is.EqualTo(WeaponEnergyReadinessFailureReason.InsufficientGridPulseGrant));
        }

        [Test]
        public void ReadOnlyAssessmentNeverChangesChargeOrRecordsAShot()
        {
            var module = Module(Gun(50, WeaponEnergySupplyMode.LocalAccumulator, "pulse"),
                Accumulator("pulse"));
            module.TryGetEnergyAccumulator("pulse", out var capacitor);
            module.TryGetWeaponMount("main", out var weapon);
            capacitor.TryChargeForPhase(1, 1, 100);
            for (int i = 0; i < 3; i++)
                Assert.That(WeaponEnergyReadinessAssessor.Assess(module, "main"),
                    Is.EqualTo(WeaponEnergyReadinessFailureReason.None));
            Assert.That(capacitor.StoredEnergyUnits, Is.EqualTo(100));
            Assert.That(weapon.RecordedShotCount, Is.Zero);
        }

        private static WeaponMountFeatureDefinition Gun(
            int energyPerShot,
            WeaponEnergySupplyMode? mode = null,
            string key = null)
        {
            return new WeaponMountFeatureDefinition(
                mountKey: "main", weaponTypeId: "weapon.energy-test",
                deliveryMode: WeaponDeliveryMode.InstantBeam,
                requiredGunners: 0, preparationPhases: 0,
                aimingPhases: 0, reloadPhases: 0, cooldownPhases: 1,
                energyPerShot: energyPerShot,
                energySupplyMode: mode,
                energyAccumulatorKey: key);
        }

        private static EnergyAccumulatorFeatureDefinition Accumulator(
            string key, long charge = 120, long discharge = 120)
        {
            return new EnergyAccumulatorFeatureDefinition(
                key, capacityEnergyUnits: 1000,
                maxChargeUnitsPerPhase: charge,
                maxDischargeUnitsPerAction: discharge);
        }

        private static ModuleInstance Module(
            WeaponMountFeatureDefinition weapon,
            params EnergyAccumulatorFeatureDefinition[] accumulators)
        {
            ModuleDefinition source = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var features = new List<IModuleFeatureDefinition> { weapon };
            foreach (EnergyAccumulatorFeatureDefinition accumulator in accumulators)
                features.Add(accumulator);
            var definition = new ModuleDefinition(
                id: "module.energy-source-test",
                nameLocalizationKey: "module.energy-source-test",
                category: source.Category, type: source.Type,
                size: source.Size, massKg: source.MassKg,
                cost: source.Cost, maxDurability: source.MaxDurability,
                damagedDurabilityThreshold: source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold: source.CriticalDurabilityThreshold,
                idlePowerConsumption: source.IdlePowerConsumption,
                activePowerConsumption: source.ActivePowerConsumption,
                heatGeneration: source.HeatGeneration,
                crewRequirement: source.CrewRequirement,
                features: features);
            return new ModuleInstance(definition, new GridPosition(0, 0));
        }
    }
}
