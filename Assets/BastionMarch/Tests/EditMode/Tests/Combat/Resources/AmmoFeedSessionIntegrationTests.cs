using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat.Resources
{
    [TestFixture]
    public sealed class AmmoFeedSessionIntegrationTests
    {
        [Test]
        public void NewSessionHasNoDeliveryJobsOrEntries()
        {
            var t = Setup();
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
            Assert.That(t.Session.LastAmmoFeedPhaseEntries, Is.Empty);
        }

        [Test]
        public void PlanningReservesDeliveryWithoutMovingThePackage()
        {
            var t = Setup();
            AmmoFeedDeliveryJob job = Plan(t);
            Assert.That(t.Session.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs.Single(), Is.SameAs(job));
            Assert.That(job.CompletedPhases, Is.Zero);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
            Assert.That(t.Session.Draft.OrderCount, Is.Zero);
            Assert.That(t.Session.Draft.ReservationCount, Is.Zero);
        }

        [Test]
        public void DamagedLineIsRejectedDuringPlanningWithoutRegisteringJob()
        {
            var t = Setup();
            t.Line.TryDamage();
            var result = t.Session.TryPlanAmmoFeedDelivery(t.Line, t.Package, out var job);
            Assert.That(result, Is.EqualTo(AmmoFeedDeliveryStartFailureReason.InvalidLine));
            Assert.That(job, Is.Null);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
        }

        [Test]
        public void PlanningIsNotAllowedAfterConfirmation()
        {
            var t = Setup();
            Assert.That(t.Session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(t.Session.TryPlanAmmoFeedDelivery(t.Line, t.Package, out var job),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.PlanningNotActive));
            Assert.That(job, Is.Null);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
        }

        [Test]
        public void PlanningIsNotAllowedAtTurnEnd()
        {
            var t = Setup();
            FinishTurn(t.Session);
            Assert.That(t.Session.TryPlanAmmoFeedDelivery(t.Line, t.Package, out var job),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.PlanningNotActive));
            Assert.That(job, Is.Null);
        }

        [Test]
        public void FastLineDeliversOnFirstResolvedActionPhase()
        {
            var t = Setup(speed: 2);
            AmmoFeedDeliveryJob job = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            AmmoFeedPhaseEntry entry = Sole(t.Session);
            Assert.That(entry.JobId, Is.EqualTo(job.JobId));
            Assert.That(entry.Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(job.IsDelivered, Is.True);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
            Assert.That(Magazine(t.Target).RemainingRounds, Is.EqualTo(2000));
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
        }

        [Test]
        public void TwoPhaseLineOnlyDeliversOnSecondResolvedPhase()
        {
            var t = Setup();
            AmmoFeedDeliveryJob job = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Progressed));
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(job.CompletedPhases, Is.EqualTo(2));
            Assert.That(Magazine(t.Target).RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void ExhaustedMagazineCanReceiveAnotherDeliveryOnNextTurn()
        {
            var t = Setup(stock: 2);
            var first = Plan(t);
            FinishTurn(t.Session);
            Assert.That(first.IsDelivered, Is.True);
            var magazine = Magazine(t.Target);
            Assert.That(magazine.TryConsumeRounds(2000), Is.True);
            Assert.That(magazine.IsLoaded && magazine.IsEmpty, Is.True);
            Assert.That(t.Session.BeginNextTurn().IsSuccess, Is.True);
            var second = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(second.CompletedPhases, Is.EqualTo(1));
            Assert.That(magazine.RemainingRounds, Is.Zero);
            Assert.That(magazine.InstalledPackage, Is.SameAs(t.Package));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            t.Session.ResolveCurrentPhase();
            Assert.That(second.IsDelivered, Is.True);
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(magazine.RemainingRounds, Is.EqualTo(2000));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
        }

        [Test]
        public void ThreePhaseDeliveryContinuesAcrossTurnBoundary()
        {
            var t = Setup(longRoute: true);
            AmmoFeedDeliveryJob job = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            t.Session.ResolveCurrentPhase();
            Assert.That(job.CompletedPhases, Is.EqualTo(2));
            Assert.That(job.IsActive, Is.True);
            Assert.That(t.Session.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(t.Session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(t.Session.LastAmmoFeedPhaseEntries, Is.Empty);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs.Single(), Is.SameAs(job));
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).TurnNumber, Is.EqualTo(2));
            Assert.That(Sole(t.Session).ActionPhase, Is.EqualTo(1));
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(job.CompletedPhases, Is.EqualTo(3));
        }

        [Test]
        public void DestroyedDestinationPausesDeliveryWithoutBlockingTurn()
        {
            var t = Setup();
            var job = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            t.Target.ApplyDamage(t.Target.CurrentDurability);

            t.Session.ResolveCurrentPhase();
            Assert.That(t.Session.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Blocked));
            Assert.That(Sole(t.Session).Result.LineFailure,
                Is.EqualTo(AmmoFeedLineFailureReason.DestinationModuleUnavailable));
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);

            t.Target.RestoreDurability(t.Target.Definition.MaxDurability);
            Assert.That(t.Session.BeginNextTurn().IsSuccess, Is.True);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(t.Session.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(job.IsDelivered, Is.True);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
            Assert.That(Magazine(t.Target).RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void DamagedLinePausesWithoutConsumingAmmunition()
        {
            var t = Setup();
            AmmoFeedDeliveryJob job = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            t.Line.TryDamage();
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Blocked));
            Assert.That(Sole(t.Session).Result.LineFailure, Is.EqualTo(AmmoFeedLineFailureReason.LineDamaged));
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
        }

        [Test]
        public void RepairedLineResumesInNextTurnWithoutRestartingProgress()
        {
            var t = Setup();
            AmmoFeedDeliveryJob job = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            t.Line.TryDamage();
            t.Session.ResolveCurrentPhase();
            Assert.That(t.Session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(t.Line.TryApplyRepairWorkPhase(), Is.True);
            Assert.That(t.Line.TryApplyRepairWorkPhase(), Is.True);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(job.CompletedPhases, Is.EqualTo(2));
            Assert.That(Magazine(t.Target).RemainingRounds, Is.EqualTo(2000));
        }

        [Test]
        public void RemovedPackageBlocksCompletionRatherThanCreatingSupply()
        {
            var t = Setup();
            Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(t.Store.AmmoStorage.TryWithdrawFullPackages(t.Package.Id, 1), Is.True);
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Blocked));
            Assert.That(Sole(t.Session).Result.LineFailure,
                Is.EqualTo(AmmoFeedLineFailureReason.PackageUnavailable));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
        }

        [Test]
        public void CancelDuringPlanningReleasesReservationAndAllowsReplacement()
        {
            var t = Setup();
            AmmoFeedDeliveryJob first = Plan(t);
            Assert.That(t.Session.TryCancelAmmoFeedDelivery(first.JobId), Is.True);
            Assert.That(first.IsCancelled, Is.True);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
            AmmoFeedDeliveryJob second = Plan(t);
            Assert.That(second.JobId, Is.Not.EqualTo(first.JobId));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
        }

        [Test]
        public void CancelAfterConfirmationIsRejectedAndDeliveryContinues()
        {
            var t = Setup();
            AmmoFeedDeliveryJob job = Plan(t);
            Confirm(t.Session);
            Assert.That(t.Session.TryCancelAmmoFeedDelivery(job.JobId), Is.False);
            t.Session.ResolveCurrentPhase();
            Assert.That(job.CompletedPhases, Is.EqualTo(1));
            Assert.That(job.IsActive, Is.True);
        }

        [Test]
        public void DuplicatePlanOnSameLineIsRejected()
        {
            var t = Setup(stock: 2);
            Plan(t);
            Assert.That(t.Session.TryPlanAmmoFeedDelivery(t.Line, t.Package, out var rejected),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.LineBusy));
            Assert.That(rejected, Is.Null);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs.Count, Is.EqualTo(1));
        }

        [Test]
        public void AnotherLineToOccupiedDestinationIsRejected()
        {
            var t = Setup(stock: 2);
            Plan(t);
            var duplicateRoute = MakeLine("other.line", t.Store.Id, t.Target.Id,
                new[] { new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0) }, 1);
            Assert.That(t.Session.TryPlanAmmoFeedDelivery(duplicateRoute, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.MagazineBusy));
        }

        [Test]
        public void ConcurrentLinesAdvanceAndDeliverByDeterministicKeyOrder()
        {
            var t = Setup(stock: 2, secondTarget: true, speed: 2);
            AmmoFeedDeliveryJob first = Plan(t);
            Assert.That(t.Session.TryPlanAmmoFeedDelivery(t.SecondLine, t.Package, out var second),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(t.Session.LastAmmoFeedPhaseEntries.Count, Is.EqualTo(2));
            Assert.That(t.Session.LastAmmoFeedPhaseEntries[0].JobId, Is.EqualTo(first.JobId));
            Assert.That(t.Session.LastAmmoFeedPhaseEntries[0].Result.Status,
                Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(t.Session.LastAmmoFeedPhaseEntries[1].JobId, Is.EqualTo(second.JobId));
            Assert.That(t.Session.LastAmmoFeedPhaseEntries[1].Result.Status,
                Is.EqualTo(AmmoFeedDeliveryStatus.Progressed));
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.Zero);
            Assert.That(Magazine(t.Target).IsLoaded, Is.True);
            Assert.That(Magazine(t.SecondTarget).IsLoaded, Is.True);
        }

        [Test]
        public void EmptySessionStillAdvancesNormally()
        {
            var t = Setup();
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(t.Session.LastAmmoFeedPhaseEntries, Is.Empty);
            t.Session.ResolveCurrentPhase();
            Assert.That(t.Session.Cycle.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
        }

        [Test]
        public void FeedPhaseEntryUsesResolvedPhaseNotNextPhase()
        {
            var t = Setup();
            Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).TurnNumber, Is.EqualTo(1));
            Assert.That(Sole(t.Session).ActionPhase, Is.EqualTo(1));
            Assert.That(t.Session.Cycle.CurrentActionPhase, Is.EqualTo(2));
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).ActionPhase, Is.EqualTo(2));
            Assert.That(t.Session.Cycle.CurrentActionPhase, Is.Null);
        }

        [Test]
        public void UnknownOrCompletedDeliveryCannotBeCancelled()
        {
            var t = Setup(speed: 2);
            Assert.That(t.Session.TryCancelAmmoFeedDelivery(Guid.NewGuid()), Is.False);
            AmmoFeedDeliveryJob job = Plan(t);
            Confirm(t.Session);
            t.Session.ResolveCurrentPhase();
            t.Session.ResolveCurrentPhase();
            Assert.That(t.Session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(t.Session.TryCancelAmmoFeedDelivery(job.JobId), Is.False);
        }

        [TestCase(0)]
        [TestCase(1024)]
        public void ActiveFeedBaselineWithCancelledHistory(int historyCount)
        {
            const int iterations = 256;
            var t = Setup(stock: 2, secondTarget: true);
            var cancelled = new AmmoFeedDeliveryJob[historyCount];
            for (int i = 0; i < cancelled.Length; i++)
            {
                cancelled[i] = Plan(t);
                Assert.That(t.Session.TryCancelAmmoFeedDelivery(cancelled[i].JobId), Is.True);
            }
            var active = Plan(t);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs.Single(), Is.SameAs(active));
            Assert.That(t.Session.TryPlanAmmoFeedDelivery(t.Line, t.Package, out _),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.LineBusy));

            var watch = System.Diagnostics.Stopwatch.StartNew();
            int visibleCount = 0;
            for (int i = 0; i < iterations; i++)
                visibleCount += t.Session.ActiveAmmoFeedDeliveryJobs.Count;
            watch.Stop();
            double queryMs = watch.Elapsed.TotalMilliseconds;
            Assert.That(visibleCount, Is.EqualTo(iterations));

            watch.Restart();
            int busyCount = 0;
            for (int i = 0; i < iterations; i++)
            {
                var reason = t.Session.TryPlanAmmoFeedDelivery(t.Line, t.Package, out var rejected);
                if (reason == AmmoFeedDeliveryStartFailureReason.LineBusy && rejected == null)
                    busyCount++;
            }
            watch.Stop();
            double busyMs = watch.Elapsed.TotalMilliseconds;
            Assert.That(busyCount, Is.EqualTo(iterations));

            // A second line can still reserve the other package and release it.
            Assert.That(t.Session.TryPlanAmmoFeedDelivery(t.SecondLine, t.Package, out var second),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
            Assert.That(t.Session.TryCancelAmmoFeedDelivery(second.JobId), Is.True);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs.Single(), Is.SameAs(active));
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(2));
            Assert.That(t.Session.TryCancelAmmoFeedDelivery(Guid.NewGuid()), Is.False);
            foreach (var job in cancelled)
            {
                Assert.That(job.IsCancelled, Is.True);
                Assert.That(t.Session.TryCancelAmmoFeedDelivery(job.JobId), Is.False);
            }

            Confirm(t.Session);
            watch.Restart();
            t.Session.ResolveCurrentPhase();
            watch.Stop();
            double firstPhaseMs = watch.Elapsed.TotalMilliseconds;
            Assert.That(Sole(t.Session).JobId, Is.EqualTo(active.JobId));
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Progressed));
            Assert.That(Magazine(t.Target).IsLoaded, Is.False);
            t.Session.ResolveCurrentPhase();
            Assert.That(Sole(t.Session).JobId, Is.EqualTo(active.JobId));
            Assert.That(Sole(t.Session).Result.Status, Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
            Assert.That(active.IsDelivered, Is.True);
            Assert.That(t.Session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
            Assert.That(t.Store.AmmoStorage.GetFullPackageCount(t.Package.Id), Is.EqualTo(1));
            Assert.That(Magazine(t.Target).RemainingRounds, Is.EqualTo(2000));
            Assert.That(Magazine(t.SecondTarget).IsLoaded, Is.False);
            TestContext.WriteLine($"R22.10.9 history={historyCount} active=1 iterations={iterations} " +
                $"queryMs={queryMs:F3} busyMs={busyMs:F3} firstPhaseMs={firstPhaseMs:F3}");
        }

        private static AmmoFeedPhaseEntry Sole(BastionTurnSession session)
        {
            Assert.That(session.LastAmmoFeedPhaseEntries.Count, Is.EqualTo(1));
            return session.LastAmmoFeedPhaseEntries[0];
        }

        private static void Confirm(BastionTurnSession session) =>
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

        private static void FinishTurn(BastionTurnSession session)
        {
            Confirm(session);
            session.ResolveCurrentPhase();
            session.ResolveCurrentPhase();
        }

        private static AmmoFeedDeliveryJob Plan(SetupData t)
        {
            var result = t.Session.TryPlanAmmoFeedDelivery(t.Line, t.Package, out var job);
            Assert.That(result, Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
            Assert.That(job, Is.Not.Null);
            return job;
        }

        private static WeaponMagazineState Magazine(ModuleInstance module)
        {
            Assert.That(module.TryGetWeaponMount("main", out WeaponMountState mount), Is.True);
            return mount.Magazine;
        }

        private sealed class SetupData
        {
            public BastionTurnSession Session;
            public ModuleInstance Store;
            public ModuleInstance Target;
            public ModuleInstance SecondTarget;
            public AmmoPackageDefinition Package;
            public AmmoFeedLineState Line;
            public AmmoFeedLineState SecondLine;
        }

        private static SetupData Setup(
            int stock = 1,
            int speed = 1,
            bool longRoute = false,
            bool secondTarget = false)
        {
            var bastion = new Bastion("automatic-ammo-feed", 8, 2);
            var catalog = InitialModuleDefinitions.CreateCatalog();
            ModuleDefinition stockDef = catalog.GetRequired(ModuleDefinitionIds.StandardAmmoStorage);
            ModuleDefinition ordinary = catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var storage = bastion.TryInstallModule(stockDef, new GridPosition(0, 0));
            var middle = bastion.TryInstallModule(ordinary, new GridPosition(2, 0));
            Assert.That(storage.IsSuccess && middle.IsSuccess, Is.True);

            if (longRoute)
                Assert.That(bastion.TryInstallModule(ordinary, new GridPosition(3, 0)).IsSuccess, Is.True);

            var target = bastion.TryInstallModule(WeaponModule(),
                new GridPosition(longRoute ? 4 : 3, 0));
            Assert.That(target.IsSuccess, Is.True);

            ModuleInstance second = null;
            if (secondTarget)
            {
                Assert.That(longRoute, Is.False);
                var placed = bastion.TryInstallModule(WeaponModule(), new GridPosition(4, 0));
                Assert.That(placed.IsSuccess, Is.True);
                second = placed.Module;
            }

            var package = MakePackage();
            if (stock > 0)
                Assert.That(storage.Module.AmmoStorage.TryStoreFullPackages(package, stock), Is.True);

            GridPosition[] route = longRoute
                ? new[] { new GridPosition(1, 0), new GridPosition(2, 0),
                    new GridPosition(3, 0), new GridPosition(4, 0) }
                : new[] { new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0) };

            var result = new SetupData
            {
                Store = storage.Module,
                Target = target.Module,
                SecondTarget = second,
                Package = package,
                Line = MakeLine("line.first", storage.Module.Id, target.Module.Id, route, speed),
                SecondLine = second == null ? null : MakeLine("line.second", storage.Module.Id,
                    second.Id, new[] { new GridPosition(1, 0), new GridPosition(2, 0),
                        new GridPosition(3, 0), new GridPosition(4, 0) }, speed),
                Session = new BastionTurnSession(
                    bastion, InitialBrigadeWorkProfiles.CreateCatalog())
            };
            return result;
        }

        private static AmmoFeedLineState MakeLine(
            string key, Guid sourceId, Guid destId, GridPosition[] cells, int speed) =>
            new AmmoFeedLineState(new AmmoFeedLineDefinition(
                key, sourceId, destId, "main", cells, speed, 2));

        private static AmmoPackageDefinition MakePackage()
        {
            var ammo = new AmmunitionDefinition("ammo.belt", "caliber.belt", 0.003m, 12, 1);
            return new AmmoPackageDefinition("box.belt.2000", ammo, 2000, 8,
                fullPackageMassGrams: 28000, fullPackageCost: 2200,
                feedFormatId: "belt-box");
        }

        private static ModuleDefinition WeaponModule()
        {
            ModuleDefinition source = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);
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
    }
}
