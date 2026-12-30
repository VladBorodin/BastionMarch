using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class FirstMarchReadinessTests
    {
        private static FirstMarchBattery Staffed()
        {
            var battery = FirstMarchBattery.Create();
            _ = new FirstMarchCrew(battery);
            return battery;
        }

        [Test]
        public void PreviewSeparatesPowerAirTractionAndFireWithoutSpendingAnything()
        {
            var b = Staffed();
            int stock = b.Store.AmmoStorage.GetFullPackageCount(b.Package.Id);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var report = b.Assess();
                Assert.That(report.CanMarch && report.Design.CanDeploy && report.CanCommunicate, Is.True);
                Assert.That(report.CanFire && report.Automatic && report.CanSustainFire, Is.True);
                Assert.That((report.AirCapacity, report.Personnel), Is.EqualTo((48, 34)));
                Assert.That(report.AvailableHorsePower, Is.EqualTo(3600m));
                Assert.That(report.Design.Power.GrossPowerGeneration, Is.EqualTo(80));
                Assert.That(report.Design.Power.TotalGrantedDemand, Is.EqualTo(62));
                Assert.That(report.Design.Power.PowerReserve, Is.EqualTo(18));
                Assert.That((b.FuelUnits, b.FuelPerTurn), Is.EqualTo((18000, 90)));
                Assert.That(b.Store.AmmoStorage.GetFullPackageCount(b.Package.Id), Is.EqualTo(stock));
            }
        }

        [Test]
        public void FuelBalanceIsIndependentOfElectricalFailuresAndCannotGoNegative()
        {
            var b = Staffed();
            b.Generator.SetPowerMode(ModulePowerMode.Offline);
            var unpowered = b.Assess();
            Assert.That(unpowered.HasFuel, Is.True);
            Assert.That(unpowered.HasPower || unpowered.HasAir || unpowered.CanMarch, Is.False);
            b.Generator.SetPowerMode(ModulePowerMode.Active);
            Assert.That(b.TryConsumeFuel(0) || b.TryConsumeFuel(-1) || b.TryConsumeFuel(18001), Is.False);
            Assert.That(b.TryConsumeFuel(17910), Is.True);
            Assert.That(b.Assess().CanMarch, Is.True);
            Assert.That(b.TryConsumeFuel(90), Is.True);
            Assert.That(b.TryConsumeFuel(1), Is.False);
            var empty = b.Assess();
            Assert.That(empty.HasFuel || empty.HasPower || empty.CanMarch, Is.False);
            Assert.That(b.FuelUnits, Is.Zero);
        }

        [Test]
        public void WorkingTheHelmAndIssuingCommandsAreSeparateRequirements()
        {
            var b = Staffed();
            var driver = b.Helm.WorkingBrigadeIds.Single();
            Assert.That(b.Hull.TryStopBrigadeWork(driver).IsSuccess, Is.True);
            var noDriver = b.Assess();
            Assert.That(noDriver.CanMarch || noDriver.HasHelm, Is.False);
            Assert.That(noDriver.HasCommand && noDriver.CanFire, Is.True);
            Assert.That(b.Hull.TryStartBrigadeWork(driver).IsSuccess, Is.True);
            Assert.That(b.Assess().CanMarch, Is.True);
            b.Headquarters.ApplyDamage(75);
            var critical = b.Assess();
            Assert.That(critical.HasHelm, Is.True);
            Assert.That(critical.HasCommand || critical.CanMarch || critical.CanFire, Is.False);
        }

        [Test]
        public void CriticalDriveIsDisconnectedEvenIfItsCrewStillWorks()
        {
            var b = Staffed();
            b.Drives[0].ApplyDamage(75);
            Assert.That(b.Drives[0].WorkingBrigadeIds.Count, Is.EqualTo(1));
            Assert.That(b.Assess().AvailableHorsePower, Is.EqualTo(2400m));
            Assert.That(b.Assess().CanMarch, Is.True);
            b.Drives[1].ApplyDamage(75);
            var reduced = b.Assess();
            Assert.That(reduced.AvailableHorsePower, Is.EqualTo(1200m));
            Assert.That(reduced.CanMarch || reduced.HasTraction, Is.False);
            Assert.That(reduced.Design.CanApply, Is.True);
        }

        [Test]
        public void TheRelayCabinetCanSubstituteForGunnersButNeverForAmmunition()
        {
            var b = Staffed();
            var gunner = b.Gun.WorkingBrigadeIds.Single();
            Assert.That(b.Hull.TryStopBrigadeWork(gunner).IsSuccess, Is.True);
            Assert.That(b.Assess().CanFire, Is.True);
            b.Automation.ApplyDamage(75);
            var cut = b.Assess();
            Assert.That(cut.Automatic || cut.CanFire, Is.False);
            Assert.That(cut.CanMarch, Is.True);
            Assert.That(b.Hull.TryStartBrigadeWork(gunner).IsSuccess, Is.True);
            Assert.That(b.Assess().CanFire, Is.True);
            Assert.That(b.Line.TryDamage(), Is.True);
            var manual = b.Assess();
            Assert.That(manual.Automatic || manual.CanSustainFire, Is.False);
            Assert.That(manual.CanFire, Is.True);
            Assert.That(b.Gun.TryGetWeaponMount("projectile", out var gun), Is.True);
            Assert.That(gun.Magazine.TryConsumeRounds(8), Is.True);
            Assert.That(b.Assess().CanFire, Is.False);
            Assert.That(b.Store.AmmoStorage.GetFullPackageCount(b.Package.Id), Is.EqualTo(2));
        }
    }
}
