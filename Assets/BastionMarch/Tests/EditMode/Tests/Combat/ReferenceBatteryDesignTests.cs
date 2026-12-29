using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ReferenceBatteryDesignTests
    {
        [TestCase(false, 8, 13, 74001, 23, 8, 19, 27)]
        [TestCase(true, 10, 15, 110001, 31, 12, 25, 35)]
        public void InstalledEquipmentAndCrewDemandsAreSeparateFromCapacity(bool mobile, int modules,
            int cells, int moduleMass, int active, int minimum, int optimal, int useful)
        {
            var rig = new ReferenceBattery(mobile);
            var hull = rig.Hull;
            var stats = hull.CalculateDesignStatistics();
            Assert.That(hull.CompartmentCount, Is.EqualTo(16));
            Assert.That(stats.ModuleCount, Is.EqualTo(modules));
            Assert.That(stats.OccupiedCellCount, Is.EqualTo(cells));
            Assert.That(stats.TotalMassKg, Is.EqualTo(moduleMass));
            Assert.That(stats.TotalActivePowerConsumption, Is.EqualTo(active));
            var power = hull.PreviewPowerDistribution();
            Assert.That(power.GrossPowerGeneration, Is.EqualTo(40));
            Assert.That(power.TotalGrantedDemand, Is.EqualTo(active));
            Assert.That(power.PowerReserve, Is.EqualTo(40 - active));

            var jobs = hull.CalculateCrewRequirements();
            Assert.That(jobs.MinimumPersonnel, Is.EqualTo(minimum));
            Assert.That(jobs.OptimalPersonnel, Is.EqualTo(optimal));
            Assert.That(jobs.MaximumUsefulPersonnel, Is.EqualTo(useful));
            Assert.That(jobs.Get(WorkType.Gunnery).OptimalPersonnel, Is.EqualTo(6));
            Assert.That(hull.CalculateCrewRosterSummary().TotalPersonnel, Is.Zero);
            var capacity = hull.CalculateCrewCapacity();
            Assert.That(capacity.TotalBerths, Is.EqualTo(8));
            Assert.That(capacity.NominalSupportedPersonnel, Is.EqualTo(12));
            Assert.That(capacity.EmergencySupportedPersonnel, Is.EqualTo(18));
            Assert.That(capacity.VentilationPersonnelCapacity, Is.EqualTo(24));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LosingOneCapacityProviderDoesNotDeleteTheRoster(bool removeVent)
        {
            var rig = new ReferenceBattery();
            rig.Assign(rig.Beam, BrigadeType.Gunner, 1);
            rig.Assign(rig.Gun, BrigadeType.Gunner, 2);
            rig.Assign(rig.Generator, BrigadeType.Engineer, 3);
            rig.Assign(rig.Store, BrigadeType.Logistics, 4);
            var hull = rig.Hull;
            Assert.That(hull.CalculateCrewRosterSummary().TotalPersonnel, Is.EqualTo(12));
            var removed = removeVent ? rig.Vent : rig.Quarters;
            Assert.That(hull.TryRemoveModule(removed.Id, out _), Is.True);
            var capacity = hull.CalculateCrewCapacity();
            Assert.That(capacity.NominalSupportedPersonnel, Is.Zero);
            Assert.That(capacity.EmergencySupportedPersonnel, Is.Zero);
            Assert.That(capacity.VentilationPersonnelCapacity, Is.EqualTo(removeVent ? 0 : 24));
            Assert.That(capacity.NominalAccommodationCapacity, Is.EqualTo(removeVent ? 12 : 0));
            Assert.That(hull.CalculateCrewRosterSummary().TotalPersonnel, Is.EqualTo(12));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RemovingWorkshopPreservesWeaponAccessButRequiresAnotherRouteToRearMotor(bool mobile)
        {
            var rig = new ReferenceBattery(mobile);
            var hull = rig.Hull;
            if (mobile)
                Assert.That(hull.FindModuleRoute(rig.Quarters.Id, rig.Drives[0].Id).IsSuccess, Is.True);
            Assert.That(hull.TryRemoveModule(rig.Shops.Id, out _), Is.True);
            Assert.That(hull.FindModuleRoute(rig.Quarters.Id, rig.Beam.Id).IsSuccess, Is.True);
            Assert.That(hull.FindModuleRoute(rig.Quarters.Id, rig.Gun.Id).IsSuccess, Is.True);
            if (mobile)
            {
                Assert.That(hull.FindModuleRoute(rig.Quarters.Id, rig.Drives[0].Id).IsSuccess, Is.False);
                Assert.That(hull.FindModuleRoute(rig.Quarters.Id, rig.Drives[1].Id).IsSuccess, Is.True);
            }
        }

        [Test]
        public void InstalledTracksNeedStaffedPoweredDrivesAndOneLossHalvesTheMovementLimit()
        {
            var rig = new ReferenceBattery(mobile: true);
            var hull = rig.Hull;
            var profiles = InitialBrigadeWorkProfiles.CreateCatalog();
            BastionPropulsionAssessment Propulsion() => BastionPropulsionAssessment.Calculate(hull, profiles);
            var tracks = hull.ExteriorAttachments.Where(t =>
                t.Kind == BastionExteriorAttachmentKind.TrackedRunningGear).ToArray();
            Assert.That(tracks.Select(t => t.SocketBinding.ModuleId), Is.EquivalentTo(rig.Drives.Select(d => d.Id)));
            Assert.That(Propulsion().InstalledHorsePower, Is.EqualTo(2400));
            Assert.That(Propulsion().CanMove, Is.False);
            for (int i = 0; i < rig.Drives.Length; i++)
            {
                var drive = rig.Drives[i];
                Assert.That(hull.FindModuleRoute(rig.Quarters.Id, drive.Id).IsSuccess, Is.True);
                var crew = rig.Assign(drive, BrigadeType.Mechanic, i + 1, experience: 50);
                Assert.That(hull.TryStartBrigadeWork(crew.Id).IsSuccess, Is.True);
            }
            Assert.That(Propulsion().AvailableHorsePower, Is.EqualTo(2400m));
            rig.Generator.SetPowerMode(ModulePowerMode.Offline);
            hull.ResolvePowerDistribution();
            Assert.That(Propulsion().CanMove, Is.False);
            rig.Generator.SetPowerMode(ModulePowerMode.Active);
            hull.ResolvePowerDistribution();
            Assert.That(Propulsion().MovementRatio, Is.EqualTo(1m));
            rig.Drives[0].ApplyDamage(rig.Drives[0].Definition.MaxDurability);
            Assert.That(Propulsion().AvailableHorsePower, Is.EqualTo(1200m));
            Assert.That(Propulsion().MovementRatio, Is.EqualTo(0.5m));
            rig.Drives[1].ApplyDamage(rig.Drives[1].Definition.MaxDurability);
            Assert.That(Propulsion().CanMove, Is.False);
        }

        [Test]
        public void ADriveCannotBeRemovedOutFromUnderItsTrack()
        {
            var rig = new ReferenceBattery(mobile: true);
            var hull = rig.Hull;
            var motor = rig.Drives[0];
            var left = hull.ExteriorAttachments.Single(item => item.SocketBinding.ModuleId == motor.Id);
            Assert.That(hull.TryRemoveModule(motor.Id, out _), Is.False);
            Assert.That(hull.TryGetModule(motor.Id, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(motor));
            Assert.That(hull.TryRemoveExteriorAttachment(left.Id, out _), Is.True);
            Assert.That(hull.TryRemoveModule(motor.Id, out _), Is.True);
            Assert.That(hull.IsExteriorSocketReserved(rig.Drives[1].Id, "track"), Is.True);
            Assert.That(hull.CalculateDesignStatistics().TotalHorsePower, Is.EqualTo(1200));
        }

        [TestCase("missing-store")]
        [TestCase("damaged-line")]
        [TestCase("wrong-package")]
        public void SupplyFaultCannotCreateAReplacementPackage(string fault)
        {
            var rig = new ReferenceBattery();
            Assert.That(rig.Gun.TryGetWeaponMount("projectile", out var gun), Is.True);
            Assert.That(gun.Magazine.TryConsumeRounds(8), Is.True);
            var package = rig.Package;
            switch (fault)
            {
                case "missing-store":
                    Assert.That(rig.Hull.TryRemoveModule(rig.Store.Id, out _), Is.True);
                    break;
                case "damaged-line":
                    Assert.That(rig.Line.TryDamage(), Is.True);
                    break;
                case "wrong-package":
                    package = new AmmoPackageDefinition("test.reference.wrong", package.Ammunition,
                        8, 8, 8, 0, "test.wrong-feed");
                    Assert.That(rig.Store.AmmoStorage.TryStoreFullPackages(package, 1), Is.True);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(fault));
            }

            var session = new BastionTurnSession(rig.Hull, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.TryPlanAmmoFeedDelivery(rig.Line, package, out var job),
                Is.EqualTo(AmmoFeedDeliveryStartFailureReason.InvalidLine));
            Assert.That(job, Is.Null);
            Assert.That(session.ActiveAmmoFeedDeliveryJobs, Is.Empty);
            Assert.That(gun.Magazine.RemainingRounds, Is.Zero);
            Assert.That(rig.Store.AmmoStorage.GetFullPackageCount(package.Id), Is.EqualTo(1));
        }
    }
}
