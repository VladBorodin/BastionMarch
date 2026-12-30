using System;
using System.Linq;
using System.Reflection;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class RangeHazardTests
    {
        private static GunneryOrder Hold => new(0,fire:false);
        private static GunneryRange Close(bool practice = true) => new(practice,24,true,true,true);
        private static BastionHullFace Roof(int x = 10) => new(new GridPosition(x,3),GridDirection.Up);
        private static BastionHullFace Nose => new(new GridPosition(15,0),GridDirection.Right);
        private static GridBoundarySegment Side(int x,int deck = 0) =>
            new(new GridPosition(x,deck),new GridPosition(x+1,deck));

        private sealed class Drill
        {
            internal readonly FirstMarchBattery Battery = FirstMarchBattery.Create(MarchChassis.Tracked,true);
            internal readonly FirstMarchCrew Crew;
            internal readonly RangeImpactResolver Resolver;
            internal Bastion Hull => Battery.Hull;
            internal Drill(GridBoundarySegment? isolated = null)
            {
                if (isolated.HasValue)
                    Assert.That(Hull.TryConfigurePartitionIsolation(isolated.Value,
                        BattleInteriorIsolationState.Isolated),Is.True);
                Crew = new FirstMarchCrew(Battery);
                Resolver = new RangeImpactResolver(Battery,Crew,true);
            }
            internal RangeImpact Hit(BastionHullFace face,RangeWeapon weapon) =>
                Resolver.Apply(face,new BattlePosition(0,0),weapon);
            internal RangeHazardReport Step(int phases = 1)
            {
                for (int i=0;i<phases;i++) Assert.That(Resolver.TryAdvance(Resolver.Fires.Phase+1),Is.True);
                return Resolver.Hazards;
            }
            internal void Close(GridBoundarySegment edge)
            {
                Assert.That(Hull.TryGetPassageAtBoundary(edge,out var door),Is.True);
                door.SetState(ModulePassageState.Closed);
            }
        }

        private static RangeHazardReport Run(GunneryRange r,int length,GunneryOrder? order = null)
        {
            while (length > 0)
            {
                int n = Math.Min(12,length);
                Assert.That(r.Issue(r.Time,n,order ?? Hold),Is.True);
                for (int i=0;i<n;i++) Assert.That(r.Advance(r.Time),Is.True);
                length -= n;
            }
            Assert.That(r.Last.Hazards,Is.SameAs(r.Own.Hazards));
            return r.Last.Hazards;
        }

        [Test]
        public void ReactiveInterruptionKeepsTheAlarmAndRejectsLateOrRepeatedCoolingOrders()
        {
            var r = Close();
            Assert.That(r.Own.Hazards.Seals,Is.EqualTo(2));
            Assert.That(r.SetEmergency(null,(RangeEmergency)99),Is.False);
            Assert.That(r.DrillMagazine(null),Is.True);
            Assert.That(r.Issue(null,12,Hold),Is.True);
            Assert.That(r.Advance(r.Time),Is.True);
            var token = r.Time;
            Assert.That(r.Interrupt(token),Is.True);
            Assert.That(r.Advance(token),Is.True);
            var report = r.Last.Hazards;
            Assert.That(r.Resolving,Is.False);
            Assert.That(report.MagazineCountdown,Is.EqualTo(3));
            Assert.That(r.Advance(token),Is.False);
            Assert.That(r.SetEmergency(token,RangeEmergency.SaveMagazine),Is.False);
            Assert.That(r.SetEmergency(r.Time,RangeEmergency.SaveMagazine),Is.True);
            Assert.That(r.SetEmergency(r.Time,RangeEmergency.SaveMagazine),Is.False);
            Assert.That(r.Own.Hazards,Is.SameAs(report));
            Assert.That(Run(r,2).Saved,Is.True);
            Assert.That(report.Emergency,Is.EqualTo(RangeEmergency.Automatic));
        }

        [Test]
        public void AutomaticLosesOnlyActualStockAndReportsEachExposedTeamOnce()
        {
            var r = Close();
            var crew = r.Own.Layout.Crew.Assignments;
            int population = crew.Sum(a => a.Brigade.CurrentPersonnel);
            int chamber = r.Own.Rounds;
            var stock = r.Own.Equipment.Store.AmmoStorage;
            Assert.That(stock.StoredPackageIds.Count,Is.EqualTo(2));
            Assert.That(r.DrillMagazine(null),Is.True);
            var blast = Run(r,5);
            Assert.That(blast.LostPackages,Is.EqualTo(4));
            Assert.That(stock.StoredPackageIds,Is.Empty);
            Assert.That(r.Own.Rounds,Is.EqualTo(chamber));
            Assert.That(r.Own.Equipment.Store.CurrentDurability,Is.Zero);
            Assert.That(blast.Sites.Count(s => s.Blast),Is.EqualTo(3));
            Assert.That(blast.Sites.Count(s => s.Spread && s.From == r.Own.Equipment.Store.Position),Is.EqualTo(2));
            Assert.That(blast.Sites.Single(s => s.Wounded == 2).WoundedTeams,Is.EquivalentTo(new[] {6,8}));
            Assert.That(blast.Sites.SelectMany(s => s.WoundedTeams),Is.EquivalentTo(new[] {6,8,12}));
            Assert.That(blast.Wounded,Is.EqualTo(3));
            Assert.That(blast.Severe,Is.EqualTo(3));
            Assert.That(crew.Single(t => t.Brigade.Number == 8).Sheltering,Is.True);
            Run(r,9);
            Assert.That(r.Journal.Count(p => p.Hazards.Detonated),Is.EqualTo(1));
            Assert.That(crew.Sum(a => a.Brigade.CurrentPersonnel),Is.EqualTo(population));
            Assert.That(blast.Severe,Is.EqualTo(3));
            Assert.That(r.Own.Hazards.Severe,Is.LessThan(blast.Severe));
        }

        [Test]
        public void TrainingSupplyCannotFeedAnEmptyGunFromADestroyedStore()
        {
            var r = Close();
            int loaded = r.Own.Rounds;
            Assert.That(r.DrillMagazine(null),Is.True);
            Run(r,5);
            Run(r,60,new GunneryOrder(2100));
            Assert.That(r.Own.Shots,Is.EqualTo(loaded));
            Assert.That(r.Own.Rounds,Is.Zero);
            Assert.That(r.Own.Work,Is.EqualTo(GunneryWork.FeedBlocked));
            Assert.That(r.Own.Equipment.Store.AmmoStorage.StoredPackageIds,Is.Empty);
            Assert.That(r.Journal.Sum(p => p.Hazards.LostPackages),Is.EqualTo(4));
        }

        [Test]
        public void AutomaticBeltFeedAlsoStopsAfterTheStoreIsLost()
        {
            var r = Close();
            Assert.That(r.DrillMagazine(null),Is.True);
            Run(r,10);
            Run(r,20,new GunneryOrder(2100,weapon:RangeWeapon.MachineGun));
            Assert.That(r.Own.DirectShots,Is.Positive);
            Assert.That(r.Own.Belt,Is.Zero);
            Assert.That(r.Last.Bow.Work,Is.EqualTo(GunneryWork.FeedBlocked));
            Assert.That(r.Own.Equipment.Store.AmmoStorage.StoredPackageIds,Is.Empty);
        }

        [TestCase(1,true)]
        [TestCase(3,true)]
        [TestCase(4,false)]
        public void CoolingTakesTwoConsecutiveWatchesAndCanFinishAtTheDeadline(int wait,bool saved)
        {
            var r = Close();
            Assert.That(r.DrillMagazine(null),Is.True);
            Run(r,wait);
            Assert.That(r.SetEmergency(r.Time,RangeEmergency.SaveMagazine),Is.True);
            var first = Run(r,1);
            Assert.That(first.PumpActive,Is.True);
            Assert.That(first.MagazineProgress,Is.EqualTo(1));
            var second = Run(r,1);
            Assert.That(second.Saved,Is.EqualTo(saved));
            Run(r,5);
            Assert.That(r.Journal.Count(p => p.Hazards.Detonated),Is.EqualTo(saved ? 0 : 1));
            Assert.That(r.Own.Magazines,Is.EqualTo(saved ? 2 : 0));
            Assert.That(r.Own.Equipment.Store.CurrentDurability > 0,Is.EqualTo(saved));
        }

        [Test]
        public void PumpFailureBreaksTheCoolingStreakAndAStaleTickCannotRestartIt()
        {
            var d = new Drill();
            Assert.That(d.Resolver.TrySetEmergency(RangeEmergency.SaveMagazine),Is.True);
            Assert.That(d.Resolver.TryDrillMagazine(),Is.True);
            Assert.That(d.Step(2).MagazineProgress,Is.EqualTo(1));
            d.Battery.FirePump.ApplyDamage(100);
            Assert.That(d.Resolver.TryAdvance(2),Is.False);
            Assert.That(d.Resolver.TryAdvance(4),Is.False);
            Assert.That(d.Step().MagazineProgress,Is.Zero);
            Assert.That(d.Step(2).LostPackages,Is.EqualTo(2));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void AnIncendiaryStrikeUsesOnlyThePackagesStillPresentWhenHeatPeaks(int remaining)
        {
            var d = new Drill();
            var stock = d.Battery.Store.AmmoStorage;
            d.Hit(new BastionHullFace(d.Battery.Store.Position,GridDirection.Down),RangeWeapon.Incendiary);
            Assert.That(d.Step().MagazineCountdown,Is.EqualTo(4));
            Assert.That(stock.TryWithdrawFullPackages(stock.StoredPackageIds.Single(),2-remaining),Is.True);
            var last = d.Step(4);
            Assert.That(last.LostPackages,Is.EqualTo(remaining));
            Assert.That(last.Detonated,Is.EqualTo(remaining != 0));
            Assert.That(d.Battery.Store.CurrentDurability > 0,Is.EqualTo(remaining == 0));
            Assert.That(d.Resolver.TryDrillMagazine(),Is.False);
            Assert.That(d.Step().Detonated,Is.False);
        }

        [TestCase(true,true,0)]
        [TestCase(true,false,1)]
        [TestCase(false,true,1)]
        public void OnlyTheCrewAndFoamTogetherContainADevelopedFire(bool pump,bool watch,int spread)
        {
            var d = new Drill();
            if (!pump) d.Battery.FirePump.ApplyDamage(100);
            if (!watch) d.Crew.Assignments.Single(a => a.Current == d.Battery.TurretPost).Brigade.ApplyWounds(0,2);
            d.Hit(Roof(),RangeWeapon.Incendiary);
            Assert.That(d.Step().Sites.Single().Fire,Is.EqualTo(6));
            var next = d.Step();
            Assert.That(next.Sites.Count(s => s.Spread),Is.EqualTo(spread));
            Assert.That(next.Sites.Any(s => s.Smoke > 0 && s.ModuleId != d.Battery.TurretPost.Id),Is.True);
            Assert.That(next.Sites.Any(s => s.SmokeFrom == d.Battery.TurretPost.Position),Is.True);
            Assert.That(d.Resolver.Fires.Count,Is.EqualTo(1+spread));
            if (spread > 0)
            {
                var other = next.Sites.Single(s => s.Spread);
                Assert.That(other.From,Is.EqualTo(d.Battery.TurretPost.Position));
                Assert.That(other.Damage,Is.Zero);
                Assert.That(d.Resolver.Fires.Sites.Any(s => s.ModuleId == other.ModuleId && s.Intensity == other.Fire),Is.True);
            }
        }

        [Test]
        public void OnePumpProtectsTheFirstOfTwoFiresOnlyAndNewIgnitionCannotCascade()
        {
            var d = new Drill();
            d.Hit(Roof(),RangeWeapon.Incendiary);
            d.Hit(Roof(8),RangeWeapon.Incendiary);
            d.Step();
            var next = d.Step();
            Assert.That(d.Resolver.Fires.Sites.Single(s => s.Pump).ModuleId,Is.EqualTo(d.Battery.Radio.Id));
            Assert.That(next.Sites.Single(s => s.Spread).From,Is.EqualTo(d.Battery.TurretPost.Position));
            Assert.That(d.Step().Sites.Any(s => s.Spread),Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AClosedDoorOrDeclaredIsolationStopsTheBlastAndSmoke(bool isolated)
        {
            var edge = Side(14);
            var d = new Drill(isolated ? edge : (GridBoundarySegment?)null);
            if (!isolated) d.Close(edge);
            Assert.That(d.Resolver.TryDrillMagazine(),Is.True);
            for (int i=1;i<=7;i++)
            {
                var report = d.Step();
                Assert.That(report.Sites.Any(s => s.ModuleId == d.Battery.Gun.Id),Is.False);
                if (i == 5) Assert.That(report.Sites.Count(s => s.Blast),Is.EqualTo(2));
            }
            Assert.That(d.Battery.Gun.CurrentDurability,Is.EqualTo(d.Battery.Gun.Definition.MaxDurability));
        }

        [Test]
        public void AStoppedVentilatorLeavesDenserSmokeAfterSuppression()
        {
            var working = new Drill();
            var stalled = new Drill();
            stalled.Battery.Vent.ApplyDamage(100);
            int Density(Drill d)
            {
                d.Hit(Roof(),RangeWeapon.Incendiary);
                return d.Step(3).Sites.Single(s => s.ModuleId == d.Battery.TurretPost.Id).Smoke;
            }
            Assert.That(Density(stalled),Is.GreaterThan(Density(working)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BrokenBulkheadAllowsSmokeOnlyWhenTheBoundaryIsNotIsolated(bool isolated)
        {
            var edge = Side(14);
            var d = new Drill(isolated ? edge : (GridBoundarySegment?)null);
            d.Close(edge);
            Assert.That(d.Hull.TryConfigurePartitionArmor(new ArmorLayerDefinition("test",100,40,0,1)),Is.True);
            Assert.That(d.Hull.TryApplyPartitionArmorDamage(edge,100,out _),Is.True);
            Assert.That(d.Resolver.TryDrillMagazine(),Is.True);
            var report = d.Step(2);
            Assert.That(report.Sites.Any(s => s.ModuleId == d.Battery.Gun.Id && s.Smoke > 0),Is.EqualTo(!isolated));
            Assert.That(d.Hull.TryGetPassageAtBoundary(edge,out var door),Is.True);
            Assert.That(door.State,Is.EqualTo(ModulePassageState.Closed));
        }

        [Test]
        public void MedicalTeamMustCrossEachPassageBeforeStabilizingAndThenReturn()
        {
            var r = Close();
            var med = r.Own.Layout.Crew.Assignments.Single(a => a.Brigade.Type == BrigadeType.Medical);
            Assert.That(r.DrillMagazine(null),Is.True);
            var alarm = Run(r,5);
            var at = med.Current;
            for (int i=0;i<7;i++)
            {
                var report = Run(r,1);
                Assert.That(report.MedicalAt,Is.EqualTo(med.Current.Id));
                if (at != med.Current)
                {
                    Assert.That(r.Own.Equipment.Hull.FindModuleRoute(at.Id,med.Current.Id).Route.StepCount,Is.EqualTo(1));
                    Assert.That(report.Stabilized,Is.Zero);
                    Assert.That(med.Working,Is.False);
                }
                if (report.Stabilized > 0)
                {
                    var assisted = r.Own.Layout.Crew.Assignments.Single(a => a.Brigade.Number == report.AidedTeam);
                    Assert.That(assisted.Current,Is.SameAs(med.Current));
                    Assert.That(assisted.Brigade.SeverelyWoundedPersonnel,Is.Zero);
                }
                at = med.Current;
            }
            Assert.That(r.Own.Hazards.Severe,Is.EqualTo(alarm.Severe-2));
            Assert.That(r.Own.Hazards.TotalWounded,Is.EqualTo(alarm.TotalWounded));
            Run(r,8);
            Assert.That(med.Current,Is.SameAs(r.Own.Equipment.Hospital));
            Assert.That(med.Working,Is.True);
            Assert.That(r.Own.Hazards.Severe,Is.EqualTo(1));
        }

        [Test]
        public void TreatmentRejectsForeignRostersAndBoundTurnSessionsAndDoesNotCreatePeople()
        {
            var owner = new Bastion("A",2,1);
            var other = new Bastion("B",2,1);
            var group = new Brigade(1,BrigadeType.Mechanic,3,3);
            Assert.That(owner.TryAddBrigade(group),Is.True);
            var method = typeof(Brigade).GetMethod("TryStabilizeWound",BindingFlags.NonPublic|BindingFlags.Instance);
            Assert.That(method,Is.Not.Null);
            bool Treat(Bastion hull) => (bool)method.Invoke(group,new object[] { hull });
            group.ApplyWounds(0,1);
            Assert.That(Treat(null) || Treat(other),Is.False);
            Assert.That(Treat(owner),Is.True);
            Assert.That(Treat(owner),Is.False);
            Assert.That(group.LightlyWoundedPersonnel,Is.EqualTo(1));
            group.ApplyWounds(0,1);
            _ = new BastionTurnSession(owner,InitialBrigadeWorkProfiles.CreateCatalog());
            var error = Assert.Throws<TargetInvocationException>(() => Treat(owner));
            Assert.That(error.InnerException,Is.TypeOf<InvalidOperationException>());
            Assert.That(group.SeverelyWoundedPersonnel,Is.EqualTo(1));
            Assert.That(group.LightlyWoundedPersonnel,Is.EqualTo(1));
            Assert.That(group.HealthyPersonnel,Is.EqualTo(1));
            Assert.That(group.CurrentPersonnel,Is.EqualTo(3));
        }

        [Test]
        public void StandardOnAnIntactFaceSpallsLessThanAtAnOpenBreach()
        {
            var d = new Drill();
            var hits = Enumerable.Range(0,4).Select(_ => d.Hit(Nose,RangeWeapon.Standard)).ToArray();
            Assert.That(hits.Select(h => h.PlateRemaining),Is.EqualTo(new[] {58,16,0,0}));
            Assert.That(hits.Select(h => h.Penetrated),Is.EqualTo(new[] {false,false,true,true}));
            Assert.That(hits.Select(h => h.Damage),Is.EqualTo(new[] {8,18,35,39}));
            Assert.That(d.Battery.Gun.CurrentDurability,Is.Zero);
            Assert.That(d.Step().Breaches.Single().New,Is.True);
        }

        [Test]
        public void SealingUsesTheActualDetailTwoWatchesAndFiniteStockAndDoesNotRestoreArmor()
        {
            var r = Close();
            Assert.That(r.OrderPair(null,RangeWeapon.ContinuousLaser),Is.True);
            Assert.That(r.SetEmergency(null,RangeEmergency.SealBreach),Is.True);
            var hole = Run(r,6);
            Assert.That(hole.Breaches.Single().Face,Is.EqualTo(Nose));
            Assert.That(hole.Breaches.Single().Open,Is.True);
            var arrived = Run(r,7);
            Assert.That(arrived.SealProgress,Is.Zero);
            Assert.That(r.Own.Layout.Crew.Assignments.Single(a => a.Brigade.Number == 11).Current,
                Is.SameAs(r.Own.Equipment.Gun));
            Assert.That(Run(r,1).SealProgress,Is.EqualTo(1));
            var closed = Run(r,1);
            Assert.That(closed.SealTarget,Is.EqualTo(Nose));
            Assert.That(closed.Sealing && closed.Breaches.Single().Sealed,Is.True);
            Assert.That(closed.Seals,Is.EqualTo(1));
            Assert.That(r.Own.Equipment.Hull.TryGetBaseArmor(Nose,out var armor),Is.True);
            Assert.That(armor.CurrentIntegrity,Is.Zero);
            Assert.That(r.Own.Equipment.Hull.TryGetEmergencySeal(Nose,out var seal),Is.True);
            Assert.That(seal.CurrentIntegrity,Is.EqualTo(20));
            Assert.That(r.OrderPair(r.Time,RangeWeapon.MachineGun),Is.True);
            Run(r,10);
            var hits = r.Journal.SelectMany(p => p.Events).Where(e => e.Weapon == RangeWeapon.MachineGun).ToArray();
            Assert.That(hits.Take(3).Select(e => e.Strike.Damage),Is.EqualTo(new[] {0,0,4}));
            Assert.That(r.Journal.Count(p => p.Hazards.Breaches.Any(b => b.New)),Is.EqualTo(2));
            Assert.That(hole.Breaches.Single().Open && !closed.Breaches.Single().Open,Is.True);
        }

        [Test]
        public void WithNoPassageToTheRepairSiteNoSealIsConsumed()
        {
            var d = new Drill();
            d.Close(Side(14));
            Assert.That(d.Hull.TryApplyBaseArmorDamage(Nose,100,out _),Is.True);
            Assert.That(d.Resolver.TrySetEmergency(RangeEmergency.SealBreach),Is.True);
            var report = d.Step(20);
            Assert.That(report.Seals,Is.EqualTo(2));
            Assert.That(report.SealProgress,Is.Zero);
            Assert.That(report.Breaches.Single().Open,Is.True);
        }

        [Test]
        public void AServiceHatchCannotBeCoveredByAnOrdinaryEmergencySeal()
        {
            var d = new Drill();
            Assert.That(d.Hull.TryApplyBaseArmorDamage(Roof(),100,out _),Is.True);
            Assert.That(d.Resolver.TrySetEmergency(RangeEmergency.SealBreach),Is.True);
            var report = d.Step(20);
            Assert.That(report.Breaches.Single().HasOpening,Is.True);
            Assert.That(report.SealTarget,Is.Null);
            Assert.That(report.Seals,Is.EqualTo(2));
            Assert.That(d.Hull.TryGetEmergencySeal(Roof(),out _),Is.False);
        }

        [Test]
        public void ARepeatedBreachExhaustsTheLimitedClosureStockEvenWithRepairKitsLeft()
        {
            var d = new Drill();
            Assert.That(d.Hull.TryApplyBaseArmorDamage(Nose,100,out _),Is.True);
            Assert.That(d.Resolver.TrySetEmergency(RangeEmergency.SealBreach),Is.True);
            for (int stock=1;stock>=0;stock--)
            {
                var sealedReport = d.Step(15);
                Assert.That(sealedReport.Seals,Is.EqualTo(stock));
                Assert.That(sealedReport.Breaches.Single().Open,Is.False);
                var hits = Enumerable.Range(0,3).Select(_ => d.Hit(Nose,RangeWeapon.MachineGun)).ToArray();
                Assert.That(hits.Sum(hit => hit.Damage),Is.EqualTo(4));
                Assert.That(d.Step().Breaches.Single().New,Is.True);
            }
            Assert.That(d.Step(20).Breaches.Single().Open,Is.True);
            Assert.That(d.Resolver.Repair.Kits,Is.Positive);
        }
    }
}
