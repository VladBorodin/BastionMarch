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
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class WeaponActionResourceAssessorTests
    {
        private Bastion _bastion;

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion(
                "Weapon action resource tests", 12, 3);
        }

        [Test]
        public void BallisticWeaponDoesNotRequireGridEnergy()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None,
                magazine: true);

            LoadMagazine(module);

            module.SetPowerMode(ModulePowerMode.Offline);

            Assert.That(Assess(module).IsReady, Is.True);
        }

        [Test]
        public void IndependentModuleConditionCheckMatchesActionRuleWithoutRequestOrBudget()
        {
            var module = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true);
            LoadMagazine(module);
            Assert.That(WeaponActionResourceAssessor.AssessModuleAvailability(null),
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleMissing));
            Assert.That(WeaponActionResourceAssessor.AssessModuleAvailability(module),
                Is.EqualTo(WeaponResourceReadinessFailureReason.None));
            module.ApplyDamage(module.CurrentDurability - module.Definition.CriticalDurabilityThreshold);
            Assert.That(WeaponActionResourceAssessor.AssessModuleAvailability(module),
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage));
            Assert.That(Assess(module).ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage));
            module.SetControlState(ModuleControlState.Occupied);
            Assert.That(WeaponActionResourceAssessor.AssessModuleAvailability(module),
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleUnavailable));
            Assert.That(Assess(module).ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleUnavailable));
            Assert.That(Mount(module).Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(Mount(module).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void UnloadedBallisticWeaponIsRejected()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None,
                magazine: true);

            var result = Assess(module);

            Assert.That(result.IsReady, Is.False);

            Assert.That(
                result.ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .MagazineNotLoaded));
        }

        [Test]
        public void ShorterBurstCanUseRemainingAmmunition()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None,
                magazine: true);

            LoadMagazine(module);

            Assert.That(
                Mount(module).Magazine.TryConsumeRounds(1950),
                Is.True);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .InsufficientRounds));

            Assert.That(
                Assess(module, rounds: 50).IsReady,
                Is.True);

            Assert.That(
                Mount(module).Magazine.RemainingRounds,
                Is.EqualTo(50));
        }

        [Test]
        public void UnconfiguredWeaponIsRejected()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.None);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .ResourceProfileNotConfigured));
        }

        [Test]
        public void ChargedLocalWeaponDoesNotRequireGrid()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            Charge(module, 300);

            module.SetPowerMode(ModulePowerMode.Offline);

            Assert.That(Assess(module).IsReady, Is.True);

            Assert.That(
                Accumulator(module).StoredEnergyUnits,
                Is.EqualTo(300));
        }

        [Test]
        public void EmptyLocalAccumulatorRejectsWeapon()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            var result = Assess(module);

            Assert.That(result.IsReady, Is.False);

            Assert.That(
                result.CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .InsufficientEnergy));
        }

        [Test]
        public void CombinedWeaponRequiresBothResources()
        {
            var module = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            Charge(module, 300);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .MagazineNotLoaded));

            LoadMagazine(module);

            Assert.That(Assess(module).IsReady, Is.True);

            Assert.That(
                Accumulator(module).TryDischarge(250),
                Is.True);

            Assert.That(
                Assess(module).CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .InsufficientEnergy));

            Assert.That(
                Mount(module).Magazine.RemainingRounds,
                Is.EqualTo(2000));
        }

        [Test]
        public void SharedWeaponRequiresExplicitConnection()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.SharedAccumulator);

            var bank = InstallBank(4);

            Charge(bank, 300);

            Assert.That(
                Assess(module).CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .SharedConnectionMissing));
        }

        [Test]
        public void ConnectedSharedAccumulatorSuppliesWeapon()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.SharedAccumulator);

            var bank = InstallBank(4);

            Charge(bank, 300);

            var link = new WeaponCapacitorLink(
                bank.Id, "pulse", module.Id, "main");

            Assert.That(
                Assess(module, link: link).IsReady,
                Is.True);

            Assert.That(
                Accumulator(bank).StoredEnergyUnits,
                Is.EqualTo(300));

            link.TrySetConnected(false);

            Assert.That(
                Assess(module, link: link).CapacitorFailureReason,
                Is.EqualTo(
                    WeaponCapacitorAllocationFailureReason
                        .SharedConnectionBroken));
        }

        [Test]
        public void DirectGridWeaponRequiresRealPhaseBudget()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            InstallGenerator();

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .GridBudgetMissing));
        }

        [Test]
        public void DirectGridAssessmentUsesRemainingEnergy()
        {
            InstallGenerator();

            var module = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            var budget = CreateBudget();

            Assert.That(
                Assess(module, budget: budget).IsReady,
                Is.True);

            Assert.That(
                budget.TotalSpentEnergyUnits,
                Is.Zero);

            // Initial reserve: 300 - 20 - 10 = 270.
            // Leave only 70 units for the weapon.
            Assert.That(
                budget.TrySpendForDirectGrid(200),
                Is.True);

            Assert.That(
                Assess(module, budget: budget)
                    .DirectGridFailureReason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .InsufficientEnergy));
        }

        [Test]
        public void ForeignBudgetCannotProvideWeaponEnergy()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            var other = new Bastion("Other", 4, 2);

            var budget =
                other.GetOrCreatePhaseGridEnergyBudget(
                    1, 1, 1);

            Assert.That(
                Assess(module, budget: budget)
                    .DirectGridFailureReason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .BudgetNotOwnedByBastion));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void UnavailableModuleCannotUseStoredResources(
            bool destroyed)
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            Charge(module, 300);

            if (destroyed)
            {
                module.ApplyDamage(module.CurrentDurability);
            }
            else
            {
                module.SetControlState(
                    ModuleControlState.Occupied);
            }

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .WeaponModuleUnavailable));

            Assert.That(
                Accumulator(module).StoredEnergyUnits,
                Is.EqualTo(300));
        }

        [Test]
        public void MissingModuleAndMountAreRejected()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            var missingModule =
                WeaponActionResourceAssessor.Assess(
                    _bastion,
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "main");

            Assert.That(
                missingModule.ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .WeaponModuleMissing));

            var missingMount =
                WeaponActionResourceAssessor.Assess(
                    _bastion,
                    Guid.NewGuid(),
                    module.Id,
                    "missing");

            Assert.That(
                missingMount.ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .MountMissing));
        }

        [Test]
        public void UnpreparedWeaponIsRejected()
        {
            var module = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                ready: false);

            Charge(module, 300);

            Assert.That(
                Assess(module).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .WeaponNotReady));
        }

        [Test]
        public void LocalWeaponCannotUseExternalCapacitor()
        {
            var module = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            var bank = InstallBank(4);

            Charge(bank, 300);

            var link = new WeaponCapacitorLink(
                bank.Id, "pulse", module.Id, "main");

            Assert.That(
                Assess(module, link: link).ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .UnexpectedCapacitorLink));
        }

        [Test]
        public void RepeatedAssessmentNeverConsumesResources()
        {
            var module = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            LoadMagazine(module);

            Charge(module, 300);

            for (int i = 0; i < 3; i++)
            {
                Assert.That(
                    Assess(module).IsReady,
                    Is.True);
            }

            Assert.That(
                Mount(module).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(
                Accumulator(module).StoredEnergyUnits,
                Is.EqualTo(300));

            Assert.That(
                Mount(module).RecordedShotCount,
                Is.Zero);

            Assert.That(Mount(module).IsReadyToFire, Is.True);
        }

        [Test]
        public void MixedBatchConsumesAllRequiredResources()
        {
            InstallGenerator();

            var ballistic = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            var plasma = InstallGun(
                4, WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            var laser = InstallGun(
                6, WeaponEnergySupplyMode.LocalAccumulator);

            var turret = InstallGun(
                8, WeaponEnergySupplyMode.DirectGrid);

            LoadMagazine(ballistic);
            LoadMagazine(plasma);

            Charge(plasma, 300);
            Charge(laser, 500);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(ballistic),
                ActionRequest(plasma),
                ActionRequest(laser),
                ActionRequest(turret));

            Assert.That(batch.IsApproved, Is.True);

            // Preparation must not consume any resources.
            Assert.That(
                Mount(ballistic).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(
                Mount(plasma).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(
                Accumulator(plasma).StoredEnergyUnits,
                Is.EqualTo(300));

            Assert.That(
                Accumulator(laser).StoredEnergyUnits,
                Is.EqualTo(500));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);

            AssertResourceCommit(batch);

            Assert.That(
                Mount(ballistic).Magazine.RemainingRounds,
                Is.EqualTo(1900));

            Assert.That(
                Mount(plasma).Magazine.RemainingRounds,
                Is.EqualTo(1900));

            Assert.That(
                Accumulator(plasma).StoredEnergyUnits,
                Is.EqualTo(200));

            Assert.That(
                Accumulator(laser).StoredEnergyUnits,
                Is.EqualTo(400));

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(140));

            foreach (var module in new[]
            {
                ballistic, plasma, laser, turret
            })
            {
                Assert.That(
                    Mount(module).RecordedShotCount, Is.Zero);

                Assert.That(
                    Mount(module).IsReadyToFire, Is.True);
            }
        }

        [Test]
        public void MissingAmmunitionRejectsEntireMixedBatch()
        {
            InstallGenerator();

            var ballistic = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            var laser = InstallGun(
                4, WeaponEnergySupplyMode.LocalAccumulator);

            var turret = InstallGun(
                6, WeaponEnergySupplyMode.DirectGrid);

            Charge(laser, 300);

            var budget = CreateBudget();

            var failedRequest = ActionRequest(ballistic);

            var batch = PrepareResourceBatch(
                budget,
                failedRequest,
                ActionRequest(laser),
                ActionRequest(turret));

            AssertResourceRejected(
                batch,
                WeaponActionResourceBatchFailureReason.ActionNotReady);

            Assert.That(
                batch.FailedRequestId,
                Is.EqualTo(failedRequest.RequestId));

            Assert.That(
                batch.FailedActionAssessment.ResourceFailureReason,
                Is.EqualTo(
                    WeaponResourceReadinessFailureReason
                        .MagazineNotLoaded));

            Assert.That(
                Accumulator(laser).StoredEnergyUnits,
                Is.EqualTo(300));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void SharedAccumulatorShortageRejectsEntireBatch()
        {
            var first = InstallGun(
                2, WeaponEnergySupplyMode.SharedAccumulator);

            var second = InstallGun(
                4, WeaponEnergySupplyMode.SharedAccumulator);

            var ballistic = InstallGun(
                6, WeaponEnergySupplyMode.None, magazine: true);

            var bank = InstallBank(8);

            Charge(bank, 150);
            LoadMagazine(ballistic);

            var firstLink = new WeaponCapacitorLink(
                bank.Id, "pulse", first.Id, "main");

            var secondLink = new WeaponCapacitorLink(
                bank.Id, "pulse", second.Id, "main");

            // Each weapon is individually ready.
            Assert.That(
                Assess(first, link: firstLink).IsReady,
                Is.True);

            Assert.That(
                Assess(second, link: secondLink).IsReady,
                Is.True);

            var batch = PrepareResourceBatch(
                null,
                ActionRequest(first, link: firstLink),
                ActionRequest(second, link: secondLink),
                ActionRequest(ballistic));

            AssertResourceRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .ResourceBatchRejected);

            Assert.That(
                batch.ResourceBatchFailureReason,
                Is.EqualTo(
                    CombatResourceBatchFailureReason
                        .InsufficientEnergy));

            Assert.That(
                Accumulator(bank).StoredEnergyUnits,
                Is.EqualTo(150));

            Assert.That(
                Mount(ballistic).Magazine.RemainingRounds,
                Is.EqualTo(2000));
        }

        [Test]
        public void AggregateGridShortageRejectsEntireBatch()
        {
            InstallGenerator();

            var first = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            var second = InstallGun(
                4, WeaponEnergySupplyMode.DirectGrid);

            var third = InstallGun(
                6, WeaponEnergySupplyMode.DirectGrid);

            var ballistic = InstallGun(
                8, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(ballistic);

            var budget = CreateBudget();

            Assert.That(
                budget.InitialEnergyUnits,
                Is.EqualTo(240));

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(first),
                ActionRequest(second),
                ActionRequest(third),
                ActionRequest(ballistic));

            AssertResourceRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .DirectGridBatchRejected);

            Assert.That(
                batch.DirectGridFailureReason,
                Is.EqualTo(
                    WeaponDirectGridAllocationFailureReason
                        .InsufficientEnergy));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);

            Assert.That(
                Mount(ballistic).Magazine.RemainingRounds,
                Is.EqualTo(2000));
        }

        [Test]
        public void ChangedMagazinePreventsAnyGridSpending()
        {
            InstallGenerator();

            var ballistic = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            var turret = InstallGun(
                4, WeaponEnergySupplyMode.DirectGrid);

            LoadMagazine(ballistic);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(ballistic),
                ActionRequest(turret));

            Assert.That(batch.IsApproved, Is.True);

            // Another action changes the captured magazine.
            Assert.That(
                Mount(ballistic).Magazine.TryConsumeRounds(100),
                Is.True);

            AssertResourceCommitRejected(
                batch,
                WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);

            Assert.That(
                Mount(ballistic).Magazine.RemainingRounds,
                Is.EqualTo(1900));
        }

        [Test]
        public void ChangedAccumulatorPreventsOtherResourceSpending()
        {
            InstallGenerator();

            var plasma = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            var turret = InstallGun(
                4, WeaponEnergySupplyMode.DirectGrid);

            LoadMagazine(plasma);
            Charge(plasma, 300);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(plasma),
                ActionRequest(turret));

            Assert.That(batch.IsApproved, Is.True);

            Assert.That(
                Accumulator(plasma).TryDischarge(50),
                Is.True);

            AssertResourceCommitRejected(
                batch,
                WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(
                Accumulator(plasma).StoredEnergyUnits,
                Is.EqualTo(250));

            Assert.That(
                Mount(plasma).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void ReducedGridBudgetRejectsPreviouslyApprovedBatch()
        {
            InstallGenerator();

            var first = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            var second = InstallGun(
                4, WeaponEnergySupplyMode.DirectGrid);

            var ballistic = InstallGun(
                6, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(ballistic);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(first),
                ActionRequest(second),
                ActionRequest(ballistic));

            Assert.That(batch.IsApproved, Is.True);

            // Initial reserve: 250.
            // Remaining energy after another allocation: 150.
            // Individual requests still fit, but the batch does not.
            Assert.That(
                budget.TrySpendForDirectGrid(100),
                Is.True);

            AssertResourceCommitRejected(
                batch,
                WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                budget.RemainingEnergyUnits,
                Is.EqualTo(150));

            Assert.That(
                Mount(ballistic).Magazine.RemainingRounds,
                Is.EqualTo(2000));
        }

        [Test]
        public void BrokenSharedConnectionPreventsAllSpending()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.SharedAccumulator,
                magazine: true);

            var bank = InstallBank(4);

            LoadMagazine(weapon);
            Charge(bank, 300);

            var link = new WeaponCapacitorLink(
                bank.Id, "pulse", weapon.Id, "main");

            var batch = PrepareResourceBatch(
                null,
                ActionRequest(weapon, link: link));

            Assert.That(batch.IsApproved, Is.True);

            Assert.That(link.TrySetConnected(false), Is.True);

            AssertResourceCommitRejected(
                batch,
                WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(
                Accumulator(bank).StoredEnergyUnits,
                Is.EqualTo(300));
        }

        [Test]
        public void DuplicateActionRequestIsRejected()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            var request = ActionRequest(weapon);

            AssertResourceRejected(
                PrepareResourceBatch(null, request, request),
                WeaponActionResourceBatchFailureReason
                    .DuplicateRequest);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(2000));
        }

        [Test]
        public void DuplicateWeaponInBatchIsRejected()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator);

            Charge(weapon, 300);

            AssertResourceRejected(
                PrepareResourceBatch(
                    null,
                    ActionRequest(weapon),
                    ActionRequest(weapon)),
                WeaponActionResourceBatchFailureReason
                    .DuplicateWeapon);

            Assert.That(
                Accumulator(weapon).StoredEnergyUnits,
                Is.EqualTo(300));
        }

        [Test]
        public void CommittedResourceBatchCannotBeCommittedAgain()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            LoadMagazine(weapon);
            Charge(weapon, 300);

            var batch = PrepareResourceBatch(
                null,
                ActionRequest(weapon));

            AssertResourceCommit(batch);

            AssertResourceCommitRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .AlreadyCommitted);

            Assert.That(
                Accumulator(weapon).StoredEnergyUnits,
                Is.EqualTo(200));

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1900));
        }

        [Test]
        public void EmptyResourceBatchIsRejected()
        {
            AssertResourceRejected(
                PrepareResourceBatch(null),
                WeaponActionResourceBatchFailureReason.EmptyBatch);
        }

        [Test]
        public void GridOnlyBatchDoesNotRequireLocalResourceBatch()
        {
            InstallGenerator();

            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid);

            var budget = CreateBudget();

            AssertResourceCommit(
                PrepareResourceBatch(
                    budget,
                    ActionRequest(weapon)));

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                Mount(weapon).RecordedShotCount,
                Is.Zero);
        }

        [Test]
        public void BallisticOnlyBatchDoesNotRequireGridBudget()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            AssertResourceCommit(
                PrepareResourceBatch(
                    null,
                    ActionRequest(weapon, rounds: 50)));

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1950));
        }

        [Test]
        public void CompetingPreparedBatchesCannotReuseResourceSnapshot()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            Charge(weapon, 300);
            LoadMagazine(weapon);

            var first = PrepareResourceBatch(
                null,
                ActionRequest(weapon));

            var second = PrepareResourceBatch(
                null,
                ActionRequest(weapon));

            Assert.That(first.IsApproved, Is.True);
            Assert.That(second.IsApproved, Is.True);

            AssertResourceCommit(first);

            AssertResourceCommitRejected(
                second,
                WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1900));

            Assert.That(
                Accumulator(weapon).StoredEnergyUnits,
                Is.EqualTo(200));
        }

        [Test]
        public void CombinedDirectGridWeaponConsumesAmmoAndGridEnergy()
        {
            InstallGenerator();

            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.DirectGrid,
                magazine: true);

            LoadMagazine(weapon);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(weapon, rounds: 20));

            AssertResourceCommit(batch);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1980));

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            Assert.That(
                Mount(weapon).RecordedShotCount,
                Is.Zero);
        }

        [Test]
        public void ExecutedMixedBatchConsumesResourcesAndRecordsShots()
        {
            InstallGenerator();

            var ballistic = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            var plasma = InstallGun(
                4, WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            var turret = InstallGun(
                6, WeaponEnergySupplyMode.DirectGrid);

            LoadMagazine(ballistic);
            LoadMagazine(plasma);
            Charge(plasma, 300);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(ballistic, rounds: 1),
                ActionRequest(plasma, rounds: 1),
                ActionRequest(turret));

            Assert.That(batch.IsApproved, Is.True);
            Assert.That(batch.IsExecuted, Is.False);
            Assert.That(batch.ExecutedActions, Is.Empty);

            AssertExecution(batch);

            Assert.That(batch.ExecutedActions.Count,
                Is.EqualTo(3));

            Assert.That(
                Mount(ballistic).Magazine.RemainingRounds,
                Is.EqualTo(1999));

            Assert.That(
                Mount(plasma).Magazine.RemainingRounds,
                Is.EqualTo(1999));

            Assert.That(
                Accumulator(plasma).StoredEnergyUnits,
                Is.EqualTo(200));

            Assert.That(
                budget.DirectGridSpentEnergyUnits,
                Is.EqualTo(100));

            foreach (var module in new[]
            {
                ballistic, plasma, turret
            })
            {
                var mount = Mount(module);

                Assert.That(mount.RecordedShotCount,
                    Is.EqualTo(1));

                Assert.That(mount.Stage,
                    Is.EqualTo(WeaponMountStage.Recovering));

                Assert.That(mount.RemainingReloadPhases,
                    Is.EqualTo(1));

                Assert.That(mount.RemainingCooldownPhases,
                    Is.EqualTo(1));

                Assert.That(mount.IsReadyToFire, Is.False);
            }
        }

        [Test]
        public void ExecutionRecordContainsActualResourceConsumption()
        {
            var weapon = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            LoadMagazine(weapon);
            Charge(weapon, 300);

            var budget = CreateBudget();
            var request = ActionRequest(weapon, rounds: 25);

            var batch = PrepareResourceBatch(
                budget, request);

            AssertExecution(batch);

            var record = batch.ExecutedActions[0];

            Assert.That(record.RequestId,
                Is.EqualTo(request.RequestId));

            Assert.That(record.WeaponModuleId,
                Is.EqualTo(weapon.Id));

            Assert.That(record.MountKey,
                Is.EqualTo("main"));

            Assert.That(record.TurnNumber, Is.EqualTo(1));
            Assert.That(record.ActionPhase, Is.EqualTo(1));
            Assert.That(record.ShotNumber, Is.EqualTo(1));

            Assert.That(record.RoundsSpent, Is.EqualTo(25));
            Assert.That(record.EnergySpent, Is.EqualTo(100));

            Assert.That(record.EnergySupplyMode,
                Is.EqualTo(
                    WeaponEnergySupplyMode.LocalAccumulator));

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1975));

            Assert.That(
                Accumulator(weapon).StoredEnergyUnits,
                Is.EqualTo(200));
        }

        [Test]
        public void ExecutionRecordsRetainLaunchPackageAndProfilesAcrossReplacement()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true,
                reloadPhases: 0, cooldownPhases: 0);
            var mount = Mount(weapon);
            var originalAmmo = new AmmunitionDefinition(
                "ammo.snapshot.original", "caliber.machinegun", 0.003m, 12, 1);
            var originalPackage = new AmmoPackageDefinition(
                "package.snapshot.original", originalAmmo, 100, 8, 28000, 2200, "belt-box");
            Assert.That(mount.Magazine.TryInstallFullPackage(originalPackage), Is.True);

            var firstBudget = CreateBudget();
            var firstBatch = PrepareResourceBatch(firstBudget, ActionRequest(weapon));
            Assert.That(firstBatch.ExecutedActions, Is.Empty);
            AssertExecution(firstBatch);
            var first = firstBatch.ExecutedActions[0];
            Assert.That(first.RoundsSpent, Is.EqualTo(100));
            Assert.That(first.ShotNumber, Is.EqualTo(1));
            Assert.That(first.ConsumedAmmoPackage, Is.SameAs(originalPackage));
            Assert.That(first.Ammunition, Is.SameAs(originalAmmo));
            Assert.That(ReferenceEquals(first.DeliveryProfile, mount.Definition.DeliveryProfile), Is.True);
            Assert.That(ReferenceEquals(first.ImpactProfile, mount.Definition.ImpactProfile), Is.True);
            Assert.That(ReferenceEquals(first.AccuracyProfile, mount.Definition.AccuracyProfile), Is.True);
            Assert.That(mount.Magazine.RemainingRounds, Is.Zero);

            _bastion.ResolveAccumulatorCharging(1, 1, 1);
            var secondBudget = _bastion.GetOrCreatePhaseGridEnergyBudget(1, 2, 1);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 10m);
            var impact = new WeaponImpactProfile(5, 0, 0);
            var accuracy = new WeaponAccuracyProfile(2m);
            var replacementAmmo = new AmmunitionDefinition(
                "ammo.snapshot.replacement", "caliber.machinegun", 0.003m, 12, 1,
                delivery, impact, accuracy);
            var replacementPackage = new AmmoPackageDefinition(
                "package.snapshot.replacement", replacementAmmo, 100, 8, 28000, 2200, "belt-box");
            Assert.That(mount.Magazine.TryInstallFullPackage(replacementPackage), Is.True);
            Assert.That(mount.TryBeginPreparation(), Is.True);

            var secondBatch = PrepareResourceBatch(secondBudget, ActionRequest(weapon, rounds: 1));
            AssertExecution(secondBatch);
            var second = secondBatch.ExecutedActions[0];
            Assert.That(second.ShotNumber, Is.EqualTo(2));
            Assert.That(second.ActionPhase, Is.EqualTo(2));
            Assert.That(second.RoundsSpent, Is.EqualTo(1));
            Assert.That(second.ConsumedAmmoPackage, Is.SameAs(replacementPackage));
            Assert.That(second.DeliveryProfile, Is.SameAs(delivery));
            Assert.That(second.ImpactProfile, Is.SameAs(impact));
            Assert.That(second.AccuracyProfile, Is.SameAs(accuracy));
            Assert.That(mount.Magazine.RemainingRounds, Is.EqualTo(99));

            Assert.That(firstBatch.ExecutedActions[0], Is.SameAs(first));
            Assert.That(first.ActionPhase, Is.EqualTo(1));
            Assert.That(first.ShotNumber, Is.EqualTo(1));
            Assert.That(first.RoundsSpent, Is.EqualTo(100));
            Assert.That(first.ConsumedAmmoPackage, Is.SameAs(originalPackage));
            Assert.That(first.AmmunitionId, Is.EqualTo(originalAmmo.Id));
            Assert.That(ReferenceEquals(first.DeliveryProfile, mount.Definition.DeliveryProfile), Is.True);
            Assert.That(ReferenceEquals(first.ImpactProfile, mount.Definition.ImpactProfile), Is.True);
            Assert.That(ReferenceEquals(first.AccuracyProfile, mount.Definition.AccuracyProfile), Is.True);
        }

        [Test]
        public void RejectedBatchDoesNotRecordAnyWeaponAction()
        {
            InstallGenerator();

            var ballistic = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            var laser = InstallGun(
                4, WeaponEnergySupplyMode.LocalAccumulator);

            var turret = InstallGun(
                6, WeaponEnergySupplyMode.DirectGrid);

            Charge(laser, 300);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(ballistic),
                ActionRequest(laser),
                ActionRequest(turret));

            AssertExecutionRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .ActionNotReady);

            Assert.That(Mount(ballistic).RecordedShotCount, Is.Zero);
            Assert.That(Mount(laser).RecordedShotCount, Is.Zero);
            Assert.That(Mount(turret).RecordedShotCount, Is.Zero);

            Assert.That(
                Accumulator(laser).StoredEnergyUnits,
                Is.EqualTo(300));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void ChangedResourcesPreventShotRegistration()
        {
            InstallGenerator();

            var plasma = InstallGun(
                2,
                WeaponEnergySupplyMode.LocalAccumulator,
                magazine: true);

            var turret = InstallGun(
                4, WeaponEnergySupplyMode.DirectGrid);

            LoadMagazine(plasma);
            Charge(plasma, 300);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget,
                ActionRequest(plasma),
                ActionRequest(turret));

            Assert.That(batch.IsApproved, Is.True);

            Assert.That(
                Accumulator(plasma).TryDischarge(50),
                Is.True);

            AssertExecutionRejected(
                batch,
                WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(Mount(plasma).RecordedShotCount, Is.Zero);
            Assert.That(Mount(turret).RecordedShotCount, Is.Zero);

            Assert.That(
                Mount(plasma).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void BallisticExecutionRequiresPhaseContext()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            var batch = PrepareResourceBatch(
                null, ActionRequest(weapon));

            Assert.That(batch.IsApproved, Is.True);

            AssertExecutionRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .PhaseBudgetMissing);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(Mount(weapon).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void ClosedPhaseRejectsBallisticExecution()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget, ActionRequest(weapon));

            Assert.That(batch.IsApproved, Is.True);

            budget.Close();

            AssertExecutionRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .PhaseBudgetClosed);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(Mount(weapon).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void ForeignPhaseBudgetRejectsBallisticExecution()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            var other = new Bastion("Other", 4, 2);

            var foreignBudget =
                other.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);

            var batch = PrepareResourceBatch(
                foreignBudget, ActionRequest(weapon));

            AssertExecutionRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .PhaseBudgetNotOwnedByBastion);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(Mount(weapon).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void ExecutedBatchCannotBeExecutedAgain()
        {
            var weapon = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget, ActionRequest(weapon, rounds: 1));

            AssertExecution(batch);

            Assert.That(
                batch.TryExecute(out var reason),
                Is.False);

            Assert.That(reason,
                Is.EqualTo(
                    WeaponActionResourceBatchFailureReason
                        .AlreadyCommitted));

            Assert.That(batch.ExecutedActions.Count,
                Is.EqualTo(1));

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1999));

            Assert.That(Mount(weapon).RecordedShotCount,
                Is.EqualTo(1));
        }

        [Test]
        public void ZeroRecoveryWeaponCannotExecuteTwiceInSamePhase()
        {
            var weapon = InstallGun(
                2,
                WeaponEnergySupplyMode.None,
                magazine: true,
                reloadPhases: 0,
                cooldownPhases: 0);

            LoadMagazine(weapon);

            var budget = CreateBudget();

            var first = PrepareResourceBatch(
                budget, ActionRequest(weapon, rounds: 1));

            AssertExecution(first);

            Assert.That(Mount(weapon).Stage,
                Is.EqualTo(WeaponMountStage.Idle));

            Assert.That(
                Mount(weapon).TryBeginPreparation(),
                Is.True);

            Assert.That(Mount(weapon).IsReadyToFire, Is.True);

            var second = PrepareResourceBatch(
                budget, ActionRequest(weapon, rounds: 1));

            Assert.That(second.IsApproved, Is.True);

            AssertExecutionRejected(
                second,
                WeaponActionResourceBatchFailureReason
                    .WeaponActionAlreadyExecuted);

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1999));

            Assert.That(Mount(weapon).RecordedShotCount,
                Is.EqualTo(1));
        }

        [Test]
        public void WeaponCanExecuteAgainInNextPhase()
        {
            var weapon = InstallGun(
                2,
                WeaponEnergySupplyMode.None,
                magazine: true,
                reloadPhases: 0,
                cooldownPhases: 0);

            LoadMagazine(weapon);

            var firstBudget = CreateBudget();

            AssertExecution(
                PrepareResourceBatch(
                    firstBudget,
                    ActionRequest(weapon, rounds: 1)));

            _bastion.ResolveAccumulatorCharging(1, 1, 1);

            Assert.That(firstBudget.IsClosed, Is.True);

            var secondBudget =
                _bastion.GetOrCreatePhaseGridEnergyBudget(
                    1, 2, 1);

            Assert.That(
                Mount(weapon).TryBeginPreparation(),
                Is.True);

            var second = PrepareResourceBatch(
                secondBudget,
                ActionRequest(weapon, rounds: 1));

            AssertExecution(second);

            Assert.That(Mount(weapon).RecordedShotCount,
                Is.EqualTo(2));

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(1998));

            Assert.That(
                second.ExecutedActions[0].ActionPhase,
                Is.EqualTo(2));

            Assert.That(
                second.ExecutedActions[0].ShotNumber,
                Is.EqualTo(2));
        }

        [Test]
        public void ExecutedRequestIdCannotBeReusedByAnotherWeapon()
        {
            var first = InstallGun(
                2, WeaponEnergySupplyMode.None, magazine: true);

            var second = InstallGun(
                4, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(first);
            LoadMagazine(second);

            var budget = CreateBudget();
            var request = ActionRequest(first, rounds: 1);

            AssertExecution(
                PrepareResourceBatch(budget, request));

            var duplicate = new WeaponActionResourceRequest(
                request.RequestId,
                second.Id,
                "main",
                requestedRounds: 1);

            var batch = PrepareResourceBatch(
                budget, duplicate);

            AssertExecutionRejected(
                batch,
                WeaponActionResourceBatchFailureReason
                    .WeaponActionAlreadyExecuted);

            Assert.That(
                Mount(second).Magazine.RemainingRounds,
                Is.EqualTo(2000));

            Assert.That(Mount(second).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void ChangedShotCounterRejectsPreviouslyPreparedExecution()
        {
            var weapon = InstallGun(
                2,
                WeaponEnergySupplyMode.None,
                magazine: true,
                reloadPhases: 0,
                cooldownPhases: 0);

            LoadMagazine(weapon);

            var budget = CreateBudget();

            var batch = PrepareResourceBatch(
                budget, ActionRequest(weapon));

            Assert.That(batch.IsApproved, Is.True);

            // Simulate an external change to the low-level mount state.
            Assert.That(Mount(weapon).TryRecordShot(), Is.True);

            Assert.That(
                Mount(weapon).TryBeginPreparation(),
                Is.True);

            Assert.That(Mount(weapon).IsReadyToFire, Is.True);

            AssertExecutionRejected(
                batch,
                WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(Mount(weapon).RecordedShotCount,
                Is.EqualTo(1));

            Assert.That(
                Mount(weapon).Magazine.RemainingRounds,
                Is.EqualTo(2000));
        }

        [Test]
        public void OneCrewCannotServeTwoWeaponsInSameBatch()
        {
            var module = InstallTwinGunModule(2);
            var brigade = AddCrew(module);
            var budget = CreateBudget();

            var first = ActionRequest(module, brigadeId: brigade.Id);

            var second = new WeaponActionResourceRequest(
                Guid.NewGuid(), module.Id, "secondary", brigadeId: brigade.Id);

            var batch = PrepareResourceBatch(budget, first, second);

            AssertCrewRejected(batch, WeaponActionCrewFailureReason.BrigadeContestedInBatch);

            Assert.That(module.TryGetWeaponMount("secondary", out var secondary), Is.True);

            Assert.That(Mount(module).RecordedShotCount, Is.Zero);
            Assert.That(secondary.RecordedShotCount, Is.Zero);
            Assert.That(Mount(module).Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(secondary.Magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void CrewCannotBeReusedByAnotherBatchInSamePhase()
        {
            var module = InstallTwinGunModule(2);
            var brigade = AddCrew(module);
            var budget = CreateBudget();

            var first = PrepareResourceBatch(
                budget, ActionRequest(module, brigadeId: brigade.Id));

            AssertCrewExecution(first);

            var secondRequest = new WeaponActionResourceRequest(
                Guid.NewGuid(), module.Id, "secondary", brigadeId: brigade.Id);

            var second = PrepareResourceBatch(budget, secondRequest);

            AssertCrewRejected(second, WeaponActionCrewFailureReason.BrigadeAlreadyExecuted);

            Assert.That(module.TryGetWeaponMount("secondary", out var secondary), Is.True);

            Assert.That(Mount(module).RecordedShotCount, Is.EqualTo(1));
            Assert.That(secondary.RecordedShotCount, Is.Zero);
            Assert.That(secondary.Magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void RecruitCrewUsesItsOwnGunneryEfficiency()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon, type: BrigadeType.Recruit);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewExecution(batch);

            Assert.That(batch.ExecutedActions[0].GunneryEfficiencyPercent, Is.EqualTo(40));
        }

        [Test]
        public void MannedWeaponRequiresWorkProfileCatalog()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            Assert.That(batch.TryExecute(out var reason), Is.False);
            Assert.That(reason, Is.EqualTo(WeaponActionResourceBatchFailureReason.CrewNotReady));
            Assert.That(batch.LastCrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.WorkProfileMissing));
            Assert.That(Mount(weapon).Magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void MissingBrigadeProfilePreventsExecution()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon);

            var profiles = new BrigadeWorkProfileCatalog(
                Array.Empty<BrigadeWorkProfile>());

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            Assert.That(batch.TryExecute(out var reason, profiles), Is.False);
            Assert.That(reason, Is.EqualTo(WeaponActionResourceBatchFailureReason.CrewNotReady));
            Assert.That(batch.LastCrewFailureReason, Is.EqualTo(WeaponActionCrewFailureReason.WorkProfileMissing));
            Assert.That(batch.IsCommitted, Is.False);
        }

        [Test]
        public void ZeroGunneryAffinityDoesNotBlockExecution()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon);

            var profile = new BrigadeWorkProfile(
                BrigadeType.Gunner, 0, Array.Empty<WorkAffinityDefinition>());

            var profiles = new BrigadeWorkProfileCatalog(new[] { profile });

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            Assert.That(batch.TryExecute(out var reason, profiles), Is.True);
            Assert.That(reason, Is.EqualTo(WeaponActionResourceBatchFailureReason.None));

            Assert.That(batch.ExecutedActions[0].GunneryEfficiencyPercent, Is.Zero);
            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio, Is.EqualTo(0.0));

            Assert.That(Mount(weapon).Magazine.RemainingRounds, Is.EqualTo(1900));
            Assert.That(Mount(weapon).RecordedShotCount, Is.EqualTo(1));
        }

        [Test]
        public void AutomaticWeaponDoesNotReserveAnUnnecessaryCrew()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon);
            var budget = CreateBudget();

            var incorrect = PrepareResourceBatch(
                budget, ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewRejected(incorrect, WeaponActionCrewFailureReason.CrewNotRequired);

            var automatic = PrepareResourceBatch(budget, ActionRequest(weapon));

            AssertExecution(automatic);

            Assert.That(automatic.ExecutedActions[0].BrigadeId, Is.Null);
            Assert.That(automatic.ExecutedActions[0].GunneryEfficiencyPercent, Is.Null);
        }

        [Test]
        public void ValidCrewCanExecuteWeaponAction()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewExecution(batch);

            Assert.That(batch.ExecutedActions[0].BrigadeId, Is.EqualTo(brigade.Id));
            Assert.That(batch.ExecutedActions[0].GunneryEfficiencyPercent, Is.EqualTo(100));
            Assert.That(Mount(weapon).RecordedShotCount, Is.EqualTo(1));
            Assert.That(Mount(weapon).Magazine.RemainingRounds, Is.EqualTo(1900));
        }

        [Test]
        public void MannedWeaponCannotExecuteWithoutCrew()
        {
            InstallGenerator();

            var weapon = InstallGun(2, WeaponEnergySupplyMode.DirectGrid, requiredGunners: 5);

            var budget = CreateBudget();
            var request = ActionRequest(weapon);
            var batch = PrepareResourceBatch(budget, request);

            AssertCrewRejected(batch, WeaponActionCrewFailureReason.CrewRequired);

            Assert.That(batch.LastFailedCrewRequestId, Is.EqualTo(request.RequestId));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
            Assert.That(Mount(weapon).RecordedShotCount, Is.Zero);
        }

        [TestCase(false, false, WeaponActionCrewFailureReason.BrigadeNotFound,
            TestName = "UnknownCrewCannotExecuteWeaponAction")]
        [TestCase(true, false, WeaponActionCrewFailureReason.BrigadeNotDeployed,
            TestName = "UndeployedCrewCannotExecuteWeaponAction")]
        [TestCase(true, true, WeaponActionCrewFailureReason.BrigadeInOtherModule,
            TestName = "CrewInOtherModuleCannotExecuteWeaponAction")]
        public void InvalidCrewPlacementCannotExecuteWeaponAction(
            bool crewExists, bool deployedElsewhere, WeaponActionCrewFailureReason expectedReason)
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);
            LoadMagazine(weapon);

            // Keep setup independent of the expected diagnostic.
            Guid brigadeId;
            if (!crewExists)
                brigadeId = Guid.NewGuid();
            else if (deployedElsewhere)
                brigadeId = AddCrew(InstallBank(4)).Id;
            else
                brigadeId = AddCrew().Id;

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigadeId));

            AssertCrewRejected(batch, expectedReason);

            if (!crewExists)
                Assert.That(Mount(weapon).Magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void CrewCasualtiesAfterPreparationReducePerformance()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.LocalAccumulator, requiredGunners: 5);

            Charge(weapon, 300);

            var brigade = AddCrew(weapon);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            Assert.That(batch.IsApproved, Is.True);

            brigade.ApplyCasualties(2);

            AssertCrewExecution(batch);

            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(4));

            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio,
                Is.EqualTo(0.64).Within(0.0001));

            Assert.That(Accumulator(weapon).StoredEnergyUnits, Is.EqualTo(200));
            Assert.That(Mount(weapon).RecordedShotCount, Is.EqualTo(1));
        }

        [TestCase(2, 1, 0.576)]
        [TestCase(1, 3, 0.36)]
        public void WoundedCrewUsesOnlyCapablePoolForWeaponPerformance(int light, int severe, double expected)
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.LocalAccumulator, requiredGunners: 5);
            Charge(weapon, 300);
            var brigade = AddCrew(weapon);
            var batch = PrepareResourceBatch(CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));
            brigade.ApplyWounds(light, severe);
            AssertCrewExecution(batch);
            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio, Is.EqualTo(expected).Within(0.0001));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(6));
        }

        [Test]
        public void IncapacitatedLivingCrewCannotExecuteApprovedWeaponAction()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);
            LoadMagazine(weapon);
            var brigade = AddCrew(weapon);
            var batch = PrepareResourceBatch(CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));
            brigade.ApplyWounds(0, brigade.CurrentPersonnel);
            AssertCrewRejected(batch, WeaponActionCrewFailureReason.InsufficientPersonnel);
            Assert.That(brigade.IsDisbanded, Is.False);
            Assert.That(Mount(weapon).Magazine.RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void DisbandedCrewCannotExecuteWeaponAction()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            brigade.ApplyCasualties(6);

            AssertCrewRejected(batch, WeaponActionCrewFailureReason.BrigadeDisbanded);

            Assert.That(Mount(weapon).Magazine.RemainingRounds, Is.EqualTo(2000));
        }

        private static void AssertExecution(
            WeaponActionResourceBatch batch)
        {
            Assert.That(batch.IsApproved, Is.True);

            Assert.That(
                batch.TryExecute(out var reason),
                Is.True);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponActionResourceBatchFailureReason.None));

            Assert.That(batch.IsCommitted, Is.True);
            Assert.That(batch.IsExecuted, Is.True);
            Assert.That(batch.ExecutedActions, Is.Not.Empty);
        }

        private static void AssertExecutionRejected(
            WeaponActionResourceBatch batch,
            WeaponActionResourceBatchFailureReason expected)
        {
            Assert.That(
                batch.TryExecute(out var reason),
                Is.False);

            Assert.That(reason, Is.EqualTo(expected));

            Assert.That(batch.IsCommitted, Is.False);
            Assert.That(batch.IsExecuted, Is.False);
            Assert.That(batch.ExecutedActions, Is.Empty);
        }

        private WeaponActionResourceBatch PrepareResourceBatch(
            PhaseGridEnergyBudget budget,
            params WeaponActionResourceRequest[] requests)
        {
            return WeaponActionResourceBatch.Prepare(
                _bastion,
                requests,
                budget);
        }

        private static WeaponActionResourceRequest ActionRequest(
            ModuleInstance module,
            int? rounds = null,
            WeaponCapacitorLink link = null,
            Guid? brigadeId = null)
        {
            return new WeaponActionResourceRequest(
                Guid.NewGuid(), module.Id, "main", rounds, link, brigadeId);
        }

        private static void AssertResourceCommit(
            WeaponActionResourceBatch batch)
        {
            Assert.That(batch.IsApproved, Is.True);

            Assert.That(
                batch.TryCommit(out var reason),
                Is.True);

            Assert.That(
                reason,
                Is.EqualTo(
                    WeaponActionResourceBatchFailureReason.None));

            Assert.That(batch.IsCommitted, Is.True);
        }

        private static void AssertResourceRejected(
            WeaponActionResourceBatch batch,
            WeaponActionResourceBatchFailureReason expected)
        {
            Assert.That(batch.IsApproved, Is.False);

            Assert.That(
                batch.FailureReason,
                Is.EqualTo(expected));

            Assert.That(batch.IsCommitted, Is.False);

            AssertResourceCommitRejected(batch, expected);
        }

        private static void AssertResourceCommitRejected(
            WeaponActionResourceBatch batch,
            WeaponActionResourceBatchFailureReason expected)
        {
            Assert.That(
                batch.TryCommit(out var reason),
                Is.False);

            Assert.That(reason, Is.EqualTo(expected));
        }

        private WeaponActionResourceAssessment Assess(
            ModuleInstance module,
            int? rounds = null,
            PhaseGridEnergyBudget budget = null,
            WeaponCapacitorLink link = null)
        {
            return WeaponActionResourceAssessor.Assess(
                _bastion,
                Guid.NewGuid(),
                module.Id,
                "main",
                requestedRounds: rounds,
                gridBudget: budget,
                capacitorLink: link);
        }

        private PhaseGridEnergyBudget CreateBudget()
        {
            return _bastion.GetOrCreatePhaseGridEnergyBudget(
                1, 1, 1);
        }

        private ModuleInstance InstallGenerator()
        {
            var module = Install(
                0,
                20,
                new PowerGenerationFeatureDefinition(300, 0));

            module.SetPowerMode(ModulePowerMode.Active);

            return module;
        }

        private ModuleInstance InstallBank(int x)
        {
            return Install(
                x,
                10,
                NewAccumulator());
        }

        private ModuleInstance InstallGun(
            int x,
            WeaponEnergySupplyMode mode,
            bool magazine = false,
            bool ready = true,
            int reloadPhases = 1,
            int cooldownPhases = 1,
            int requiredGunners = 0)
        {
            bool usesAccumulator =
                mode == WeaponEnergySupplyMode.LocalAccumulator ||
                mode == WeaponEnergySupplyMode.SharedAccumulator;

            var weapon = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.action-resource-test",
                deliveryMode:
                    mode == WeaponEnergySupplyMode.None
                        ? WeaponDeliveryMode.DirectProjectile
                        : WeaponDeliveryMode.InstantBeam,
                requiredGunners: requiredGunners,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: reloadPhases,
                cooldownPhases: cooldownPhases,
                energyPerShot:
                    mode == WeaponEnergySupplyMode.None ? 0 : 100,
                magazine: magazine
                    ? WeaponMagazineStateTests.MachineGunMagazine()
                    : null,
                energySupplyMode: mode,
                energyAccumulatorKey:
                    usesAccumulator ? "pulse" : null);

            var features =
                new List<IModuleFeatureDefinition> { weapon };

            if (mode == WeaponEnergySupplyMode.LocalAccumulator)
                features.Add(NewAccumulator());

            var module = Install(
                x,
                10,
                features.ToArray());

            module.SetPowerMode(ModulePowerMode.Active);

            if (ready)
            {
                Assert.That(
                    Mount(module).TryBeginPreparation(),
                    Is.True);

                Assert.That(
                    Mount(module).IsReadyToFire,
                    Is.True);
            }

            return module;
        }

        private ModuleInstance Install(
            int x,
            int powerConsumption,
            params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions
                .CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var definition = new ModuleDefinition(
                id: "module.weapon-action-resource-test",
                nameLocalizationKey:
                    "module.weapon-action-resource-test",
                category: source.Category,
                type: source.Type,
                size: new GridSize(1, 1),
                massKg: source.MassKg,
                cost: source.Cost,
                maxDurability: source.MaxDurability,
                damagedDurabilityThreshold:
                    source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold:
                    source.CriticalDurabilityThreshold,
                idlePowerConsumption: powerConsumption,
                activePowerConsumption: powerConsumption,
                heatGeneration: 0,
                crewRequirement: source.CrewRequirement,
                features: features);

            var placement = _bastion.TryInstallModule(
                definition,
                new GridPosition(x, 0));

            Assert.That(placement.IsSuccess, Is.True);

            return placement.Module;
        }

        private static EnergyAccumulatorFeatureDefinition
            NewAccumulator()
        {
            return new EnergyAccumulatorFeatureDefinition(
                "pulse", 1000, 1000, 1000);
        }

        private static WeaponMountState Mount(
            ModuleInstance module)
        {
            Assert.That(
                module.TryGetWeaponMount("main", out var mount),
                Is.True);

            return mount;
        }

        private static EnergyAccumulatorState Accumulator(
            ModuleInstance module)
        {
            Assert.That(
                module.TryGetEnergyAccumulator(
                    "pulse", out var accumulator),
                Is.True);

            return accumulator;
        }

        private static void Charge(
            ModuleInstance module,
            long energyUnits)
        {
            Assert.That(
                Accumulator(module).TryChargeForPhase(
                    1, 1, energyUnits),
                Is.True);
        }

        private static void LoadMagazine(
            ModuleInstance module)
        {
            Assert.That(
                Mount(module).Magazine.TryInstallFullPackage(
                    WeaponMagazineStateTests.BeltBox()),
                Is.True);
        }

        private Brigade AddCrew(
            ModuleInstance module = null,
            int personnel = 6,
            BrigadeType type = BrigadeType.Gunner)
        {
            var brigade = new Brigade(
                number: _bastion.BrigadeCount + 1,
                type: type,
                currentPersonnel: personnel,
                maximumPersonnel: 6);

            Assert.That(_bastion.TryAddBrigade(brigade), Is.True);

            if (module != null)
            {
                Assert.That(
                    _bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess,
                    Is.True);
            }

            return brigade;
        }

        private static void AssertCrewRejected(
            WeaponActionResourceBatch batch,
            WeaponActionCrewFailureReason expected)
        {
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();

            Assert.That(batch.IsApproved, Is.True);
            Assert.That(batch.TryExecute(out var reason, profiles), Is.False);
            Assert.That(reason, Is.EqualTo(WeaponActionResourceBatchFailureReason.CrewNotReady));
            Assert.That(batch.LastCrewFailureReason, Is.EqualTo(expected));
            Assert.That(batch.IsCommitted, Is.False);
            Assert.That(batch.IsExecuted, Is.False);
            Assert.That(batch.ExecutedActions, Is.Empty);
        }

        private static void AssertCrewExecution(WeaponActionResourceBatch batch)
        {
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();

            Assert.That(batch.IsApproved, Is.True);
            Assert.That(batch.TryExecute(out var reason, profiles), Is.True);
            Assert.That(reason, Is.EqualTo(WeaponActionResourceBatchFailureReason.None));
            Assert.That(batch.IsExecuted, Is.True);
        }

        private ModuleInstance InstallTwinGunModule(int x)
        {
            WeaponMountFeatureDefinition CreateGun(string key)
            {
                return new WeaponMountFeatureDefinition(
                    mountKey: key,
                    weaponTypeId: "weapon.twin-test",
                    deliveryMode: WeaponDeliveryMode.DirectProjectile,
                    requiredGunners: 5,
                    preparationPhases: 0,
                    aimingPhases: 0,
                    reloadPhases: 1,
                    cooldownPhases: 1,
                    energyPerShot: 0,
                    magazine: WeaponMagazineStateTests.MachineGunMagazine());
            }

            var module = Install(x, 10, CreateGun("main"), CreateGun("secondary"));

            foreach (string key in new[] { "main", "secondary" })
            {
                Assert.That(module.TryGetWeaponMount(key, out var mount), Is.True);
                Assert.That(mount.TryBeginPreparation(), Is.True);
                Assert.That(mount.Magazine.TryInstallFullPackage(WeaponMagazineStateTests.BeltBox()), Is.True);
            }

            return module;
        }

        [Test]
        public void SingleSurvivingCrewMemberCanExecuteWeaponAction()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 5);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon, personnel: 1);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewExecution(batch);

            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio,
                Is.EqualTo(0.16).Within(0.0001));

            Assert.That(Mount(weapon).RecordedShotCount, Is.EqualTo(1));
        }

        [Test]
        public void IdlePersonnelCreateOvercrowdingWithoutAddingPerformance()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 3);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon, personnel: 3);

            // Three additional people occupy the compartment,
            // but do not participate in this weapon action.
            AddCrew(weapon, personnel: 3);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewExecution(batch);

            // Base performance: 80%.
            // Six occupants with four useful positions: 90% multiplier.
            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio,
                Is.EqualTo(0.72).Within(0.0001));
        }

        [Test]
        public void ExcessCrewDoesNotImproveWeaponPerformance()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 3);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon, personnel: 4);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewExecution(batch);

            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio,
                Is.EqualTo(0.80).Within(0.0001));
        }

        [Test]
        public void CrewExperienceImprovesWeaponPerformance()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 3);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon, personnel: 3);

            brigade.GainExperience(100);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewExecution(batch);

            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio,
                Is.EqualTo(1.20).Within(0.0001));
        }

        [Test]
        public void CrewMoraleAndFatigueReduceWeaponPerformance()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true, requiredGunners: 3);

            LoadMagazine(weapon);

            var brigade = AddCrew(weapon, personnel: 3);

            brigade.ChangeMorale(-50);
            brigade.ChangeFatigue(50);

            var batch = PrepareResourceBatch(
                CreateBudget(), ActionRequest(weapon, brigadeId: brigade.Id));

            AssertCrewExecution(batch);

            // 0.80 experience * 0.85 morale * 0.80 fatigue.
            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio,
                Is.EqualTo(0.544).Within(0.0001));
        }

        [Test]
        public void AutomaticWeaponHasNoCrewPerformancePenalty()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            var batch = PrepareResourceBatch(CreateBudget(), ActionRequest(weapon));

            AssertExecution(batch);

            Assert.That(batch.ExecutedActions[0].CrewPerformanceRatio, Is.Null);
            Assert.That(batch.ExecutedActions[0].CrewPerformancePercent, Is.Null);
        }

        [Test]
        public void CriticallyDamagedWeaponCompartmentRejectsNormalAction()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.None, magazine: true);

            LoadMagazine(weapon);

            weapon.ApplyDamage(
                weapon.CurrentDurability - weapon.Definition.CriticalDurabilityThreshold);

            Assert.That(weapon.TechnicalState, Is.EqualTo(ModuleTechnicalState.Critical));

            var batch = PrepareResourceBatch(CreateBudget(), ActionRequest(weapon));

            AssertResourceRejected(batch, WeaponActionResourceBatchFailureReason.ActionNotReady);

            Assert.That(batch.FailedActionAssessment.ResourceFailureReason,
                Is.EqualTo(WeaponResourceReadinessFailureReason.WeaponModuleCriticalDamage));

            Assert.That(Mount(weapon).Magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(Mount(weapon).RecordedShotCount, Is.Zero);
        }

        [Test]
        public void CriticalDamageAfterPreparationPreventsResourceSpending()
        {
            var weapon = InstallGun(2, WeaponEnergySupplyMode.LocalAccumulator);

            Charge(weapon, 300);

            var batch = PrepareResourceBatch(CreateBudget(), ActionRequest(weapon));

            Assert.That(batch.IsApproved, Is.True);

            weapon.ApplyDamage(
                weapon.CurrentDurability - weapon.Definition.CriticalDurabilityThreshold);

            Assert.That(weapon.TechnicalState, Is.EqualTo(ModuleTechnicalState.Critical));

            AssertExecutionRejected(batch, WeaponActionResourceBatchFailureReason.StateChanged);

            Assert.That(Accumulator(weapon).StoredEnergyUnits, Is.EqualTo(300));
            Assert.That(Mount(weapon).RecordedShotCount, Is.Zero);
        }
    }
}