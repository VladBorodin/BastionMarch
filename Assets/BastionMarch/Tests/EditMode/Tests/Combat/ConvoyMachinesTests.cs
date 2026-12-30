using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ConvoyMachinesTests
    {
        [TestCase(MarchChassis.Tracked, ModuleDefinitionIds.TrackedMachineRoom, 1, 1200, 20, 40)]
        [TestCase(MarchChassis.Wheeled, ModuleDefinitionIds.WheeledMachineRoom, 1, 900, 16, 37)]
        [TestCase(MarchChassis.Walking, ModuleDefinitionIds.WalkingMachineRoom, 2, 900, 24, 48)]
        [TestCase(MarchChassis.Gravity, ModuleDefinitionIds.GravityMachineRoom, 2, 900, 36, 66)]
        public void TrainingVehicleHasThreeStaffedDrivesAndARealPowerAndMassBudget(
            MarchChassis chassis, string id, int width, int hp, int rate, int withdrawal)
        {
            var b = FirstMarchBattery.Create(chassis);
            var hull = b.Hull;
            Assert.That((b.Chassis, b.Convoy, hull.Width, hull.DeckCount, hull.CompartmentCount),
                Is.EqualTo((chassis, false, 16, 4, 50L)));
            Assert.That(FirstMarchCatalog.RolesFor(chassis).Single(r => r.Role == FirstMarchRole.Drive).DefinitionId,
                Is.EqualTo(id));
            Assert.That(b.Assess().CanMarch, Is.False);
            _ = new FirstMarchCrew(b);
            var report = b.Assess();
            Assert.That(report.CanMarch && report.CanCommunicate && report.CanFire && report.CanSustainFire, Is.True);
            Assert.That((report.Personnel, report.AirCapacity), Is.EqualTo((34, 48)));
            Assert.That(report.Design.Power.TotalGrantedDemand, Is.EqualTo(width == 1 ? 62 : 58));
            Assert.That(report.Design.Power.HasLoadShedding, Is.False);
            Assert.That(b.LoadedMassKg, Is.EqualTo(width == 1 ? 235000 : 234000));
            Assert.That(hull.CalculateDesignStatistics().TotalMassKg, Is.EqualTo(b.LoadedMassKg - 10000));
            Assert.That(report.Design.Load.GrossMassKg, Is.EqualTo(b.LoadedMassKg));
            Assert.That(report.Design.Load.CanCarryNow, Is.True);
            Assert.That(report.AvailableHorsePower, Is.EqualTo(3 * hp));
            Assert.That(report.Design.Propulsion.ConnectedHorsePower, Is.EqualTo(3 * hp));
            // Preserve the original case names and verify the exact change
            // from the previous drive at both full and emergency throttle.
            if (chassis == MarchChassis.Walking)
            {
                rate *= 2;
                withdrawal += 4;
            }
            Assert.That((b.FuelUnits, b.GeneratorFuel, b.FuelPerDrive, b.FuelPerTurn, b.WithdrawalFuelPerTurn),
                Is.EqualTo((18000, 30, rate, 30 + rate * 3, withdrawal)));

            Assert.That(b.Drives.Select(d => d.Position.X), Is.EqualTo(new[] { 2, 8, width == 1 ? 12 : 11 }));
            Assert.That(hull.ExteriorAttachments.Count(a => a.Kind.IsRunningGear()), Is.EqualTo(3));
            foreach (var drive in b.Drives)
            {
                Assert.That(drive.Definition.Id, Is.EqualTo(id));
                Assert.That(drive.Definition.Size, Is.EqualTo(new GridSize(width, 1)));
                Assert.That(drive.WorkingBrigadeIds.Count, Is.EqualTo(1));
                var motor = drive.Definition.GetFeatures<PropulsionFeatureDefinition>().Single();
                Assert.That((motor.HorsePower, motor.FuelConsumptionPerTurn), Is.EqualTo((hp, rate)));
                Assert.That(report.DriveHorsePower(drive), Is.EqualTo(hp));
                var assembly = hull.ExteriorAttachments.Single(a => a.SocketBinding?.ModuleId == drive.Id);
                Assert.That(assembly.Kind, Is.EqualTo(motor.RunningGear.Kind));
                Assert.That(assembly.SocketBinding.Face.Cell, Is.EqualTo(drive.Position));
                Assert.That(assembly.ContactBounds.Single().MinDeck, Is.EqualTo(-ConvoyMobility.Clearance(chassis) / 2));
            }

            foreach (var post in hull.Modules.Where(m => m != b.Shaft && m != b.Headquarters))
                Assert.That(hull.FindModuleRoute(b.Headquarters.Id, post.Id).IsSuccess, Is.True, post.Definition.Id);
            Assert.That(hull.Modules.Count(m => m.Definition.Id == ModuleDefinitionIds.StandardCrewQuarters),
                Is.EqualTo(width == 1 ? 4 : 2));
            Assert.That(b.Automation.Position, Is.EqualTo(new GridPosition(width == 1 ? 11 : 10, 0)));
            Assert.That(b.Shops.Position, Is.EqualTo(width == 1 ? new GridPosition(3, 0) : new GridPosition(5, 2)));
        }

        [TestCase(MarchChassis.Tracked)]
        [TestCase(MarchChassis.Wheeled)]
        [TestCase(MarchChassis.Walking)]
        [TestCase(MarchChassis.Gravity)]
        public void RemovingAMotorChangesFuelAndTractionExactlyOnceAndRestoresItsCrew(MarchChassis chassis)
        {
            var b = FirstMarchBattery.Create(chassis);
            var crew = new FirstMarchCrew(b);
            int full = b.FuelPerTurn, mass = b.LoadedMassKg;
            Assert.That(b.TryConsumeFuel(full), Is.True);
            foreach (var drive in b.Drives)
            {
                var cell = new GridPosition(drive.Position.X + drive.Definition.Size.Width - 1, 0);
                var mechanics = drive.WorkingBrigadeIds.Single();
                var before = b.Assess();
                Assert.That(b.TryRemove(cell), Is.True);
                crew.Refresh();
                var cut = b.Assess();
                Assert.That(cut.DriveHorsePower(drive), Is.Zero);
                Assert.That(before.DriveHorsePower(drive), Is.Positive);
                Assert.That(cut.AvailableHorsePower, Is.EqualTo(before.AvailableHorsePower - before.DriveHorsePower(drive)));
                Assert.That(cut.CanMarch, Is.EqualTo(chassis == MarchChassis.Tracked));
                Assert.That((b.LoadedMassKg, b.FuelPerTurn, cut.FuelPerPhase),
                    Is.EqualTo((mass, full - b.FuelPerDrive, full - b.FuelPerDrive)));
                Assert.That(b.Hull.ExteriorAttachments.Count(a => a.Kind.IsRunningGear()), Is.EqualTo(2));
                Assert.That(b.TryRestore(cell), Is.True);
                crew.Refresh();
                var replacement = b.Drives.Single(d => d.Position == drive.Position);
                Assert.That(replacement.Id, Is.Not.EqualTo(drive.Id));
                Assert.That(replacement.WorkingBrigadeIds.Single(), Is.EqualTo(mechanics));
                Assert.That(b.Hull.ExteriorAttachments.Any(a => a.SocketBinding?.ModuleId == replacement.Id), Is.True);
                Assert.That(b.Assess().CanMarch, Is.True);
                Assert.That((b.FuelPerTurn, b.FuelUnits), Is.EqualTo((full, 18000 - full)));
            }
        }

        [TestCase(MarchChassis.Tracked, false, 245000, 65)]
        [TestCase(MarchChassis.Wheeled, true, 245000, 70)]
        [TestCase(MarchChassis.Walking, false, 244000, 61)]
        [TestCase(MarchChassis.Gravity, true, 244000, 66)]
        public void ConvoyKitStaysOnBoardAndARepairedDriveCanCarryIt(MarchChassis chassis, bool remote,
            int mass, int power)
        {
            var b = FirstMarchBattery.Create(chassis, convoy: true);
            var crew = new FirstMarchCrew(b);
            var ready = b.Assess();
            Assert.That(b.Convoy, Is.True);
            Assert.That((b.RemoteTurret, b.LoadedMassKg), Is.EqualTo((remote, mass)));
            Assert.That(ready.Design.Power.TotalGrantedDemand, Is.EqualTo(power));
            Assert.That(ready.CanMarch && ready.Automatic && ready.CanFire && ready.CanSustainFire, Is.True);
            Assert.That(b.TurretPost.WorkingBrigadeIds.Count, Is.EqualTo(remote ? 0 : 1));
            Assert.That(b.Gun.WorkingBrigadeIds.Count, Is.EqualTo(remote ? 1 : 0));
            Assert.That(b.TryRemove(b.TurretPost.Position) || b.TryRemove(b.Drives[0].Position), Is.False);
            Assert.That(b.Hull.FindModuleRoute(b.Radio.Id, b.FirePump.Id).IsSuccess, Is.True);

            var drive = b.Drives[0];
            Assert.That(crew.TryDamage(drive), Is.True);
            var outOfService = crew.Assess();
            Assert.That(outOfService.DriveHorsePower(drive), Is.Zero);
            Assert.That(outOfService.CanMarch, Is.False);
            crew.AdvancePhase();
            crew.AdvancePhase();
            var patched = crew.Assess();
            Assert.That(crew.IsPatched(drive) && patched.CanMarch, Is.True);
            Assert.That(patched.DriveHorsePower(drive), Is.GreaterThan(0).And.LessThan(ready.DriveHorsePower(drive)));
            Assert.That(patched.AvailableHorsePower, Is.EqualTo(b.Drives.Sum(patched.DriveHorsePower)));
            Assert.That(patched.AvailableHorsePower * FirstMarchBattery.KilogramsPerHorsePower,
                Is.GreaterThanOrEqualTo(mass));
            Assert.That(b.FuelUnits, Is.EqualTo(18000));
        }

        [Test]
        public void EveryMixedPairIsAConstructionFaultEvenWithBothAssembliesConnected()
        {
            var catalog = GameModuleDefinitions.CreateCatalog();
            var drives = catalog.All.Where(d => d.TryGetFeature<PropulsionFeatureDefinition>(out var motor)
                && motor.RunningGear != null).ToArray();
            Assert.That(drives.Length, Is.EqualTo(4));
            foreach (var left in drives)
            foreach (var right in drives)
            {
                var hull = new Bastion("pair", 4, 1);
                var first = hull.TryInstallModule(left, new GridPosition(0, 0)).Module;
                var second = hull.TryInstallModule(right, new GridPosition(2, 0)).Module;
                bool mixed = left.Id != right.Id;
                var draft = BastionDesignValidator.Assess(hull);
                Assert.That(draft.Issues.Any(i => i.Code == BastionDesignIssueCode.MixedRunningGear), Is.EqualTo(mixed));
                Attach(hull, first);
                Attach(hull, second);
                var report = BastionDesignValidator.Assess(hull);
                Assert.That(report.CanApply, Is.EqualTo(!mixed), left.Id + "/" + right.Id);
                if (!mixed) continue;
                var fault = report.Issues.Single(i => i.Severity == BastionDesignSeverity.Construction);
                Assert.That(fault.Code, Is.EqualTo(BastionDesignIssueCode.MixedRunningGear));
                Assert.That(fault.ModuleId, Is.EqualTo(second.Id));
                Assert.That(fault.Cell, Is.EqualTo(second.Position));
            }
        }

        private static void Attach(Bastion hull, ModuleInstance drive)
        {
            var motor = drive.Definition.GetFeatures<PropulsionFeatureDefinition>().Single();
            var socket = drive.Definition.GetFeatures<ExteriorSocketFeatureDefinition>().Single();
            int x = drive.Position.X;
            var face = new BastionHullFace(drive.Position, GridDirection.Down);
            var bounds = new[] { new BastionAttachmentLocalBounds(x, -1, x + 1, 0) };
            Assert.That(hull.TryInstallExteriorAttachment(new BastionExteriorAttachment(Guid.NewGuid(),
                new[] { face }, bounds, Array.Empty<BastionAttachmentLocalBounds>(), bounds,
                new BastionExteriorSocketBinding(drive.Id, socket.SocketKey, face), motor.RunningGear.Kind)), Is.True);
        }

        [Test]
        public void LocalDriveTuningLeavesTheConstructionCatalogAndUntypedLegacyEnginesIntact()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => FirstMarchBattery.Create((MarchChassis)99));
            var original = GameModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.GravityMachineRoom);
            var trial = FirstMarchCatalog.Create().GetRequired(original.Id);
            Assert.That(original.MassKg, Is.EqualTo(36000));
            Assert.That(trial.MassKg, Is.EqualTo(24000));
            Assert.That(original.GetFeatures<PropulsionFeatureDefinition>().Single().FuelConsumptionPerTurn, Is.EqualTo(20));
            var legacy = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var hull = new Bastion("legacy", 3, 1);
            Assert.That(hull.TryInstallModule(legacy, new GridPosition(0, 0)).IsSuccess, Is.True);
            var installed = hull.TryInstallModule(trial, new GridPosition(1, 0)).Module;
            Attach(hull, installed);
            var catalog = new ModuleDefinitionCatalog(new[] { legacy, trial });
            Assert.That(BastionDesignValidator.Assess(hull, catalog: catalog).CanApply, Is.True);
        }
    }
}
