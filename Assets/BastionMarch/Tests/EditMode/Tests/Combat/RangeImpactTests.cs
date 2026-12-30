using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class RangeImpactTests
    {
        private static readonly BattlePosition Point = new(1507.5m,GunneryArc.Deck+8);
        private static BastionHullFace Roof(int x = 10) => new(new GridPosition(x,3),GridDirection.Up);
        private static GunneryOrder Hold => new(0,fire:false);

        private sealed class Drill
        {
            public readonly FirstMarchBattery Battery = FirstMarchBattery.Create(MarchChassis.Tracked,convoy:true);
            public readonly FirstMarchCrew Crew;
            public readonly RangeImpactResolver Resolver;
            public Drill()
            {
                Crew = new FirstMarchCrew(Battery);
                Resolver = new RangeImpactResolver(Battery,Crew);
            }

            public RangeImpact Hit(RangeWeapon weapon, int x = 10) => Resolver.Apply(Roof(x),Point,weapon);

            public RangeFireReport Step()
            {
                Assert.That(Resolver.TryAdvance(Resolver.Fires.Phase+1), Is.True);
                return Resolver.Fires;
            }
        }

        private static void Run(GunneryRange r, int phases, GunneryOrder order)
        {
            Assert.That(r.Issue(r.Time,phases,order), Is.True);
            for (int i=0; i<phases; i++) Assert.That(r.Advance(r.Time), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyProofPairRetainsSpallPlateDamageAndTurretIdentity(bool mobile)
        {
            var r = new GunneryRange(true,24,mobile);
            Assert.That(r.Own.Fires.Sites, Is.Empty);
            if (!mobile) Assert.That(r.OrderPair(null,RangeWeapon.Incendiary), Is.False);
            Assert.That(r.OrderPair(null), Is.True);
            Run(r,12,Hold);
            Run(r,12,Hold);
            var hits = r.Journal.SelectMany(p => p.Events).Select(e => e.Strike).ToArray();
            Assert.That(hits.Select(h => h.ModuleId), Is.All.EqualTo(r.Own.Equipment.TurretPost.Id));
            Assert.That(hits.Select(h => h.PlateDamage), Is.EqualTo(new[] {42,42}));
            Assert.That(hits.Select(h => h.Damage), Is.EqualTo(new[] {39,45}));
            Assert.That(hits.Select(h => h.Impact.PlateRemaining), Is.EqualTo(new[] {58,16}));
            Assert.That(r.Journal.SelectMany(p => p.Fires.Sites), Is.Empty);
        }

        [Test]
        public void InvalidFaceWeaponOrSecondOwnerCannotMutateTheBattery()
        {
            var d = new Drill();
            var inside = new BastionHullFace(new GridPosition(10,2),GridDirection.Up);
            Assert.Throws<ArgumentException>(() => d.Resolver.Apply(inside,Point,RangeWeapon.Incendiary));
            Assert.Throws<ArgumentOutOfRangeException>(() => d.Hit((RangeWeapon)99));
            Assert.Throws<InvalidOperationException>(() => new RangeImpactResolver(d.Battery,d.Crew));
            var active = new GunneryRange(true,24,true).Own;
            Assert.Throws<InvalidOperationException>(() =>
                new RangeImpactResolver(active.Equipment,active.Layout.Crew));
            Assert.That(d.Battery.Hull.TryGetBaseArmor(Roof(),out var plate), Is.True);
            Assert.That(plate.IsIntact, Is.True);
            Assert.That(d.Resolver.TryAdvance(0) || d.Resolver.TryAdvance(2), Is.False);
            Assert.That(d.Step().Sites, Is.Empty);
            Assert.That(d.Resolver.Repair.Hits, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PiercingCanOnlyReachTheNextCellAlongTheNormalWithTheRemainingBudget(bool partition)
        {
            var d = new Drill();
            if (partition)
                Assert.That(d.Battery.Hull.TryConfigurePartitionArmor(
                    new ArmorLayerDefinition("test",100,40,0,1)), Is.True);
            var hit = d.Hit(RangeWeapon.Piercing);
            Assert.That(hit.Penetrated, Is.True);
            Assert.That(hit.Plates.Count, Is.EqualTo(1));
            Assert.That(hit.PlateDamage, Is.EqualTo(30));
            Assert.That(hit.ModuleId, Is.EqualTo(d.Battery.TurretPost.Id));
            Assert.That(hit.Modules[0].Damage, Is.EqualTo(53));
            Assert.That(hit.Modules.Count, Is.EqualTo(partition ? 1 : 2));
            Assert.That(d.Battery.Helm.CurrentDurability, Is.EqualTo(
                d.Battery.Helm.Definition.MaxDurability-(partition ? 0 : 27)));
            Assert.That(d.Battery.Reserve.CurrentDurability, Is.EqualTo(100));
            Assert.That(d.Battery.FirePump.CurrentDurability, Is.EqualTo(100));
            long partitionDamage = 0;
            if (partition)
            {
                var wall = new GridBoundarySegment(new GridPosition(10,3),new GridPosition(10,2));
                Assert.That(d.Battery.Hull.TryGetPartitionArmor(wall,out var armor), Is.True);
                partitionDamage = 100-armor.CurrentIntegrity;
                Assert.That(partitionDamage, Is.EqualTo(27));
            }
            Assert.That(hit.Damage+hit.PlateDamage+partitionDamage,
                Is.EqualTo(RangeImpactResolver.Profile(hit.Weapon).KineticUnits));
        }

        [TestCase(RangeWeapon.HighExplosive, 30, 26, false)]
        [TestCase(RangeWeapon.Plasma, 20, 42, true)]
        public void AreaProfilesHaveSeparateCentralAndNeighboringPlateShares(
            RangeWeapon weapon, int plate, int center, bool burns)
        {
            var d = new Drill();
            var hit = d.Hit(weapon);
            Assert.That(hit.Weapon, Is.EqualTo(weapon));
            Assert.That(hit.Point, Is.EqualTo(Point));
            Assert.That(hit.Plates.Select(p => p.Face), Is.EqualTo(new[] {Roof(),Roof(9),Roof(11)}));
            Assert.That(hit.Plates.Select(p => p.Damage), Is.All.EqualTo(plate));
            Assert.That(hit.Plates.Select(p => p.ModuleId), Is.EqualTo(hit.Modules.Select(m => (Guid?)m.ModuleId)));
            Assert.That(hit.Modules.Select(m => m.Damage), Is.EqualTo(new[] {center,8,8}));
            Assert.That(hit.Modules.Select(m => m.ModuleId), Is.EqualTo(new[] {
                d.Battery.TurretPost.Id,d.Battery.Reserve.Id,d.Battery.FirePump.Id }));
            Assert.That(hit.Damage, Is.EqualTo(center+16));
            Assert.That(hit.Ignited, Is.EqualTo(burns));
            var fires = d.Step();
            Assert.That(fires.Count, Is.EqualTo(burns ? 1 : 0));
            Assert.That(d.Resolver.Repair.Hits.Count, Is.EqualTo(3));
        }

        [Test]
        public void FragmentsAtTwoCellsOfOneWorkshopProduceOneDurabilityChange()
        {
            var d = new Drill();
            var face = new BastionHullFace(new GridPosition(3,0),GridDirection.Down);
            var hit = d.Resolver.Apply(face,Point,RangeWeapon.HighExplosive);
            Assert.That(hit.Plates.Count, Is.EqualTo(3));
            Assert.That(hit.Modules.Count, Is.EqualTo(2));
            Assert.That(hit.Modules.Single(m => m.ModuleId == d.Battery.Shops.Id).Damage, Is.EqualTo(34));
            d.Step();
            Assert.That(d.Resolver.Repair.Hits.Count, Is.EqualTo(2));
        }

        [Test]
        public void PlasmaMeltsTheAdjacentStepAndNeverSearchesBehindAnEmptyCell()
        {
            var d = new Drill();
            var nose = new BastionHullFace(new GridPosition(15,0),GridDirection.Right);
            var hit = d.Resolver.Apply(nose,Point,RangeWeapon.Plasma);
            Assert.That(hit.Plates.Count, Is.EqualTo(2));
            Assert.That(hit.Plates[1].Face, Is.EqualTo(
                new BastionHullFace(new GridPosition(14,1),GridDirection.Right)));
            Assert.That(hit.Plates[1].ModuleId, Is.Null);
            Assert.That(hit.Modules.Count, Is.EqualTo(1));
            Assert.That(hit.ModuleId, Is.EqualTo(d.Battery.Gun.Id));
            var roof = new BastionHullFace(new GridPosition(12,2),GridDirection.Up);
            Assert.That(d.Battery.Hull.TryGetModuleAt(roof.Cell,out _), Is.False);
            Assert.That(d.Battery.Hull.TryGetModuleAt(new GridPosition(12,1),out var beneath), Is.True);
            var empty = d.Resolver.Apply(roof,Point,RangeWeapon.Incendiary);
            Assert.That(empty.Modules, Is.Empty);
            Assert.That(empty.Ignited, Is.False);
            Assert.That(beneath.CurrentDurability, Is.EqualTo(beneath.Definition.MaxDurability));
        }

        [Test]
        public void MachineGunIsStoppedByTheLastIntactPlateAndReachesAnExistingOpening()
        {
            var d = new Drill();
            Assert.That(d.Battery.Hull.TryApplyBaseArmorDamage(Roof(),99,out _), Is.True);
            var stopped = d.Hit(RangeWeapon.MachineGun);
            Assert.That(stopped.PlateDamage, Is.EqualTo(1));
            Assert.That(stopped.PlateRemaining, Is.Zero);
            Assert.That(stopped.Penetrated, Is.False);
            Assert.That(stopped.Modules, Is.Empty);
            var passed = d.Hit(RangeWeapon.MachineGun);
            Assert.That(passed.Penetrated, Is.True);
            Assert.That(passed.PlateDamage, Is.Zero);
            Assert.That(passed.Damage, Is.EqualTo(8));
            Assert.That(d.Battery.TurretPost.CurrentDurability, Is.EqualTo(92));
        }

        [Test]
        public void HeatStaysOnTheExactFaceCoolsOffAndOnlyAccumulatesOnRealContacts()
        {
            var d = new Drill();
            var roof = Roof(11);
            var front = new BastionHullFace(roof.Cell,GridDirection.Right);
            var first = d.Hit(RangeWeapon.Laser,11);
            d.Step();
            Assert.That(first.Heat, Is.EqualTo(12));
            Assert.That(d.Resolver.HeatAt(front), Is.Zero);
            var side = d.Resolver.Apply(front,Point,RangeWeapon.ContinuousLaser);
            Assert.That(side.Heat, Is.EqualTo(10));
            d.Step();
            Assert.That(d.Resolver.HeatAt(roof), Is.EqualTo(9));
            Assert.That(d.Resolver.TryAdvance(2) || d.Resolver.TryAdvance(4), Is.False);
            Assert.That(d.Resolver.HeatAt(roof), Is.EqualTo(9));
            for (int i=0; i<4; i++) d.Step();
            Assert.That(d.Resolver.HeatAt(front), Is.Zero);
            Assert.That(d.Resolver.HeatAt(roof), Is.Zero);
            Assert.That(first.Heat, Is.EqualTo(12));
        }

        [Test]
        public void ContinuousBeamReleasesStoredHeatOnceWithoutReusingIt()
        {
            var d = new Drill();
            for (int i=1; i<=2; i++)
            {
                var stopped = d.Hit(RangeWeapon.ContinuousLaser);
                Assert.That(stopped.Heat, Is.EqualTo(10*i));
                Assert.That(stopped.Damage, Is.Zero);
                Assert.That(stopped.BurnThrough || stopped.Penetrated, Is.False);
                d.Step();
            }
            var burn = d.Hit(RangeWeapon.ContinuousLaser);
            Assert.That(burn.Heat, Is.Zero);
            Assert.That(burn.BurnThrough && burn.Penetrated && burn.Ignited, Is.True);
            Assert.That(burn.Damage, Is.EqualTo(30));
            Assert.That(100-burn.PlateRemaining+burn.Damage, Is.EqualTo(90));
            d.Step();
            var next = d.Hit(RangeWeapon.ContinuousLaser);
            Assert.That(next.BurnThrough, Is.False);
            Assert.That(next.Damage, Is.Zero);
            Assert.That(next.Heat, Is.EqualTo(10));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FireTakesTheLocalCrewOffDutyAndWorkingFoamShortensSuppression(bool pump)
        {
            var d = new Drill();
            if (!pump) d.Battery.FirePump.ApplyDamage(100);
            var turret = d.Battery.TurretPost;
            var gunner = d.Crew.Assignments.Single(a => a.Current == turret);
            var hit = d.Hit(RangeWeapon.Incendiary);
            Assert.That(hit.Damage, Is.EqualTo(12));
            var ignition = d.Step();
            var start = ignition.Sites.Single();
            Assert.That(start.ModuleId, Is.EqualTo(turret.Id));
            Assert.That(start.Intensity, Is.EqualTo(6));
            Assert.That(start.Fighting && !gunner.Working, Is.True);
            Assert.That(start.TeamNumber, Is.EqualTo(gunner.Brigade.Number));
            Assert.That(start.Damage, Is.Zero);
            Assert.That(d.Resolver.TryAdvance(1), Is.False);
            Assert.That(d.Resolver.Fires, Is.SameAs(ignition));
            var next = d.Step().Sites.Single();
            Assert.That(next.Pump, Is.EqualTo(pump));
            Assert.That(next.Damage, Is.EqualTo(6));
            Assert.That(next.Intensity, Is.EqualTo(pump ? 3 : 4));
            Assert.That(next.Morale, Is.LessThan(start.Morale));
            if (!pump) Assert.That(d.Step().Count, Is.EqualTo(1));
            var end = d.Step();
            Assert.That(end.Count, Is.Zero);
            Assert.That(end.Extinguished, Is.EqualTo(1));
            Assert.That(end.Sites.Single().Intensity, Is.Zero);
            Assert.That(gunner.Working, Is.True);
            Assert.That(turret.CurrentDurability, Is.EqualTo(pump ? 79 : 76));
            Assert.That(d.Step().Sites, Is.Empty);
            Assert.That(ignition.Sites.Single().Intensity, Is.EqualTo(6));
            Assert.That(hit.Modules.Single().After, Is.EqualTo(88));
        }

        [Test]
        public void ConcurrentFiresCompeteForOnePumpInStableDeckOrder()
        {
            var d = new Drill();
            d.Hit(RangeWeapon.Incendiary);
            d.Hit(RangeWeapon.Incendiary,8);
            Assert.That(d.Step().Count, Is.EqualTo(2));
            var burning = d.Step();
            Assert.That(burning.Sites.Single(s => s.Pump).ModuleId, Is.EqualTo(d.Battery.Radio.Id));
            Assert.That(burning.Sites.Select(s => s.Intensity), Is.EqualTo(new[] {3,4}));
            Assert.That(burning.Damage, Is.EqualTo(12));
            Assert.That(d.Step().Sites.Single(s => s.Pump).ModuleId, Is.EqualTo(d.Battery.TurretPost.Id));
        }

        [Test]
        public void ARepeatedStrikeCannotPostponeBurningOrMakeAWreckRepairable()
        {
            var d = new Drill();
            d.Hit(RangeWeapon.Incendiary);
            d.Step();
            d.Hit(RangeWeapon.Incendiary);
            var burn = d.Step();
            Assert.That(burn.Sites.Single().Damage, Is.EqualTo(6));
            Assert.That(d.Resolver.Repair.Hits.Single().DamagedAgain, Is.True);
            d.Battery.TurretPost.ApplyDamage(100);
            Assert.That(d.Hit(RangeWeapon.Incendiary).Ignited, Is.False);
            var wreck = d.Step();
            Assert.That(wreck.Sites.Single().Destroyed, Is.True);
            Assert.That(wreck.Count+wreck.Extinguished+wreck.Damage, Is.Zero);
            for (int i=0; i<12; i++) d.Step();
            Assert.That(d.Battery.TurretPost.CurrentDurability, Is.Zero);
            Assert.That(d.Resolver.Repair.Kits, Is.EqualTo(3));
        }

        [Test]
        public void PanicKeepsTheTeamAtTheFireAndARealPatchIsNeededToResumeWork()
        {
            var d = new Drill();
            var turret = d.Battery.TurretPost;
            var gunners = d.Crew.Assignments.Single(a => a.Current == turret);
            turret.ApplyDamage(67);
            d.Hit(RangeWeapon.Incendiary);
            d.Step();
            Assert.That(gunners.Panicked, Is.True);
            Assert.That(d.Step().Sites.Single().Fighting, Is.True);
            Assert.That(d.Step().Extinguished, Is.EqualTo(1));
            Assert.That(gunners.Current, Is.SameAs(turret));
            Assert.That(gunners.Working || d.Crew.IsPatched(turret), Is.False);
            for (int i=0; i<16 && !d.Crew.IsPatched(turret); i++) d.Step();
            Assert.That(d.Crew.IsPatched(turret) && gunners.Working, Is.True);
            Assert.That(gunners.Panicked, Is.False);
            Assert.That(d.Resolver.Repair.Kits, Is.EqualTo(2));
        }

        [Test]
        public void RealBatteryCannotPrepareWhileBurningAndAStaleTokenCannotExtinguishIt()
        {
            var r = new GunneryRange(true,24,true,true);
            Assert.That(r.OrderPair(null,RangeWeapon.Incendiary), Is.True);
            Run(r,9,Hold);
            var ignition = r.Last;
            Assert.That(ignition.Events.Single().Strike.Impact.Ignited, Is.True);
            Assert.That(ignition.Fires.Sites.Single().Fighting, Is.True);
            Assert.That(r.Own.Operable, Is.False);
            Assert.That(r.Issue(r.Time,3,new GunneryOrder(2100)), Is.True);
            var token = r.Time;
            Assert.That(r.Advance(token), Is.True);
            Assert.That(r.Advance(token), Is.False);
            Assert.That(r.Last.Fires.Count, Is.EqualTo(1));
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.NoCrew));
            Assert.That(r.Advance(r.Time), Is.True);
            Assert.That(r.Last.Fires.Extinguished, Is.EqualTo(1));
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.NoCrew));
            Assert.That(r.Own.Operable, Is.True);
            Assert.That(r.Advance(r.Time), Is.True);
            Assert.That(r.Last.Work, Is.EqualTo(GunneryWork.Prepare));
            Assert.That(ignition.Fires.Count, Is.EqualTo(1));
        }

        [TestCase(RangeWeapon.Incendiary)]
        [TestCase(RangeWeapon.Laser)]
        [TestCase(RangeWeapon.Plasma)]
        public void TheOtherSideNeverDisclosesPlateOrInteriorSnapshots(RangeWeapon weapon)
        {
            var r = new GunneryRange(true,24,true,true);
            Run(r,12,new GunneryOrder(2100,weapon:weapon));
            var hits = r.Journal.SelectMany(p => p.Events).Where(e => e.Friendly && e.Strike.Hit).ToArray();
            Assert.That(hits, Is.Not.Empty);
            Assert.That(hits.All(e => e.Strike.Impact == null && !e.Strike.ModuleId.HasValue &&
                e.Strike.PlateDamage == 0 && e.Strike.Damage == 0), Is.True);
            Assert.That(r.Journal.SelectMany(p => p.Fires.Sites), Is.Empty);
        }
    }
}
