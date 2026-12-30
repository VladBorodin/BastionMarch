using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class FirstMarchCrewTests
    {
        [Test]
        public void InitialPostsAreRealAndNoOneIsCountedTwice()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var report = b.Assess();
            Assert.That(report.CanMarch && report.CanFire && report.CanSustainFire && report.CanCommunicate, Is.True);
            Assert.That((crew.Assignments.Count, report.Personnel, report.AirCapacity), Is.EqualTo((11, 34, 48)));
            Assert.That(report.AvailableHorsePower, Is.EqualTo(3600m));
            var ids = crew.Assignments.Select(a => a.Brigade.Id).ToArray();
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
            Assert.That(b.Hull.Modules.SelectMany(m => m.OccupyingBrigadeIds), Is.EquivalentTo(ids));
            Assert.That(b.Hull.Modules.SelectMany(m => m.WorkingBrigadeIds), Is.EquivalentTo(ids));
            Assert.That(crew.Assignments.All(a => a.Working && a.Current == a.Target && !a.PlayerPriority), Is.True);
            Assert.That(crew.Assignments.Single(a => a.Current == b.Store).Brigade.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(crew.Alert || crew.SlowOnly, Is.False);
            Assert.Throws<InvalidOperationException>(() => new FirstMarchCrew(b));
        }

        [Test]
        public void OrdersHavePriorityAndBothTheJourneyAndTheReturnConsumeRealPhases()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var driver = crew.Assignments.Single(a => a.Current == b.Helm);
            var relief = crew.Assignments.Single(a => a.Current == b.Shops);
            Guid id = driver.Brigade.Id;
            Assert.That(crew.TryAssign(id, b.Radio), Is.True);
            Assert.That(driver.Current, Is.SameAs(b.Helm));
            Assert.That(driver.RemainingSteps, Is.EqualTo(2));
            Assert.That(relief.Target, Is.SameAs(b.Helm));
            crew.AdvancePhase();
            Assert.That(driver.Current, Is.SameAs(b.Headquarters));
            Assert.That(driver.Working || b.Assess().HasHelm, Is.False);
            crew.AdvancePhase();
            Assert.That(driver.Current, Is.SameAs(b.Radio));
            Assert.That(driver.Working, Is.False);
            crew.AdvancePhase();
            Assert.That(driver.Working && driver.PlayerPriority, Is.True);
            Assert.That(b.Radio.WorkingBrigadeIds, Does.Contain(id));
            for (int i = 0; i < 10 && !relief.Working; i++) crew.AdvancePhase();
            Assert.That(relief.Current, Is.SameAs(b.Helm));
            Assert.That(b.Assess().HasHelm, Is.True, "Unskilled reserve cannot cover the helm");
            Assert.That(driver.PlayerPriority, Is.True);
            Assert.That(crew.TryRelease(id), Is.True);
            Assert.That(crew.TryRelease(id), Is.False);
            Assert.That(driver.PlayerPriority, Is.False);
            Assert.That(driver.Current, Is.SameAs(b.Radio));
            crew.AdvancePhase();
            Assert.That(driver.Current, Is.SameAs(b.Headquarters));
            crew.AdvancePhase();
            Assert.That(driver.Current, Is.SameAs(b.Helm));
            Assert.That(driver.Working, Is.False);
            crew.AdvancePhase();
            Assert.That(b.Helm.WorkingBrigadeIds, Does.Contain(id));
            Assert.That(b.Hull.TryGetBrigade(id, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(driver.Brigade));
        }

        [Test]
        public void LockedRoutePausesWithoutMovingOrDroppingAnOrder()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var signal = crew.Assignments.Single(a => a.Current == b.Radio);
            Assert.That(crew.TryAssign(signal.Brigade.Id, b.Helm), Is.True);
            crew.AdvancePhase();
            var exits = b.Hull.Passages.Where(p => p.ConnectsModule(b.Helm.Id)).ToArray();
            Assert.That(exits, Is.Not.Empty);
            foreach (var door in exits) door.SetState(ModulePassageState.Locked);
            crew.AdvancePhase();
            Assert.That(signal.Blocked && signal.PlayerPriority, Is.True);
            Assert.That(signal.Current, Is.SameAs(b.Headquarters));
            Assert.That(crew.TryAssign(signal.Brigade.Id, b.Shaft), Is.False);
            Assert.That(crew.TryAssign(signal.Brigade.Id, FirstMarchBattery.Create().Helm), Is.False);
            Assert.That(crew.TryAssign(signal.Brigade.Id, b.Helm), Is.False);
            Assert.That(signal.Target, Is.SameAs(b.Helm));
            foreach (var door in exits) door.SetState(ModulePassageState.Open);
            crew.AdvancePhase();
            Assert.That(signal.Blocked, Is.False);
            Assert.That(signal.Current, Is.SameAs(b.Helm));
            Assert.That(signal.Working, Is.False);
        }

        [Test]
        public void ClosingOneRouteStillAllowsAnOpenServiceLadder()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var officer = crew.Assignments.Single(a => a.Current == b.Headquarters);
            var ladder = b.Hull.Passages.Single(p => p.ConnectsModule(b.Radio.Id) && p.ConnectsModule(b.Headquarters.Id));
            ladder.SetState(ModulePassageState.Blocked);
            var route = b.Hull.FindModuleRoute(b.Headquarters.Id, b.Radio.Id);
            Assert.That(route.Route.Steps.Single().LadderSection, Is.Not.Null);
            Assert.That(crew.TryAssign(officer.Brigade.Id, b.Radio), Is.True);
            crew.AdvancePhase();
            Assert.That(officer.Current, Is.SameAs(b.Radio));
            Assert.That(ladder.State, Is.EqualTo(ModulePassageState.Blocked));
        }

        [Test]
        public void LocalDamageControlKeepsIdentityAndConsumesExactlyOneKitAtCompletion()
        {
            foreach (var post in new Func<FirstMarchBattery, ModuleInstance>[]
                     { b => b.Headquarters, b => b.Helm, b => b.Generator, b => b.Drives[0], b => b.Radio })
            {
                var b = FirstMarchBattery.Create();
                var crew = new FirstMarchCrew(b);
                var room = post(b);
                var team = crew.Assignments.Single(a => a.Current == room);
                int kits = crew.RepairKits;
                Assert.That(crew.TryDamage(room), Is.True);
                Assert.That(crew.TryDamage(room), Is.False);
                Assert.That(crew.Panicked && crew.Alert && team.Repairing, Is.True);
                Assert.That(team.Working, Is.False);
                Assert.That(crew.TryPatch(room), Is.True);
                Assert.That(crew.TryPatch(room), Is.False);
                crew.Refresh();
                Assert.That(crew.RepairKits, Is.EqualTo(kits));
                Assert.That(room.TechnicalState, Is.EqualTo(ModuleTechnicalState.Critical));
                if (room == b.Headquarters)
                {
                    crew.AdvancePhase();
                    Assert.That(crew.IsFailed(room), Is.True);
                    Assert.That(crew.RepairKits, Is.EqualTo(kits));
                }
                crew.AdvancePhase();
                Assert.That(crew.IsPatched(room), Is.True);
                Assert.That(room.TechnicalState, Is.EqualTo(ModuleTechnicalState.Damaged));
                Assert.That(team.Current, Is.SameAs(room));
                Assert.That(team.Working || crew.Alert, Is.False);
                Assert.That(crew.RepairKits, Is.EqualTo(kits - 1));
                crew.AdvancePhase();
                Assert.That(team.Working, Is.True);
                Assert.That(crew.CanRetreat, Is.True, room.Definition.Id);
                bool needsPatch = room != b.Radio && !b.Drives.Contains(room);
                Assert.That(crew.SlowOnly, Is.EqualTo(needsPatch), room.Definition.Id);
                if (b.Drives.Contains(room))
                    Assert.That(b.Assess().AvailableHorsePower, Is.GreaterThanOrEqualTo(2400m));
                Assert.That(crew.RepairKits, Is.EqualTo(kits - 1));
            }
        }

        [Test]
        public void RepairPriorityCanReorderConcurrentJobsButCannotAdvanceThem()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            int kits = crew.RepairKits;
            Assert.That(crew.TryDamage(b.Helm), Is.True);
            Assert.That(crew.TryDamage(b.Generator), Is.True);
            Assert.That(crew.TryDamage(b.Radio), Is.True);
            Assert.That(crew.IsRepairing(b.Radio), Is.False);
            Assert.That(crew.TryPatch(b.Radio), Is.True);
            Assert.That(crew.IsRepairing(b.Radio), Is.True);
            Assert.That(crew.Assignments.Count(a => a.Repairing), Is.EqualTo(2));
            Assert.That(crew.RepairKits, Is.EqualTo(kits));
            crew.AdvancePhase();
            Assert.That(crew.IsPatched(b.Radio) && crew.IsPatched(b.Generator), Is.True);
            Assert.That(crew.IsFailed(b.Helm), Is.True);
            Assert.That(crew.RepairKits, Is.EqualTo(kits - 2));
            crew.AdvancePhase();
            Assert.That(crew.IsPatched(b.Helm), Is.True);
            Assert.That(crew.RepairKits, Is.EqualTo(kits - 3));
        }

        [Test]
        public void RemoteEmergencyWaitsForReachableUncommittedCrewThenForAnotherPhaseAfterArrival()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var detail = crew.Assignments.Single(a => a.Current == b.Shops);
            Assert.That(crew.TryAssign(detail.Brigade.Id, b.Shops), Is.True);
            Assert.That(crew.TryDamage(b.Fuel), Is.True);
            Assert.That(crew.TryPatch(b.Fuel), Is.False);
            crew.AdvancePhase();
            Assert.That(detail.Current, Is.SameAs(b.Shops));
            Assert.That(crew.TryRelease(detail.Brigade.Id), Is.True);
            Assert.That(detail.Repairing, Is.True);
            int steps = detail.RemainingSteps;
            Assert.That(steps, Is.GreaterThan(0));
            int kits = crew.RepairKits;
            for (int i = 0; i < steps; i++) crew.AdvancePhase();
            Assert.That(detail.Current, Is.SameAs(b.Fuel));
            Assert.That(crew.IsFailed(b.Fuel), Is.True);
            Assert.That(crew.RepairKits, Is.EqualTo(kits));
            crew.AdvancePhase();
            Assert.That(crew.IsPatched(b.Fuel), Is.True);
            Assert.That(detail.Target, Is.SameAs(b.Shops));
            Assert.That(crew.RepairKits, Is.EqualTo(kits - 1));
        }

        [Test]
        public void LiftRepairUsesAnAccessibleServicePanelWithoutPlacingPeopleInTheShaft()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var reserve = crew.Assignments.Single(a => a.Current == b.Shops);
            int kits = crew.RepairKits;
            Assert.That(crew.TryDamage(b.Shaft), Is.True);
            Assert.That(crew.CanRetreat, Is.False);
            Assert.That(crew.TryPatch(b.Shaft), Is.True);
            Assert.That(reserve.Target, Is.SameAs(b.Generator));
            Assert.That(reserve.RepairSite, Is.SameAs(b.Shaft));
            Assert.That(crew.IsRepairing(b.Shaft), Is.True);
            Assert.That(crew.IsRepairing(b.Generator), Is.False);
            crew.AdvancePhase();
            Assert.That(reserve.Current, Is.SameAs(b.Generator));
            Assert.That(crew.IsFailed(b.Shaft), Is.True);
            Assert.That(crew.RepairKits, Is.EqualTo(kits));
            crew.AdvancePhase();
            Assert.That(b.Shaft.OccupyingBrigadeIds, Is.Empty);
            Assert.That(crew.RepairKits, Is.EqualTo(kits - 1));
            Assert.That(crew.IsPatched(b.Shaft) && crew.SlowOnly && crew.CanRetreat, Is.True);
            Assert.That(reserve.Target, Is.SameAs(b.Shops));
        }

        [Test]
        public void AShakenTeamEvacuatesAWreckOnePassageAtATimeWithoutBecomingMedics()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var team = crew.Assignments.Single(a => a.Current == b.Gun);
            Assert.That(crew.TryDamage(b.Gun), Is.True);
            b.Gun.ApplyDamage(b.Gun.CurrentDurability);
            crew.Refresh();
            Assert.That(team.Panicked && team.Sheltering, Is.True);
            Assert.That(team.Target, Is.SameAs(b.Hospital));
            int steps = team.RemainingSteps;
            Assert.That(steps, Is.GreaterThan(1));
            for (int i = 0; i < steps; i++)
            {
                var previous = team.Current;
                crew.AdvancePhase();
                Assert.That(b.Hull.FindModuleRoute(previous.Id, team.Current.Id).Route.StepCount, Is.EqualTo(1));
                Assert.That(team.RemainingSteps, Is.EqualTo(steps - i - 1));
            }
            crew.AdvancePhase();
            Assert.That(team.Current, Is.SameAs(b.Hospital));
            Assert.That(team.Working, Is.False);
            Assert.That(b.Hospital.WorkingBrigadeIds.Contains(team.Brigade.Id), Is.False);
            Assert.That(b.Gun.CurrentDurability, Is.Zero);
        }

        [Test]
        public void OneCapableSurvivorKeepsIdentityButCannotPerformAnEmergencyRepairAlone()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var team = crew.Assignments.Single(a => a.Current == b.Helm);
            team.Brigade.ApplyWounds(0, 2);
            Assert.That(crew.TryDamage(b.Helm), Is.True);
            Assert.That(crew.TryAssign(team.Brigade.Id, b.Radio), Is.False);
            int kits = crew.RepairKits;
            crew.AdvancePhase();
            Assert.That(crew.RepairKits, Is.EqualTo(kits));
            Assert.That(team.Blocked && !team.Working && !team.Repairing, Is.True);
            Assert.That(crew.Assignments.Single(a => a.Repairing).Brigade.Type, Is.EqualTo(BrigadeType.Mechanic));
            Assert.That(team.Brigade.CurrentPersonnel, Is.EqualTo(3));
            Assert.That(team.Brigade.WorkCapablePersonnel, Is.EqualTo(1));
            Assert.That(b.Helm.OccupyingBrigadeIds, Does.Contain(team.Brigade.Id));
        }

        [Test]
        public void NoResurrectionOrFreeRepairsWhenSuppliesAreExhausted()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var lost = b.Drives[2];
            lost.ApplyDamage(lost.CurrentDurability);
            Assert.That(crew.TryPatch(lost), Is.False);
            int count = crew.RepairKits;
            for (int i = 0; i < count; i++)
            {
                Assert.That(crew.TryDamage(b.Helm), Is.True);
                crew.AdvancePhase();
                crew.AdvancePhase();
            }
            Assert.That(lost.CurrentDurability, Is.Zero);
            Assert.That(crew.RepairKits, Is.Zero);
            Assert.That(crew.TryDamage(b.Helm), Is.True);
            Assert.That(crew.TryPatch(b.Helm), Is.False);
            for (int i = 0; i < 4; i++) crew.AdvancePhase();
            Assert.That(crew.IsFailed(b.Helm), Is.True);
            Assert.That(crew.CanRetreat, Is.False);
        }
    }
}
