using System;
using System.Collections.Generic;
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
    public sealed class AmmoFeedLineTests
    {
        [Test]
        public void LineConnectsInstalledStorageToCompatibleWeapon()
        {
            var test = Setup();
            AmmoFeedLineAssessment result = Assess(test);
            Assert.That(result.IsAllowed, Is.True);
            Assert.That(result.DeliveryPhases, Is.EqualTo(2));
            Assert.That(test.Line.Definition.LengthCells, Is.EqualTo(2));
        }

        [Test]
        public void HigherSpeedReducesDeliveryTime()
        {
            var test = Setup(speed: 2);
            Assert.That(Assess(test).DeliveryPhases, Is.EqualTo(1));
        }

        [Test]
        public void TravelTimeRoundsUpToWholeActionPhases()
        {
            var test = Setup(vertical: true, speed: 2);
            Assert.That(test.Line.Definition.LengthCells, Is.EqualTo(3));
            Assert.That(Assess(test).DeliveryPhases, Is.EqualTo(2));
        }

        [Test]
        public void OneDeckChangeCountsAsOneGridStep()
        {
            var test = Setup(vertical: true);
            Assert.That(Assess(test).DeliveryPhases, Is.EqualTo(3));
            Assert.That(test.Line.Definition.RouteCells[1], Is.EqualTo(new GridPosition(2, 0)));
            Assert.That(test.Line.Definition.RouteCells[2], Is.EqualTo(new GridPosition(2, 1)));
        }

        [Test]
        public void BrokenLineRejectsWithoutWithdrawingAnyAmmunition()
        {
            var test = Setup();
            Assert.That(test.Line.TryDamage(), Is.True);
            AssertFailure(test, AmmoFeedLineFailureReason.LineDamaged);
            Assert.That(test.Store.AmmoStorage.GetFullPackageCount(test.Package.Id), Is.EqualTo(1));
            Assert.That(GetMagazine(test.Destination).IsLoaded, Is.False);
        }

        [Test]
        public void RepairConsumesTwoAuthorizedPhasesAndRestoresAvailability()
        {
            var test = Setup();
            test.Line.TryDamage();
            Assert.That(test.Line.RemainingRepairWorkPhases, Is.EqualTo(2));
            Assert.That(test.Line.TryApplyRepairWorkPhase(), Is.True);
            Assert.That(test.Line.RemainingRepairWorkPhases, Is.EqualTo(1));
            AssertFailure(test, AmmoFeedLineFailureReason.LineDamaged);
            Assert.That(test.Line.TryApplyRepairWorkPhase(), Is.True);
            Assert.That(test.Line.IsOperational, Is.True);
            Assert.That(test.Line.RemainingRepairWorkPhases, Is.Zero);
            Assert.That(Assess(test).IsAllowed, Is.True);
        }

        [Test]
        public void RepairCannotAdvanceOnOperationalLine()
        {
            var test = Setup();
            Assert.That(test.Line.TryApplyRepairWorkPhase(), Is.False);
            Assert.That(test.Line.RemainingRepairWorkPhases, Is.Zero);
        }

        [Test]
        public void DamageAlreadyDamagedLineDoesNotResetRepairProgress()
        {
            var test = Setup();
            Assert.That(test.Line.TryDamage(), Is.True);
            test.Line.TryApplyRepairWorkPhase();
            Assert.That(test.Line.TryDamage(), Is.False);
            Assert.That(test.Line.RemainingRepairWorkPhases, Is.EqualTo(1));
        }

        [Test]
        public void RepairedLineCanBeDamagedAgain()
        {
            var test = Setup();
            test.Line.TryDamage();
            test.Line.TryApplyRepairWorkPhase();
            test.Line.TryApplyRepairWorkPhase();
            Assert.That(test.Line.TryDamage(), Is.True);
            Assert.That(test.Line.RemainingRepairWorkPhases, Is.EqualTo(2));
        }

        [Test]
        public void MissingFullPackageBlocksDelivery()
        {
            var test = Setup();
            Assert.That(test.Store.AmmoStorage.TryWithdrawFullPackages(test.Package.Id, 1), Is.True);
            AssertFailure(test, AmmoFeedLineFailureReason.PackageUnavailable);
        }

        [Test]
        public void SamePackageIdWithDifferentDefinitionIsRejected()
        {
            var test = Setup();
            AmmoPackageDefinition another = Package();
            Assert.That(AmmoFeedLineAssessor.Assess(test.Grid, test.Line, another).FailureReason,
                Is.EqualTo(AmmoFeedLineFailureReason.PackageDefinitionMismatch));
        }

        [Test]
        public void InstalledMagazineCannotReceiveSecondBox()
        {
            var test = Setup();
            Assert.That(GetMagazine(test.Destination).TryInstallFullPackage(test.Package), Is.True);
            AssertFailure(test, AmmoFeedLineFailureReason.DestinationCannotAcceptPackage);
        }

        [Test]
        public void EnergyOnlyMountCannotReceiveAmmoLine()
        {
            var test = Setup(destinationHasMagazine: false);
            AssertFailure(test, AmmoFeedLineFailureReason.DestinationHasNoMagazine);
        }

        [Test]
        public void RemovedIntermediateCompartmentBreaksRoute()
        {
            var test = Setup();
            Assert.That(test.Grid.TryRemoveModule(test.Middle.Id, out _), Is.True);
            AssertFailure(test, AmmoFeedLineFailureReason.RouteCrossesMissingModule);
        }

        [Test]
        public void MissingSourceOrDestinationIsReported()
        {
            var sourceGone = Setup();
            Assert.That(sourceGone.Grid.TryRemoveModule(sourceGone.Store.Id, out _), Is.True);
            AssertFailure(sourceGone, AmmoFeedLineFailureReason.SourceModuleMissing);
            var targetGone = Setup();
            Assert.That(targetGone.Grid.TryRemoveModule(targetGone.Destination.Id, out _), Is.True);
            AssertFailure(targetGone, AmmoFeedLineFailureReason.DestinationModuleMissing);
        }

        [Test]
        public void RouteEndpointsMustBelongToTheirModules()
        {
            var test = Setup();
            var wrongStart = NewLine(test.Store.Id, test.Destination.Id,
                new[] { new GridPosition(2, 0), new GridPosition(3, 0) });
            Assert.That(AmmoFeedLineAssessor.Assess(test.Grid, wrongStart, test.Package).FailureReason,
                Is.EqualTo(AmmoFeedLineFailureReason.RouteStartNotInSource));
            var wrongEnd = NewLine(test.Store.Id, test.Destination.Id,
                new[] { new GridPosition(1, 0), new GridPosition(2, 0) });
            Assert.That(AmmoFeedLineAssessor.Assess(test.Grid, wrongEnd, test.Package).FailureReason,
                Is.EqualTo(AmmoFeedLineFailureReason.RouteEndNotInDestination));
        }

        [Test]
        public void RouteRejectsDiagonalAndSkippedCells()
        {
            var test = Setup();
            Assert.Throws<ArgumentException>(() => NewLine(test.Store.Id, test.Destination.Id,
                new[] { new GridPosition(1, 0), new GridPosition(2, 1) }));
            Assert.Throws<ArgumentException>(() => NewLine(test.Store.Id, test.Destination.Id,
                new[] { new GridPosition(1, 0), new GridPosition(3, 0) }));
        }

        [Test]
        public void RouteCannotVisitSameCellTwice()
        {
            var test = Setup();
            Assert.Throws<ArgumentException>(() => NewLine(test.Store.Id, test.Destination.Id,
                new[] { new GridPosition(1, 0), new GridPosition(2, 0),
                    new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0) }));
        }

        [Test]
        public void InvalidDefinitionParametersAreRejected()
        {
            var test = Setup();
            Assert.Throws<ArgumentOutOfRangeException>(() => NewLine(test.Store.Id, test.Destination.Id,
                Route(), speed: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => NewLine(test.Store.Id, test.Destination.Id,
                Route(), repair: 0));
            Assert.Throws<ArgumentException>(() => NewLine(test.Store.Id, test.Store.Id, Route()));
            Assert.Throws<ArgumentException>(() => NewLine(Guid.Empty, test.Destination.Id, Route()));
            Assert.Throws<ArgumentException>(() => NewLine(test.Store.Id, test.Destination.Id,
                new[] { new GridPosition(0, 0) }));
            Assert.Throws<ArgumentNullException>(() => NewLine(test.Store.Id, test.Destination.Id, null));
        }

        [Test]
        public void RouteIsDefensivelyCopiedAndExposedReadOnly()
        {
            var test = Setup();
            GridPosition[] route = Route();
            AmmoFeedLineState line = NewLine(test.Store.Id, test.Destination.Id, route);
            route[0] = new GridPosition(99, 99);
            Assert.That(line.Definition.RouteCells[0], Is.EqualTo(new GridPosition(1, 0)));
            Assert.Throws<NotSupportedException>(() =>
                ((IList<GridPosition>)line.Definition.RouteCells)[0] = new GridPosition(4, 4));
        }

        [Test]
        public void AssessmentIsReadOnlyAndDoesNotDeliverPackageImmediately()
        {
            var test = Setup();
            for (int i = 0; i < 3; i++)
                Assert.That(Assess(test).IsAllowed, Is.True);
            Assert.That(test.Store.AmmoStorage.GetFullPackageCount(test.Package.Id), Is.EqualTo(1));
            Assert.That(GetMagazine(test.Destination).IsLoaded, Is.False);
            Assert.That(test.Line.IsOperational, Is.True);
        }

        [Test]
        public void NullArgumentsAreRejected()
        {
            var test = Setup();
            Assert.Throws<ArgumentNullException>(() => AmmoFeedLineAssessor.Assess(null, test.Line, test.Package));
            Assert.Throws<ArgumentNullException>(() => AmmoFeedLineAssessor.Assess(test.Grid, null, test.Package));
            Assert.Throws<ArgumentNullException>(() => AmmoFeedLineAssessor.Assess(test.Grid, test.Line, null));
            Assert.Throws<ArgumentNullException>(() => new AmmoFeedLineState(null));
        }

        private static void AssertFailure(
            (BastionGrid Grid, ModuleInstance Store, ModuleInstance Middle,
                ModuleInstance Destination, AmmoPackageDefinition Package, AmmoFeedLineState Line) test,
            AmmoFeedLineFailureReason reason)
        {
            AmmoFeedLineAssessment result = Assess(test);
            Assert.That(result.IsAllowed, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(reason));
            Assert.That(result.DeliveryPhases, Is.Zero);
        }

        private static AmmoFeedLineAssessment Assess(
            (BastionGrid Grid, ModuleInstance Store, ModuleInstance Middle,
                ModuleInstance Destination, AmmoPackageDefinition Package, AmmoFeedLineState Line) test) =>
            AmmoFeedLineAssessor.Assess(test.Grid, test.Line, test.Package);

        private static WeaponMagazineState GetMagazine(ModuleInstance module)
        {
            Assert.That(module.TryGetWeaponMount("main", out WeaponMountState mount), Is.True);
            return mount.Magazine;
        }

        private static GridPosition[] Route() => new[]
        {
            new GridPosition(1, 0), new GridPosition(2, 0), new GridPosition(3, 0)
        };

        private static AmmoFeedLineState NewLine(Guid source, Guid destination,
            IEnumerable<GridPosition> cells, int speed = 1, int repair = 2) =>
            new AmmoFeedLineState(new AmmoFeedLineDefinition(
                "line.main", source, destination, "main", cells, speed, repair));

        private static AmmoPackageDefinition Package()
        {
            var ammo = new AmmunitionDefinition("ammo.belt", "caliber.belt", 0.003m, 12, 1);
            return new AmmoPackageDefinition("box.belt.2000", ammo, 2000, 8,
                fullPackageMassGrams: 28000, fullPackageCost: 2200,
                feedFormatId: "belt-box");
        }

        private static ModuleDefinition DestinationDefinition(bool withMagazine)
        {
            ModuleDefinition source = InitialModuleDefinitions.CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var mount = new WeaponMountFeatureDefinition(
                "main", "weapon.test-line", WeaponDeliveryMode.DirectProjectile,
                requiredGunners: 2, preparationPhases: 0, aimingPhases: 0,
                reloadPhases: 2, cooldownPhases: 0, energyPerShot: withMagazine ? 0 : 100,
                magazine: withMagazine ? new WeaponMagazineDefinition(
                    "caliber.belt", "belt-box", 2000, 100) : null);
            return new ModuleDefinition("module.feed-target", "module.feed-target",
                source.Category, source.Type, source.Size, source.MassKg,
                source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration,
                source.CrewRequirement, new IModuleFeatureDefinition[] { mount });
        }

        private static (BastionGrid Grid, ModuleInstance Store, ModuleInstance Middle,
            ModuleInstance Destination, AmmoPackageDefinition Package, AmmoFeedLineState Line)
            Setup(bool vertical = false, int speed = 1, bool destinationHasMagazine = true)
        {
            var grid = new BastionGrid(6, 2);
            ModuleDefinitionCatalog catalog = InitialModuleDefinitions.CreateCatalog();
            var storePlacement = grid.TryPlaceModule(
                catalog.GetRequired(ModuleDefinitionIds.StandardAmmoStorage), new GridPosition(0, 0));
            Assert.That(storePlacement.IsSuccess, Is.True);
            var middlePlacement = grid.TryPlaceModule(
                catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom), new GridPosition(2, 0));
            Assert.That(middlePlacement.IsSuccess, Is.True);
            if (vertical)
            {
                var upper = grid.TryPlaceModule(
                    catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom), new GridPosition(2, 1));
                Assert.That(upper.IsSuccess, Is.True);
            }
            var targetPlacement = grid.TryPlaceModule(
                DestinationDefinition(destinationHasMagazine), new GridPosition(3, vertical ? 1 : 0));
            Assert.That(targetPlacement.IsSuccess, Is.True);

            var package = Package();
            Assert.That(storePlacement.Module.AmmoStorage.TryStoreFullPackages(package, 1), Is.True);

            GridPosition[] path = vertical
                ? new[] { new GridPosition(1, 0), new GridPosition(2, 0),
                    new GridPosition(2, 1), new GridPosition(3, 1) }
                : Route();
            var line = NewLine(storePlacement.Module.Id, targetPlacement.Module.Id,
                path, speed);
            return (grid, storePlacement.Module, middlePlacement.Module,
                targetPlacement.Module, package, line);
        }
    }
}
