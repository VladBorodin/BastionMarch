using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class AmmoFeedDeliveryManagerTests
    {
        [Test]
        public void StartReservesButDoesNotWithdrawOrLoad()
        {
            var t = Setup();
            var job = Start(t);
            Assert.That(job.RequiredPhases, Is.EqualTo(2));
            Assert.That(job.CompletedPhases, Is.Zero);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
            Assert.That(t.Manager.ActiveJobCount, Is.EqualTo(1));
        }

        [Test]
        public void FirstPhaseOnlyAdvancesDeliveryProgress()
        {
            var t = Setup();
            var job = Start(t);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 1), AmmoFeedDeliveryStatus.Progressed);
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
        }

        [Test]
        public void SecondPhaseAtomicallyMovesOneFullPackage()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 2), AmmoFeedDeliveryStatus.Delivered);
            Assert.That(job.IsDelivered, Is.True);
            Assert.That(job.IsActive, Is.False);
            Assert.That(job.CompletedPhases, Is.EqualTo(2));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
            Assert.That(t.Store.AmmoStorage.UsedVolumeUnits, Is.Zero);
            Assert.That(Magazine(t.Target).RemainingRounds, Is.EqualTo(2000));
            Assert.That(t.Manager.ActiveJobCount, Is.Zero);
        }

        [Test]
        public void FastLineDeliversInOnePhase()
        {
            var t = Setup(speed: 3);
            var job = Start(t);
            Assert.That(job.RequiredPhases, Is.EqualTo(1));
            AssertStatus(t.Manager.Advance(job.JobId, 1, 1), AmmoFeedDeliveryStatus.Delivered);
            Assert.That(Magazine(t.Target).IsLoaded, Is.True);
        }

        [Test]
        public void SameActionPhaseCannotProgressTwice()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 1), AmmoFeedDeliveryStatus.PhaseAlreadyProcessed);
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
        }

        [Test]
        public void EarlierActionPhaseCannotProgressAgain()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 2);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 1), AmmoFeedDeliveryStatus.EarlierPhase);
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
        }

        [Test]
        public void ProgressIsPreservedAcrossTurns()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 2);
            AssertStatus(t.Manager.Advance(job.JobId, 2, 1), AmmoFeedDeliveryStatus.Delivered);
            Assert.That(job.CompletedPhases, Is.EqualTo(2));
        }

        [Test]
        public void DamagePausesDeliveryWithoutDestroyingAmmunition()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            t.Line.TryDamage();
            var result = t.Manager.Advance(job.JobId, 1, 2);
            AssertStatus(result, AmmoFeedDeliveryStatus.Blocked);
            Assert.That(result.LineFailure, Is.EqualTo(AmmoFeedLineFailureReason.LineDamaged));
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
        }

        [Test]
        public void RepairResumesPreviouslyPausedDelivery()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            t.Line.TryDamage();
            t.Manager.Advance(job.JobId, 1, 2);
            t.Line.TryApplyRepairWorkPhase();
            Assert.That(t.Line.IsOperational, Is.False);
            t.Line.TryApplyRepairWorkPhase();
            AssertStatus(t.Manager.Advance(job.JobId, 2, 1), AmmoFeedDeliveryStatus.Delivered);
            Assert.That(job.CompletedPhases, Is.EqualTo(2));
        }

        [Test]
        public void RepeatedAttemptInBlockedPhaseDoesNotBecomeFreeProgress()
        {
            var t = Setup();
            var job = Start(t);
            t.Line.TryDamage();
            AssertStatus(t.Manager.Advance(job.JobId, 1, 1), AmmoFeedDeliveryStatus.Blocked);
            t.Line.TryApplyRepairWorkPhase();
            t.Line.TryApplyRepairWorkPhase();
            AssertStatus(t.Manager.Advance(job.JobId, 1, 1), AmmoFeedDeliveryStatus.PhaseAlreadyProcessed);
            Assert.That(job.CompletedPhases, Is.Zero);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 2), AmmoFeedDeliveryStatus.Progressed);
        }

        [Test]
        public void CancelReleasesReservationAndKeepsSourceInventory()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            Assert.That(t.Manager.TryCancel(job.JobId), Is.True);
            Assert.That(job.IsCancelled, Is.True);
            Assert.That(job.IsActive, Is.False);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 2), AmmoFeedDeliveryStatus.NotActive);
            Assert.That(t.Manager.TryCancel(job.JobId), Is.False);
            Assert.That(t.Manager.ActiveJobCount, Is.Zero);
        }

        [Test]
        public void CancelledLineCanStartNewDelivery()
        {
            var t = Setup();
            var job = Start(t);
            Assert.That(t.Manager.TryCancel(job.JobId), Is.True);
            var another = Start(t);
            Assert.That(another.JobId, Is.Not.EqualTo(job.JobId));
        }

        [Test]
        public void CompletedJobCannotBeDeliveredTwice()
        {
            var t = Setup(speed: 4);
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 2), AmmoFeedDeliveryStatus.NotActive);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
        }

        [Test]
        public void UnknownJobAndInvalidPhaseAreRejected()
        {
            var t = Setup();
            AssertStatus(t.Manager.Advance(Guid.NewGuid(), 1, 1), AmmoFeedDeliveryStatus.UnknownJob);
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Manager.Advance(Guid.NewGuid(), 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Manager.Advance(Guid.NewGuid(), 1, 0));
            Assert.That(t.Manager.TryCancel(Guid.NewGuid()), Is.False);
        }

        [Test]
        public void StartRejectsMissingStockWithoutMutation()
        {
            var t = Setup(stock: 0);
            Assert.That(t.Manager.TryStart(t.Line, t.Package, out var job),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.InvalidLine));
            Assert.That(job, Is.Null);
            Assert.That(t.Manager.ActiveJobCount, Is.Zero);
        }

        [Test]
        public void StartRejectsIncompatibleMagazine()
        {
            var t = Setup();
            var incompatible = MakePackage("caliber.other", volume: 8);
            Assert.That(t.Manager.TryStart(t.Line, incompatible, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.InvalidLine));
        }

        [Test]
        public void SameLineCannotHaveTwoActiveJobs()
        {
            var t = Setup(stock: 2);
            Start(t);
            Assert.That(t.Manager.TryStart(t.Line, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.LineBusy));
        }

        [Test]
        public void SeparateObjectsWithSameLineKeyDoNotDuplicatePhysicalLine()
        {
            var t = Setup(stock: 2);
            Start(t);
            var clone = CreateLine(t.Store.Id, t.Target.Id, "line.first", 1,
                new[] { new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0) });
            Assert.That(t.Manager.TryStart(clone, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.LineBusy));
        }

        [Test]
        public void CancelledLineKeyCannotBeRecreatedToBypassDamage()
        {
            var t = Setup();
            var job = Start(t);
            Assert.That(t.Manager.TryCancel(job.JobId), Is.True);
            var clone = CreateLine(t.Store.Id, t.Target.Id, "line.first", 1,
                new[] { new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0) });
            Assert.That(t.Manager.TryStart(clone, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.LineDefinitionConflict));
        }

        [Test]
        public void DifferentLinesCannotFeedOneMagazineSimultaneously()
        {
            var t = Setup(stock: 2);
            Start(t);
            var extra = CreateLine(t.Store.Id, t.Target.Id, "line.second", 1,
                new[] { new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0) });
            Assert.That(t.Manager.TryStart(extra, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.MagazineBusy));
        }

        [Test]
        public void SecondDestinationCannotReserveLastSourcePackage()
        {
            var t = Setup(stock: 1, secondTarget: true);
            Start(t);
            Assert.That(t.Manager.TryStart(t.SecondLine, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.PackageReserved));
        }

        [Test]
        public void TwoPackagesCanBeReservedForDifferentWeapons()
        {
            var t = Setup(stock: 2, secondTarget: true);
            var first = Start(t);
            Assert.That(t.Manager.TryStart(t.SecondLine, t.Package, out var second),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
            Assert.That(t.Manager.ActiveJobCount, Is.EqualTo(2));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(2));
            Assert.That(first.JobId, Is.Not.EqualTo(second.JobId));
        }

        [Test]
        public void ExternalWithdrawalBlocksCompletionWithoutPartialDelivery()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            Assert.That(t.Store.AmmoStorage.TryWithdrawFullPackages(t.Package.Id, 1), Is.True);
            var outcome = t.Manager.Advance(job.JobId, 1, 2);
            AssertStatus(outcome, AmmoFeedDeliveryStatus.Blocked);
            Assert.That(outcome.LineFailure, Is.EqualTo(AmmoFeedLineFailureReason.PackageUnavailable));
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
        }

        [Test]
        public void RestockingAfterTemporaryShortageAllowsCompletion()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            t.Store.AmmoStorage.TryWithdrawFullPackages(t.Package.Id, 1);
            t.Manager.Advance(job.JobId, 1, 2);
            Assert.That(t.Store.AmmoStorage.TryStoreFullPackages(t.Package, 1), Is.True);
            AssertStatus(t.Manager.Advance(job.JobId, 2, 1), AmmoFeedDeliveryStatus.Delivered);
        }

        [Test]
        public void DestinationMagazineBecomingOccupiedPausesCompletion()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            Assert.That(Magazine(t.Target).TryInstallFullPackage(t.Package), Is.True);
            var result = t.Manager.Advance(job.JobId, 1, 2);
            AssertStatus(result, AmmoFeedDeliveryStatus.Blocked);
            Assert.That(result.LineFailure, Is.EqualTo(AmmoFeedLineFailureReason.DestinationCannotAcceptPackage));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
        }

        [Test]
        public void LostIntermediateModulePausesDelivery()
        {
            var t = Setup();
            var job = Start(t);
            t.Manager.Advance(job.JobId, 1, 1);
            Assert.That(t.Grid.TryRemoveModule(t.Middle.Id, out _), Is.True);
            var result = t.Manager.Advance(job.JobId, 1, 2);
            AssertStatus(result, AmmoFeedDeliveryStatus.Blocked);
            Assert.That(result.LineFailure, Is.EqualTo(AmmoFeedLineFailureReason.RouteCrossesMissingModule));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
        }

        [TestCase(0, ModuleControlState.Friendly, AmmoFeedLineFailureReason.SourceModuleUnavailable)]
        [TestCase(0, ModuleControlState.Contested, AmmoFeedLineFailureReason.SourceModuleUnavailable)]
        [TestCase(0, ModuleControlState.Occupied, AmmoFeedLineFailureReason.SourceModuleUnavailable)]
        [TestCase(1, ModuleControlState.Friendly, AmmoFeedLineFailureReason.RouteCrossesUnavailableModule)]
        [TestCase(1, ModuleControlState.Contested, AmmoFeedLineFailureReason.RouteCrossesUnavailableModule)]
        [TestCase(1, ModuleControlState.Occupied, AmmoFeedLineFailureReason.RouteCrossesUnavailableModule)]
        [TestCase(2, ModuleControlState.Friendly, AmmoFeedLineFailureReason.DestinationModuleUnavailable)]
        [TestCase(2, ModuleControlState.Contested, AmmoFeedLineFailureReason.DestinationModuleUnavailable)]
        [TestCase(2, ModuleControlState.Occupied, AmmoFeedLineFailureReason.DestinationModuleUnavailable)]
        public void UnavailableCompartmentBlocksStartAndPausesDeliveryUntilRestored(
            int compartment, ModuleControlState control, AmmoFeedLineFailureReason expected)
        {
            var t = Setup();
            var module = compartment == 0 ? t.Store : compartment == 1 ? t.Middle : t.Target;

            // Friendly with zero durability represents destruction. The other
            // cases represent a structurally intact but non-friendly compartment.
            void Disable()
            {
                if (control == ModuleControlState.Friendly)
                    module.ApplyDamage(module.CurrentDurability);
                else
                    module.SetControlState(control);
            }

            void Restore()
            {
                if (control == ModuleControlState.Friendly)
                    module.RestoreDurability(module.Definition.MaxDurability);
                else
                    module.SetControlState(ModuleControlState.Friendly);
            }

            Disable();
            Assert.That(AmmoFeedLineAssessor.Assess(t.Grid, t.Line, t.Package).FailureReason,
                Is.EqualTo(expected));
            Assert.That(t.Manager.TryStart(t.Line, t.Package, out var rejected),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.InvalidLine));
            Assert.That(rejected, Is.Null);
            Assert.That(t.Manager.ActiveJobCount, Is.Zero);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);

            Restore();
            var job = Start(t);
            AssertStatus(t.Manager.Advance(job.JobId, 1, 1), AmmoFeedDeliveryStatus.Progressed);
            Disable();
            var blocked = t.Manager.Advance(job.JobId, 1, 2);
            AssertStatus(blocked, AmmoFeedDeliveryStatus.Blocked);
            Assert.That(blocked.LineFailure, Is.EqualTo(expected));
            Assert.That(job.IsActive, Is.True);
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);

            Restore();
            AssertStatus(t.Manager.Advance(job.JobId, 1, 2), AmmoFeedDeliveryStatus.PhaseAlreadyProcessed);
            AssertStatus(t.Manager.Advance(job.JobId, 2, 1), AmmoFeedDeliveryStatus.Delivered);
            Assert.That(job.IsDelivered, Is.True);
            Assert.That(job.CompletedPhases, Is.EqualTo(2));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
            Assert.That(Magazine(t.Target).RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void WarehouseThroughputIsEnforcedAtFinalDelivery()
        {
            var t = Setup(stock: 2, secondTarget: true, speed: 5, volume: 16);
            var first = Start(t);
            Assert.That(t.Manager.TryStart(t.SecondLine, t.Package, out var second),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
            AssertStatus(t.Manager.Advance(first.JobId, 1, 1), AmmoFeedDeliveryStatus.Delivered);
            AssertStatus(t.Manager.Advance(second.JobId, 1, 1),
                AmmoFeedDeliveryStatus.WarehouseThroughputExceeded);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.SecondTarget).IsLoaded, Is.False);
            AssertStatus(t.Manager.Advance(second.JobId, 2, 1), AmmoFeedDeliveryStatus.Delivered);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
        }

        [Test]
        public void PackageLargerThanPerTurnOutputCannotStart()
        {
            var t = Setup(stock: 1, volume: 25);
            Assert.That(t.Manager.TryStart(t.Line, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.PackageExceedsWarehouseThroughput));
        }

        [Test]
        public void ManagerDoesNotAllowTimeToGoBackForAnotherJob()
        {
            var t = Setup(stock: 2, secondTarget: true);
            var first = Start(t);
            t.Manager.TryStart(t.SecondLine, t.Package, out var second);
            t.Manager.Advance(first.JobId, 2, 2);
            AssertStatus(t.Manager.Advance(second.JobId, 1, 2), AmmoFeedDeliveryStatus.EarlierPhase);
            Assert.That(second.CompletedPhases, Is.Zero);
        }

        [Test]
        public void ParametersAreValidated()
        {
            var t = Setup();
            Assert.Throws<ArgumentNullException>(() => new AmmoFeedDeliveryManager(null));
            Assert.Throws<ArgumentNullException>(() => t.Manager.TryStart(null, t.Package, out _));
            Assert.Throws<ArgumentNullException>(() => t.Manager.TryStart(t.Line, null, out _));
        }

        private static void AssertStatus(AmmoFeedDeliveryResult result, AmmoFeedDeliveryStatus status)
        {
            Assert.That(result.Status, Is.EqualTo(status));
        }

        private static AmmoFeedDeliveryJob Start(
            (BastionGrid Grid, ModuleInstance Store, ModuleInstance Middle,
                ModuleInstance Target, ModuleInstance SecondTarget,
                AmmoPackageDefinition Package, AmmoFeedLineState Line,
                AmmoFeedLineState SecondLine, AmmoFeedDeliveryManager Manager) t)
        {
            Assert.That(t.Manager.TryStart(t.Line, t.Package, out var job),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
            Assert.That(job, Is.Not.Null);
            return job;
        }

        private static WeaponMagazineState Magazine(ModuleInstance module)
        {
            Assert.That(module.TryGetWeaponMount("main", out WeaponMountState mount), Is.True);
            return mount.Magazine;
        }

        private static AmmoPackageDefinition MakePackage(string key = "caliber.belt", int volume = 8)
        {
            var ammo = new AmmunitionDefinition("ammo.belt", key, 0.003m, 12, 1);
            return new AmmoPackageDefinition("box.belt.2000", ammo, 2000, volume,
                28000, 2200, "belt-box");
        }

        private static AmmoFeedLineState CreateLine(
            Guid source, Guid target, string key, int speed, GridPosition[] cells) =>
            new AmmoFeedLineState(new AmmoFeedLineDefinition(
                key, source, target, "main", cells, speed, 2));

        private static ModuleDefinition WeaponModule()
        {
            var catalog = InitialModuleDefinitions.CreateCatalog();
            ModuleDefinition source = catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var magazine = new WeaponMagazineDefinition("caliber.belt", "belt-box", 2000, 100);
            var mount = new WeaponMountFeatureDefinition(
                "main", "weapon.test-line", WeaponDeliveryMode.DirectProjectile,
                2, 0, 0, 2, 0, 0, magazine);
            return new ModuleDefinition("module.feed-target", "module.feed-target",
                source.Category, source.Type, source.Size, source.MassKg,
                source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration,
                source.CrewRequirement, new IModuleFeatureDefinition[] { mount });
        }

        private static (BastionGrid Grid, ModuleInstance Store, ModuleInstance Middle,
            ModuleInstance Target, ModuleInstance SecondTarget,
            AmmoPackageDefinition Package, AmmoFeedLineState Line,
            AmmoFeedLineState SecondLine, AmmoFeedDeliveryManager Manager)
            Setup(int stock = 1, int speed = 1, bool secondTarget = false, int volume = 8)
        {
            var grid = new BastionGrid(8, 2);
            ModuleDefinitionCatalog catalog = InitialModuleDefinitions.CreateCatalog();
            var storage = grid.TryPlaceModule(
                catalog.GetRequired(ModuleDefinitionIds.StandardAmmoStorage),
                new GridPosition(0, 0));
            var middle = grid.TryPlaceModule(
                catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom),
                new GridPosition(2, 0));
            var target = grid.TryPlaceModule(WeaponModule(), new GridPosition(3, 0));
            Assert.That(storage.IsSuccess && middle.IsSuccess && target.IsSuccess, Is.True);
            var package = MakePackage(volume: volume);
            if (stock > 0)
                Assert.That(storage.Module.AmmoStorage.TryStoreFullPackages(package, stock), Is.True);

            var line = CreateLine(storage.Module.Id, target.Module.Id, "line.first", speed,
                new[] { new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0) });

            ModuleInstance second = null;
            AmmoFeedLineState secondLine = null;
            if (secondTarget)
            {
                var placed = grid.TryPlaceModule(WeaponModule(), new GridPosition(4, 0));
                Assert.That(placed.IsSuccess, Is.True);
                second = placed.Module;
                secondLine = CreateLine(storage.Module.Id, second.Id, "line.second", speed,
                    new[] { new GridPosition(1, 0), new GridPosition(2, 0),
                        new GridPosition(3, 0), new GridPosition(4, 0) });
            }
            return (grid, storage.Module, middle.Module, target.Module,
                second, package, line, secondLine, new AmmoFeedDeliveryManager(grid));
        }
    }
}
