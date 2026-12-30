using System;
using System.Linq;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class RangeArsenalTests
    {
        private static GunneryOrder Hold => new(0,fire:false);
        private static GunneryOrder Fire(RangeWeapon weapon, int deck = 0) => new(2100,weapon:weapon,deck:deck);
        private static GunneryRange Close(bool practice = true) => new(practice,24,mobile:true,shortStart:true);

        private static void Run(GunneryRange r, int length, GunneryOrder order)
        {
            while (length > 0)
            {
                int n = Math.Min(12,length);
                Assert.That(r.Issue(r.Time,n,order), Is.True);
                for (int i=0; i<n; i++) Assert.That(r.Advance(r.Time), Is.True);
                Assert.That(r.Resolving, Is.False);
                length -= n;
            }
        }

        private static GunneryRange Observe()
        {
            var r = Close(false);
            Assert.That(r.SetEnemy(null,false), Is.True);
            Run(r,12,new GunneryOrder(0,fire:false,scout:ScoutOrder.Send,engineers:true,search:true));
            Assert.That(r.Intel.Visual, Is.True);
            return r;
        }

        [Test]
        public void DestroyedBankDoesNotLockTheCalibrationQueue()
        {
            var r = Close();
            Run(r,18,new GunneryOrder(2097));
            Run(r,9,Hold);
            Assert.That(r.CanDemonstrate(RangeWeapon.Laser), Is.False);
            Assert.That(r.OrderPair(r.Time,RangeWeapon.Laser), Is.False);
            Assert.That(r.ProofRemaining, Is.Zero);
            Assert.That(r.CanDemonstrate(RangeWeapon.MachineGun), Is.True);
            Assert.That(r.OrderPair(r.Time,RangeWeapon.MachineGun), Is.True);
            Run(r,12,Hold);
            Assert.That(r.ProofRemaining, Is.Zero);
            Assert.That(r.Journal.SelectMany(p => p.Events)
                .Count(e => !e.Friendly && e.Weapon==RangeWeapon.MachineGun), Is.EqualTo(6));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BeamAtPhaseStartChangesThePlateBeforeTheIncomingShell(bool damaged)
        {
            var r = Close();
            if (damaged)
            {
                Assert.That(r.OrderPair(null,RangeWeapon.MachineGun,deck:3), Is.True);
                Run(r,12,Hold);
                Assert.That(r.OrderPair(r.Time,RangeWeapon.Laser,deck:3), Is.True);
                Run(r,12,Hold);
            }
            Assert.That(r.OrderPair(r.Time), Is.True);
            var reverse = new GunneryOrder(0,fire:false,course:BastionMarch.Simulation.Bastions.MarchOrder.Reverse);
            for (int i=1; i<=12; i++) Run(r,1,i<=10 ? Hold : reverse);
            Assert.That(r.OrderPair(r.Time,RangeWeapon.ContinuousLaser,deck:3), Is.True);
            Run(r,1,Hold);
            Run(r,1,Hold);
            var events = r.Last.Events;
            Assert.That(events.Count, Is.EqualTo(2));
            Assert.That(events[0].Weapon, Is.EqualTo(RangeWeapon.ContinuousLaser));
            Assert.That(events[0].Time, Is.Zero);
            Assert.That(events[1].Weapon, Is.EqualTo(RangeWeapon.Standard));
            Assert.That(events[1].Time, Is.Positive);
            var first = events[0].Strike.Impact;
            var second = events[1].Strike.Impact;
            Assert.That(first.Face, Is.EqualTo(second.Face));
            Assert.That(first.Plates[0].Before, Is.EqualTo(damaged ? 12 : 100));
            Assert.That(first.PlateRemaining, Is.EqualTo(damaged ? 0 : 80));
            Assert.That(second.Plates[0].Before, Is.EqualTo(first.PlateRemaining));
            Assert.That(second.PlateRemaining, Is.EqualTo(damaged ? 0 : 38));
            if (damaged) Assert.That(second.Modules.Single().After, Is.EqualTo(9));
        }

        [TestCase(RangeWeapon.Standard, 2)]
        [TestCase(RangeWeapon.Piercing, 2)]
        [TestCase(RangeWeapon.HighExplosive, 2)]
        [TestCase(RangeWeapon.Incendiary, 2)]
        [TestCase(RangeWeapon.Laser, 2)]
        [TestCase(RangeWeapon.ContinuousLaser, 5)]
        [TestCase(RangeWeapon.Plasma, 2)]
        [TestCase(RangeWeapon.MachineGun, 6)]
        public void CalibrationCountsDistinctRealLaunchesAndCompletesTheSelectedSequence(
            RangeWeapon weapon, int count)
        {
            var r = Close();
            Assert.That(r.OrderPair(null,weapon), Is.True);
            Assert.That(r.OrderPair(null,weapon), Is.False);
            Assert.That(r.ProofRemaining, Is.EqualTo(count));
            Run(r,18,Hold);
            Assert.That(r.ProofRemaining, Is.Zero);
            var launches = r.Journal.Where(p => p.Facts.Any(f => f.Notice==RangeNotice.Incoming))
                .Select(p => p.Tick).ToArray();
            var arrivals = r.Journal.SelectMany(p => p.Events).ToArray();
            Assert.That(launches.Length, Is.EqualTo(count));
            Assert.That(arrivals.Select(e => e.Launch), Is.EqualTo(launches));
            Assert.That(arrivals.All(e => !e.Friendly && e.Weapon==weapon && e.Strike.Hit), Is.True);
            Assert.That(r.Own.DirectShots+r.Own.Shots, Is.Zero);
        }

        [TestCase(RangeWeapon.Laser,950)]
        [TestCase(RangeWeapon.ContinuousLaser,950)]
        [TestCase(RangeWeapon.Plasma,800)]
        [TestCase(RangeWeapon.MachineGun,670)]
        public void DirectWeaponsRequireAnObservedTargetWithinTheirOwnInclusiveReach(
            RangeWeapon weapon, int reach)
        {
            var r = new GunneryRange(true,24,true);
            var gun = r.Own;
            var order = Fire(weapon);
            Assert.That(r.TryForecast(order,out _), Is.False);
            Assert.That(r.OrderPair(null,weapon), Is.False);
            Assert.That(gun.DirectGate(order,null), Is.EqualTo(GunneryWork.NoFix));
            Assert.That(gun.DirectGate(order,gun.Center+69), Is.EqualTo(GunneryWork.OutOfArc));
            Assert.That(gun.DirectGate(order,gun.Center+70), Is.EqualTo(GunneryWork.Fire));
            Assert.That(gun.DirectGate(order,gun.Center+reach), Is.EqualTo(GunneryWork.Fire));
            Assert.That(gun.DirectGate(order,gun.Center+reach+.01m), Is.EqualTo(GunneryWork.OutOfArc));
            Run(r,3,order);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.OutOfArc));
            var blind = Close(false);
            Run(blind,3,order);
            Assert.That(blind.Last.Work, Is.EqualTo(GunneryWork.NoFix));
            foreach (var range in new[] {r,blind})
            {
                Assert.That(range.Own.DirectShots, Is.Zero);
                Assert.That(range.Own.Belt, Is.EqualTo(RangeArmament.Belt));
                Assert.That(range.Own.Charge, Is.EqualTo(RangeArmament.Capacity));
                Assert.That(range.Journal.SelectMany(p => p.Rays), Is.Empty);
            }
        }

        [Test]
        public void InvalidDirectOrdersLeaveBothTheProofQueueAndTheClockUntouched()
        {
            var r = Close();
            foreach (var order in new[] {Fire((RangeWeapon)55), Fire(RangeWeapon.Laser,4),
                Fire(RangeWeapon.Plasma,-1), new GunneryOrder(2100,weapon:RangeWeapon.Laser,intercept:true)})
                Assert.That(r.Issue(null,3,order), Is.False);
            Assert.That(r.OrderPair(null,RangeWeapon.Laser,-1), Is.False);
            Assert.That(r.OrderPair(null,(RangeWeapon)55), Is.False);
            Assert.That(r.ProofRemaining, Is.Zero);
            Assert.That(r.Time, Is.Null);
        }

        [Test]
        public void SimultaneousPulsesAndTheReactionPhaseCommitOnceWithDistinctJournalKeys()
        {
            var r = Close();
            var order = Fire(RangeWeapon.Laser);
            Assert.That(r.OrderPair(null,RangeWeapon.Laser), Is.True);
            Assert.That(r.Issue(null,6,order), Is.True);
            Assert.That(r.Advance(r.Time), Is.True);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Tracking));
            var token = r.Time;
            Assert.That(r.Interrupt(token) && r.Advance(token), Is.True);
            var report = r.Last;
            Assert.That(report.Rays.Count, Is.EqualTo(2));
            Assert.That(report.Rays.Count(s => s.Friendly), Is.EqualTo(1));
            Assert.That(report.Events.Select(e => e.Time), Is.All.Zero);
            Assert.That(report.Events.Count, Is.EqualTo(2));
            Assert.That(report.Facts.Count(f => f.Notice==RangeNotice.Contact), Is.EqualTo(2));
            Assert.That(report.Facts.Count(f => f.Notice==RangeNotice.Interrupted), Is.EqualTo(1));
            Assert.That(r.Advance(token) || r.Interrupt(token) || r.Advance(r.Time), Is.False);
            Assert.That(r.Last, Is.SameAs(report));
            Assert.That(r.Own.DirectShots, Is.EqualTo(1));
            Assert.That(r.Own.Charge, Is.EqualTo(RangeArmament.Capacity-RangeArmament.Cost(order.Weapon)));
            Assert.That(r.Own.Heat, Is.EqualTo(RangeArmament.Heat(order.Weapon)));
            Run(r,3,order);
            Assert.That(r.Journal.Skip(2).Select(p => p.Work), Is.EqualTo(new[]
                {GunneryWork.Reload,GunneryWork.Reload,GunneryWork.Fire}));
            var facts = r.Journal.SelectMany(p => p.Facts).ToArray();
            Assert.That(facts.Select(f => f.Key).Distinct().Count(), Is.EqualTo(facts.Length));
            Assert.That(report.Weapon, Is.EqualTo(RangeWeapon.Laser));
        }

        [Test]
        public void ContinuousBeamPaysForEachStepAndCannotContinueAcrossCoolingOrPowerShortage()
        {
            var r = Close();
            var gun = r.Own;
            var beam = Fire(RangeWeapon.ContinuousLaser);
            var bank = gun.Equipment.Reserve.EnergyAccumulators.Single();
            int grant = (int)Math.Min(RangeArmament.Recharge,gun.Layout.Crew.Assess().Design.Power.PowerReserve);
            int charge = RangeArmament.Capacity, heat = 0, streak = 0, shots = 0;
            bool cooling = false, charging = false;
            for (int turn=0; turn<4; turn++)
            {
                Assert.That(r.Issue(r.Time,12,beam), Is.True);
                while (r.Resolving)
                {
                    Assert.That(r.Advance(r.Time), Is.True);
                    charge = Math.Min(RangeArmament.Capacity,charge+grant);
                    heat = Math.Max(0,heat-RangeArmament.Cooling);
                    if (gun.Work == GunneryWork.Fire)
                    {
                        charge -= RangeArmament.Cost(beam.Weapon);
                        heat += RangeArmament.Heat(beam.Weapon);
                        streak++;
                        shots++;
                        Assert.That(r.Last.Rays.Single().Age, Is.Zero);
                    }
                    else
                    {
                        cooling |= gun.Work == GunneryWork.Cooling;
                        charging |= gun.Work == GunneryWork.Charging;
                        streak = 0;
                        Assert.That(r.Last.Rays, Is.Empty);
                    }
                    Assert.That(heat, Is.InRange(0,100));
                    Assert.That(gun.Heat, Is.EqualTo(heat));
                    Assert.That(gun.Charge, Is.EqualTo(charge));
                    Assert.That(bank.StoredEnergyUnits, Is.EqualTo(charge));
                    Assert.That(gun.ContinuousSteps, Is.EqualTo(streak));
                }
            }
            Assert.That(cooling && charging, Is.True);
            Assert.That(gun.DirectShots, Is.EqualTo(shots));
            Assert.That(gun.Rounds, Is.EqualTo(8));
        }

        [Test]
        public void LosingTheBankInterruptsTheBeamButNotTheMechanicalBelt()
        {
            var r = Close();
            var beam = Fire(RangeWeapon.ContinuousLaser);
            Run(r,3,beam);
            int charge = r.Own.Charge;
            int shots = r.Own.DirectShots;
            Assert.That(r.Own.ContinuousSteps, Is.EqualTo(2));
            r.Own.Equipment.Reserve.ApplyDamage(100);
            Run(r,2,beam);
            Assert.That(r.Own.ContinuousSteps, Is.Zero);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.NoPower));
            Assert.That(r.Own.DirectShots, Is.EqualTo(shots));
            Assert.That(r.Own.Charge, Is.EqualTo(charge));
            Run(r,2,Fire(RangeWeapon.MachineGun));
            Assert.That(r.Own.Belt, Is.EqualTo(RangeArmament.Belt-RangeArmament.Burst));
        }

        [Test]
        public void ARealGunCrewFireInterruptsTheBeamAndForcesFreshTracking()
        {
            var r = Close();
            var beam = Fire(RangeWeapon.ContinuousLaser);
            Assert.That(r.OrderPair(null,RangeWeapon.Incendiary), Is.True);
            Run(r,9,beam);
            Assert.That(r.Own.Fires.Count, Is.EqualTo(1));
            Assert.That(r.Own.ContinuousSteps, Is.Positive);
            int shots = r.Own.DirectShots;
            Run(r,2,beam);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.NoCrew));
            Assert.That(r.Own.ContinuousSteps, Is.Zero);
            Assert.That(r.Own.DirectShots, Is.EqualTo(shots));
            Run(r,1,beam);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Tracking));
        }

        [Test]
        public void PlasmaKeepsItsFlightAcrossAnOrderSwitchAndAnArtilleryShellKeepsItsPayload()
        {
            var r = Close();
            Run(r,3,Fire(RangeWeapon.Piercing));
            var shell = r.Last.Flights.Single();
            Run(r,2,Fire(RangeWeapon.Plasma));
            var bolt = r.Last.Rays.Single();
            Assert.That(bolt.Age, Is.Zero);
            Assert.That(bolt.Until, Is.EqualTo(1));
            Assert.That(r.Last.Events, Is.Empty);
            Run(r,1,Fire(RangeWeapon.Laser));
            var next = r.Last.Rays.Single();
            Assert.That(next.Launch, Is.EqualTo(bolt.Launch));
            Assert.That(next.Start, Is.EqualTo(bolt.End));
            Assert.That(next.Until, Is.InRange(.01m,.99m));
            Assert.That(r.Last.Events.Single().Weapon, Is.EqualTo(RangeWeapon.Plasma));
            Assert.That(next.End, Is.EqualTo(r.Last.Events.Single().Strike.Point));
            Assert.That(r.Last.Flights.Single().Arc, Is.EqualTo(shell.Arc));
            Run(r,5,Hold);
            var old = r.Journal.SelectMany(p => p.Events).Single(e => e.Weapon==RangeWeapon.Piercing);
            Assert.That(old.Launch, Is.EqualTo(3));
            Assert.That(r.Own.Rounds, Is.EqualTo(7));
            Assert.That(r.Own.DirectShots, Is.EqualTo(1));
        }

        [Test]
        public void ABlindPlasmaTraceLastsToItsRatedEndpointWithoutAnnouncingHiddenContact()
        {
            var r = Observe();
            Run(r,1,Fire(RangeWeapon.Plasma));
            Run(r,1,new GunneryOrder(2100,weapon:RangeWeapon.Plasma,scout:ScoutOrder.Recall));
            Assert.That(r.Intel.Visual, Is.False);
            int launch = r.Tick;
            Run(r,3,Hold);
            var reports = r.Journal.Where(p => p.Tick>=launch).ToArray();
            var rays = reports.SelectMany(p => p.Rays).ToArray();
            Assert.That(rays.Select(ray => ray.Age), Is.EqualTo(new[] {0,1,2}));
            Assert.That(rays.Sum(ray => ray.Until), Is.EqualTo(
                RangeArmament.Reach(RangeWeapon.Plasma)/RangeArmament.PlasmaSpeed));
            Assert.That(reports.SelectMany(p => p.Events), Is.Empty);
            Assert.That(reports.SelectMany(p => p.Facts).Any(f => f.Notice==RangeNotice.Contact ||
                f.Notice==RangeNotice.Miss || f.Notice==RangeNotice.Plate), Is.False);
        }

        [Test]
        public void AFieldMachineGunConsumesThreeBeltsAndRequiresTwoFeedPhasesEachTime()
        {
            var r = Observe();
            var mg = Fire(RangeWeapon.MachineGun);
            Run(r,13,mg);
            Assert.That(r.Own.Belt, Is.Zero);
            Assert.That(r.Own.Belts, Is.EqualTo(2));
            Run(r,1,mg);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.BeltFeed));
            Assert.That(r.Own.Belt, Is.Zero);
            Assert.That(r.Own.Belts, Is.EqualTo(2));
            Run(r,1,mg);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.BeltFeed));
            Assert.That(r.Own.Belt, Is.EqualTo(RangeArmament.Belt));
            Assert.That(r.Own.Belts, Is.EqualTo(1));
            Run(r,45,mg);
            Assert.That(r.Journal.Count(p => p.Work==GunneryWork.BeltFeed), Is.EqualTo(4));
            Assert.That(r.Own.DirectShots*RangeArmament.Burst, Is.EqualTo(3*RangeArmament.Belt));
            Assert.That(r.Own.Belt+r.Own.Belts, Is.Zero);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Empty));
        }

        [Test]
        public void InterceptionConsumesOneBurstAtAVisiblePatrolAndNeverHitsTheHull()
        {
            var r = Close(false);
            Run(r,3,new GunneryOrder(1950));
            var intercept = new GunneryOrder(0,weapon:RangeWeapon.MachineGun,intercept:true);
            Run(r,9,intercept);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Tracking));
            decimal scout = r.Intel.EnemyPatrolX.Value;
            Run(r,1,intercept);
            var e = r.Last.Events.Single(x => x.Intercept);
            Assert.That(e.Strike.Point.X, Is.EqualTo(scout));
            Assert.That(e.Friendly && e.Strike.Hit, Is.True);
            Assert.That(e.Strike.Impact, Is.Null);
            Assert.That(r.Last.Facts.Count(f => f.Notice==RangeNotice.PatrolHit), Is.EqualTo(1));
            Assert.That(r.Intel.EnemyPatrolX, Is.Null);
            Run(r,1,intercept);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.NoFix));
            Assert.That(r.Own.Belt, Is.EqualTo(RangeArmament.Belt-RangeArmament.Burst));
        }

        [Test]
        public void PlateAndModuleFactsPointToTheirOwnFrozenEffectsEvenAfterJournalEviction()
        {
            var r = Close();
            Assert.That(r.OrderPair(null,RangeWeapon.HighExplosive), Is.True);
            Run(r,9,Hold);
            var report = r.Last;
            var facts = report.Facts.ToArray();
            Assert.That(facts.Count(f => f.Notice==RangeNotice.Plate), Is.EqualTo(3));
            Assert.That(facts.Count(f => f.Notice==RangeNotice.Compartment), Is.EqualTo(3));
            Assert.That(facts.Select(f => f.Time), Is.Ordered);
            foreach (var fact in facts)
            {
                Assert.That(fact.Key, Is.EqualTo((report.Turn,report.Phase,fact.Ordinal)));
                if (fact.Notice != RangeNotice.Compartment && fact.Notice != RangeNotice.Plate) continue;
                var impact = report.Events[fact.Index].Strike.Impact;
                Assert.That(fact.ModuleId, Is.EqualTo(fact.Notice == RangeNotice.Plate
                    ? impact.Plates[fact.Part].ModuleId : impact.Modules[fact.Part].ModuleId));
            }
            Run(r,65,Hold);
            Assert.That(r.Journal.Contains(report), Is.False);
            Assert.That(report.Facts, Is.EqualTo(facts));
            Assert.That(report.Events.Single().Strike.Impact.PlateRemaining, Is.EqualTo(70));
        }
    }
}
