using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Orders;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class DamageControlTests
    {
        private sealed class Rig
        {
            public FirstMarchBattery Battery { get; }
            public FirstMarchCrew Crew { get; }
            public DamageControl Control { get; }
            public FirstMarchAssignment Mechanics => Crew.Assignments.Single(a => a.Brigade.Id == Control.RepairTeamId);
            public FirstMarchAssignment Gunners => Crew.Assignments.Single(a => a.Brigade.Type == BrigadeType.Gunner);

            public Rig(int kits = 3, bool convoy = true)
            {
                Battery = FirstMarchBattery.Create(MarchChassis.Tracked, convoy);
                Crew = new FirstMarchCrew(Battery);
                Control = new DamageControl(Battery, Crew, kits);
            }

            public DamageControlReport Play(int count = 1)
            {
                for (int i = 0; i < count; i++)
                    Assert.That(Control.TryAdvance(Control.Phase + 1), Is.True);
                return Control.Last;
            }
        }

        [Test]
        public void RealTurretCrewSecuresItsPostAndWorkshopNeedsSevenCrossingsAndThreeWorkPhases()
        {
            var rig = new Rig();
            var gun = rig.Battery.TurretPost;
            var control = rig.Control;
            var hull = rig.Battery.Hull;
            Assert.That(control.CanOperate(gun), Is.True);
            Assert.That(control.CanOperate(rig.Battery.Radio, WorkType.Communications), Is.True);
            Assert.That(control.CanOperate(rig.Battery.Store, WorkType.Logistics), Is.True);
            Assert.That(control.CanOperate(gun, WorkType.Driving), Is.False);
            Assert.That(control.CanOperate(rig.Battery.Gun), Is.False, "The manual turret has the gun crew.");
            Assert.That(control.CanOperate(new Rig().Battery.TurretPost), Is.False);
            gun.ApplyDamage(84);
            var first = rig.Play();
            var hit = first.Hits.Single();
            Assert.That(hit.ModuleId, Is.EqualTo(gun.Id));
            Assert.That(hit.Position, Is.EqualTo(gun.Position));
            Assert.That(hit.Before, Is.EqualTo(100));
            Assert.That(hit.After, Is.EqualTo(16));
            Assert.That(hit.Critical && !hit.Destroyed && !hit.DamagedAgain, Is.True);
            Assert.That(hit.TeamNumber, Is.EqualTo(9));
            Assert.That(hit.Morale, Is.EqualTo(25));
            Assert.That(first.LocalTeamNumber, Is.EqualTo(hit.TeamNumber));
            Assert.That(first.RepairTeamNumber, Is.EqualTo(11));
            Assert.That(first.LocationId, Is.EqualTo(rig.Battery.Shops.Id));
            Assert.That(first.RemainingSteps, Is.EqualTo(7));
            Assert.That(first.Work, Is.Zero);
            Assert.That(rig.Gunners.Panicked && !rig.Gunners.Working, Is.True);
            Assert.That(gun.WorkingBrigadeIds, Is.Empty);
            Assert.That(control.CanOperate(gun), Is.False);

            for (int steps = 7; steps > 0; steps--)
            {
                var route = hull.FindModuleRoute(rig.Mechanics.Current.Id, gun.Id).Route;
                var next = rig.Play();
                Assert.That(next.State, Is.EqualTo(DamageControlState.Moving));
                Assert.That(next.RemainingSteps, Is.EqualTo(steps - 1));
                Assert.That(next.Work, Is.Zero);
                Assert.That(next.LocationId, Is.EqualTo(route.Steps[0].ToModuleId));
                Assert.That(hull.TryGetBrigadeLocation(control.RepairTeamId, out var actual), Is.True);
                Assert.That(actual, Is.SameAs(rig.Mechanics.Current));
                Assert.That(actual.Id, Is.EqualTo(next.LocationId));
                Assert.That(actual.WorkingBrigadeIds, Has.No.Member(control.RepairTeamId));
            }
            Assert.That(rig.Play().Work, Is.EqualTo(1));
            Assert.That(rig.Play().Work, Is.EqualTo(2));
            Assert.That(control.CanOperate(gun), Is.False);
            Assert.That(control.Kits, Is.EqualTo(3));
            var final = rig.Play();
            Assert.That(final.Phase, Is.EqualTo(11));
            Assert.That(final.State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(final.Restored, Is.EqualTo(20));
            Assert.That(gun.CurrentDurability, Is.EqualTo(36));
            Assert.That(control.IsPatched(gun) && rig.Crew.IsPatched(gun), Is.True);
            Assert.That(rig.Crew.RepairKits, Is.EqualTo(2));
            Assert.That(control.Kits, Is.EqualTo(2));
            Assert.That(control.CanOperate(gun), Is.True);
            Assert.That(rig.Gunners.Working && !rig.Gunners.Panicked, Is.True);
            Assert.That(final.LocalMorale, Is.EqualTo(40));
            Assert.That(rig.Play(7).LocationId, Is.EqualTo(rig.Battery.Shops.Id));
            Assert.That(rig.Play().State, Is.EqualTo(DamageControlState.Idle));
            Assert.That(rig.Mechanics.Working, Is.True);
            Assert.That(first.Hits.Single().After, Is.EqualTo(16));
            Assert.That(first.Hits.Single().Morale, Is.EqualTo(25));
            Assert.That(first.Kits, Is.EqualTo(3));
        }

        [Test]
        public void ReplayedSkippedOrNegativePhaseNeverPaysTwiceOrConsumesTheHit()
        {
            var rig = new Rig();
            var control = rig.Control;
            var before = control.Last;
            var target = rig.Battery.Generator;
            target.ApplyDamage(80);
            foreach (int token in new[] { -1, 0, 2, int.MaxValue })
                Assert.That(control.TryAdvance(token), Is.False);
            Assert.That(control.Last, Is.SameAs(before));
            var first = rig.Play();
            Assert.That(first.Hits.Count, Is.EqualTo(1));
            Assert.That(control.TryAdvance(1), Is.False);
            Assert.That(control.Last, Is.SameAs(first));
            var patched = rig.Play(4);
            Assert.That(patched.State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(control.TryAdvance(patched.Phase), Is.False);
            Assert.That(control.Last, Is.SameAs(patched));
            Assert.That(control.Kits, Is.EqualTo(2));
            Assert.That(target.CurrentDurability, Is.EqualTo(40));
        }

        [Test]
        public void ReimpactResetsOnlyLocalWorkAndCanTearThePatchWithoutRestoringArmour()
        {
            var rig = new Rig(2);
            var generator = rig.Battery.Generator;
            var face = new BastionHullFace(generator.Position, GridDirection.Down);
            Assert.That(rig.Battery.Hull.TryApplyBaseArmorDamage(face, 44, out var plate), Is.True);
            generator.ApplyDamage(80);
            var partial = rig.Play(4);
            Assert.That(partial.Work, Is.EqualTo(2));
            generator.ApplyDamage(4);
            var hit = rig.Play();
            Assert.That(hit.Hits.Single().DamagedAgain, Is.True);
            Assert.That(hit.Hits.Single().LostPatch, Is.False);
            Assert.That(hit.Work, Is.Zero);
            Assert.That(hit.Kits, Is.EqualTo(2));
            Assert.That(rig.Play(3).State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(generator.CurrentDurability, Is.EqualTo(36));
            generator.ApplyDamage(20);
            var torn = rig.Play();
            Assert.That(torn.Hits.Single().Before, Is.EqualTo(36));
            Assert.That(torn.Hits.Single().LostPatch && !rig.Control.IsPatched(generator), Is.True);
            Assert.That(torn.Kits, Is.EqualTo(1));
            Assert.That(rig.Play(3).State, Is.EqualTo(DamageControlState.Patched));
            generator.ApplyDamage(21);
            Assert.That(rig.Play().State, Is.EqualTo(DamageControlState.OutOfKits));
            Assert.That(rig.Control.TrySetPriority(generator.Id), Is.False);
            rig.Play(10);
            Assert.That(generator.CurrentDurability, Is.EqualTo(15));
            Assert.That(rig.Control.Kits, Is.Zero);
            Assert.That(rig.Battery.Hull.TryGetBaseArmor(face, out var actual), Is.True);
            Assert.That(actual.CurrentIntegrity, Is.EqualTo(plate.CurrentIntegrity));
        }

        [Test]
        public void ReassignmentPreservesProgressAtItsOwnAddressAndAPlayerOrderPrecedesAutomaticDispatch()
        {
            var rig = new Rig();
            var generator = rig.Battery.Generator;
            var gun = rig.Battery.TurretPost;
            generator.ApplyDamage(80);
            gun.ApplyDamage(80);
            var initial = rig.Play();
            Assert.That(initial.Hits.Select(h => h.ModuleId), Is.EqualTo(new[] { generator.Id, gun.Id }));
            Assert.That(initial.TargetId, Is.EqualTo(generator.Id));
            Assert.That(rig.Play(2).Work, Is.EqualTo(1));
            var report = rig.Control.Last;
            Assert.That(rig.Control.TrySetPriority(gun.Id), Is.True);
            Assert.That(rig.Control.TrySetPriority(gun.Id), Is.False);
            Assert.That(rig.Control.TrySetPriority(Guid.NewGuid()), Is.False);
            Assert.That(rig.Control.TrySetPriority(rig.Battery.Fuel.Id), Is.False);
            Assert.That(rig.Control.Last, Is.SameAs(report));
            Assert.That(rig.Mechanics.Current, Is.SameAs(generator));
            var away = rig.Play();
            Assert.That(away.TargetId, Is.EqualTo(gun.Id));
            Assert.That(away.PriorityId, Is.EqualTo(gun.Id));
            Assert.That(away.Work, Is.Zero);
            Assert.That(rig.Control.TrySetPriority(null), Is.True);
            var back = rig.Play();
            Assert.That(back.TargetId, Is.EqualTo(generator.Id));
            Assert.That(back.LocationId, Is.EqualTo(generator.Id));
            Assert.That(back.Work, Is.EqualTo(1));
            Assert.That(rig.Play(2).State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(rig.Control.Kits, Is.EqualTo(2));
            Assert.That(gun.CurrentDurability, Is.EqualTo(20));
        }

        [TestCase(ModulePassageState.Closed)]
        [TestCase(ModulePassageState.Locked)]
        [TestCase(ModulePassageState.Blocked)]
        public void PriorityDoesNotBypassAClosedRouteAndReopeningResumesFromActualLocation(ModulePassageState state)
        {
            var rig = new Rig();
            var gun = rig.Battery.TurretPost;
            var hull = rig.Battery.Hull;
            gun.ApplyDamage(80);
            rig.Play(3);
            Assert.That(rig.Control.TrySetPriority(gun.Id), Is.True);
            var current = rig.Mechanics.Current;
            var finalStep = hull.FindModuleRoute(current.Id, gun.Id).Route.Steps.Last();
            Assert.That(hull.TryGetPassage(finalStep.PassageId, out var door), Is.True);
            door.SetState(state);
            var blocked = rig.Play(3);
            Assert.That(blocked.State, Is.EqualTo(DamageControlState.Blocked));
            Assert.That(blocked.RemainingSteps, Is.EqualTo(-1));
            Assert.That(rig.Mechanics.Current, Is.SameAs(current));
            Assert.That(blocked.Kits, Is.EqualTo(3));
            Assert.That(blocked.Work, Is.Zero);
            door.SetState(ModulePassageState.Open);
            var resumed = rig.Play();
            Assert.That(resumed.State, Is.EqualTo(DamageControlState.Moving));
            Assert.That(resumed.RemainingSteps, Is.EqualTo(4));
            Assert.That(rig.Play(7).State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(rig.Control.PriorityId, Is.Null);
        }

        [Test]
        public void ShaftUsesReachablePanelInsteadOfDeployingToAnUnspecifiedDeck()
        {
            var rig = new Rig();
            rig.Battery.Shaft.ApplyDamage(90);
            var alarm = rig.Play();
            Assert.That(alarm.TargetId, Is.EqualTo(rig.Battery.Shaft.Id));
            Assert.That(alarm.StationId, Is.EqualTo(rig.Battery.Generator.Id));
            Assert.That(rig.Play().LocationId, Is.EqualTo(alarm.StationId));
            Assert.That(rig.Play(3).State, Is.EqualTo(DamageControlState.Patched));
            Assert.That(rig.Battery.Shaft.OccupyingBrigadeIds, Is.Empty);
        }

        [Test]
        public void WrecksDoNotRegenerateOrTieUpTheQueueAndNoKitCanOverhaulAPost()
        {
            var rig = new Rig();
            var station = rig.Battery.TurretPost;
            station.ApplyDamage(80);
            rig.Play(3);
            Assert.That(rig.Control.TrySetPriority(station.Id), Is.True);
            station.ApplyDamage(20);
            var loss = rig.Play();
            Assert.That(loss.Hits.Single().Destroyed, Is.True);
            Assert.That(loss.State, Is.EqualTo(DamageControlState.Destroyed));
            Assert.That(rig.Control.PriorityId, Is.Null);
            Assert.That(rig.Control.CanPrioritize(station.Id), Is.False);
            Assert.That(rig.Control.CanOperate(station), Is.False);
            rig.Battery.Generator.ApplyDamage(41);
            rig.Play(16);
            Assert.That(station.CurrentDurability, Is.Zero);
            Assert.That(rig.Battery.Generator.CurrentDurability, Is.EqualTo(60));
            Assert.That(rig.Control.Kits, Is.EqualTo(2));
        }

        [Test]
        public void SingleRosterSingleBudgetAndNoParallelMarchClock()
        {
            var battery = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(battery);
            Assert.Throws<ArgumentException>(() => new DamageControl(FirstMarchBattery.Create(), crew));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageControl(battery, crew, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DamageControl(battery, crew, 9));
            var controller = new DamageControl(battery, crew, 0);
            Assert.Throws<InvalidOperationException>(() => new DamageControl(battery, crew));
            Assert.Throws<InvalidOperationException>(() => crew.AdvancePhase());
            Assert.That(crew.TryDamage(battery.Gun), Is.False);
            battery.Gun.ApplyDamage(80);
            Assert.That(crew.TryPatch(battery.Gun), Is.False);
            Assert.That(controller.TryAdvance(1), Is.True);
            Assert.That(controller.Last.State, Is.EqualTo(DamageControlState.OutOfKits));
            Assert.That(controller.Kits, Is.Zero);
        }

        [Test]
        public void OriginalMarchScenarioCannotSpendFuelOrRemoveEquipmentBehindCombatRoster()
        {
            var scenario = new FirstMarchScenario();
            var control = new DamageControl(scenario.Battery, scenario.Crew);
            var original = scenario.Battery.Helm;
            int fuel = scenario.Battery.FuelUnits;
            Assert.That(scenario.TryAdvance(1, MarchOrder.Forward), Is.False);
            Assert.That(scenario.TryRefit(original.Position), Is.False);
            Assert.That(scenario.Phase, Is.Zero);
            Assert.That(scenario.Distance, Is.Zero);
            Assert.That(scenario.Battery.FuelUnits, Is.EqualTo(fuel));
            Assert.That(scenario.Battery.Helm, Is.SameAs(original));
            Assert.That(control.Phase, Is.Zero);
            Assert.That(control.TryAdvance(1), Is.True);
        }

        [Test]
        public void ProofPairAppliesTheActualTurretHitsAndLocalCrewStandsDownOnlyAtCriticalDamage()
        {
            var range = new GunneryRange(practice: true, seed: 24UL);
            var station = range.Own.Equipment.TurretPost;
            var order = new GunneryOrder(0m, fire: false);
            Assert.That(range.OrderPair(null), Is.True);
            int hits = 0;
            int critical = 0;
            DamageControlReport repair = null;
            for (int turn = 0; turn < 3; turn++)
            {
                Assert.That(range.Issue(range.Time, 12, order), Is.True);
                while (range.Resolving)
                {
                    var token = range.Time;
                    Assert.That(range.Advance(token), Is.True);
                    var status = range.Own.Repair;
                    Assert.That(status.Phase, Is.EqualTo(range.Tick));
                    Assert.That(range.Advance(token), Is.False);
                    Assert.That(range.Own.Repair, Is.SameAs(status));
                    if (status.Hits.Count > 0)
                    {
                        var impact = status.Hits.Single();
                        Assert.That(impact.ModuleId, Is.EqualTo(station.Id));
                        Assert.That(status.LocalTeamNumber, Is.EqualTo(9));
                        Assert.That(status.LocalMorale, Is.EqualTo(impact.Morale));
                        hits++;
                        Assert.That(impact.After, Is.EqualTo(hits == 1 ? 61 : 16));
                        Assert.That(range.Own.Operable, Is.EqualTo(hits == 1));
                        if (impact.Critical) critical = status.Phase;
                    }
                    if (status.State == DamageControlState.Patched) repair = status;
                }
            }
            Assert.That(hits, Is.EqualTo(2));
            Assert.That(critical, Is.Positive);
            Assert.That(repair, Is.Not.Null);
            Assert.That(repair.Phase - critical, Is.EqualTo(7 + DamageControl.PatchPhases));
            Assert.That(repair.Kits, Is.EqualTo(2));
            Assert.That(station.CurrentDurability, Is.EqualTo(36));
            Assert.That(range.Own.Operable, Is.True);
        }

        [Test]
        public void LocalDamageDutyStopsWeaponWorkOnlyUntilThePostIsRestored()
        {
            var rig = new Rig(convoy: false);
            var gun = rig.Battery.Gun;
            var order = new PrepareWeaponMountOrder(Guid.NewGuid(), rig.Gunners.Brigade.Id, gun.Id, "projectile");
            Assert.That(WeaponMountPreparationAssessor.Assess(rig.Battery.Hull, order),
                Is.EqualTo(WeaponMountPreparationFailureReason.None));
            gun.ApplyDamage(80);
            rig.Play();
            Assert.That(WeaponMountPreparationAssessor.Assess(rig.Battery.Hull, order),
                Is.EqualTo(WeaponMountPreparationFailureReason.InsufficientPersonnel));
            rig.Play(10);
            Assert.That(WeaponMountPreparationAssessor.Assess(rig.Battery.Hull, order),
                Is.EqualTo(WeaponMountPreparationFailureReason.None));
            Assert.That(rig.Control.CanOperate(gun), Is.True);
        }

        [Test]
        public void DuelGuardsAgainstASecondClockAndReplayedPrioritiesEvenAcrossInterruption()
        {
            var duel = new DuelRange(damageControl: true);
            var control = duel.West.Control;
            var gun = duel.West.Equipment.Gun;
            gun.ApplyDamage(80);
            Assert.That(control.TryAdvance(1), Is.False);
            Assert.That(control.TrySetPriority(gun.Id), Is.False);
            Assert.That(duel.TrySetPriority(null, gun.Id), Is.False);
            Assert.That(duel.Issue(null, 8, MarchOrder.Hold, DuelAim.Hold), Is.True);
            var active = duel.Time;
            Assert.That(duel.TrySetPriority(active, gun.Id), Is.False);
            Assert.That(duel.Interrupt(active), Is.True);
            Assert.That(duel.Advance(active), Is.True);
            Assert.That(duel.Advance(active), Is.False);
            Assert.That(duel.Last.WestControl.Phase, Is.EqualTo(1));
            Assert.That(duel.Last.EastControl.Phase, Is.EqualTo(1));
            var end = duel.Time;
            Assert.That(duel.TrySetPriority(end, gun.Id), Is.True);
            Assert.That(control.TrySetPriority(null) || control.TryAdvance(2), Is.False);
            Assert.That(duel.Issue(end, 1, MarchOrder.Hold, DuelAim.Hold), Is.True);
            Assert.That(duel.Advance(duel.Time), Is.True);
            Assert.That(duel.TrySetPriority(end, null), Is.False);
            Assert.That(duel.Last.WestControl.Phase, Is.EqualTo(2));
            Assert.That(control.PriorityId, Is.EqualTo(gun.Id));
            Assert.That(duel.TrySetPriority(duel.Time, null), Is.True);
        }

        [Test]
        public void BothSidesTakeRealHitsLoseTheirPostsAndResumeFiringAfterIndependentPatches()
        {
            var duel = new DuelRange(damageControl: true);
            for (int turn = 0; turn < 4; turn++)
            {
                Assert.That(duel.Issue(duel.Time, 12, MarchOrder.Hold, DuelAim.Gun), Is.True);
                while (duel.Resolving) Assert.That(duel.Advance(duel.Time), Is.True);
            }
            foreach (var side in new[] { duel.West, duel.East })
            {
                var reports = duel.Reports.Select(p => side == duel.West ? p.WestControl : p.EastControl).ToArray();
                var lost = reports.First(p => p.Hits.Any(h => h.ModuleId == side.Equipment.Gun.Id && h.Critical));
                var patch = reports.Single(p => p.State == DamageControlState.Patched);
                Assert.That(patch.Phase, Is.GreaterThan(lost.Phase));
                Assert.That(patch.TargetId, Is.EqualTo(side.Equipment.Gun.Id));
                Assert.That(patch.Restored, Is.EqualTo(20));
                Assert.That(side.Control.Kits, Is.EqualTo(2));
                Assert.That(side.GunDisabled, Is.False);
                Assert.That(side.BowArmor, Is.EqualTo(300));
                Assert.That(side.Salvos, Is.GreaterThan(4));
                Assert.That(side.Control.Phase, Is.EqualTo(48));
                var stopped = duel.Reports.Skip(lost.Phase).Take(patch.Phase - lost.Phase - 1)
                    .Select(p => side == duel.West ? p.WestTask : p.EastTask).ToArray();
                Assert.That(stopped, Has.Member(DuelTask.Skipped));
                Assert.That(stopped, Has.No.Member(DuelTask.Reload));
                Assert.That(stopped, Has.No.Member(DuelTask.Fire));
            }
        }
    }
}
