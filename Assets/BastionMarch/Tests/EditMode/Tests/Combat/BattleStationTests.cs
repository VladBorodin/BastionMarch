using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleStationTests
    {
        private static GunneryOrder Roof => new(2100,weapon:RangeWeapon.HighExplosive);
        private static GunneryOrder Beam => new(2100,weapon:RangeWeapon.ContinuousLaser);
        private static GunneryOrder Hold => new(2100,fire:false);
        private static GunneryRange Start(bool practice=true) => new(practice,24,true,true,true);

        private static void Run(GunneryRange r,int count,GunneryOrder main,GunneryOrder? other=null)
        {
            Assert.That(r.Issue(r.Time,count,main,other),Is.True);
            for (int i=0;i<count;i++) Assert.That(r.Advance(r.Time),Is.True);
            Assert.That(r.Resolving,Is.False);
        }

        [Test]
        public void TwoStationsFireWithDifferentTeamsAndSeparateStoresInOnePhase()
        {
            var r=Start();
            var gun=r.Own;
            Assert.That(gun.Layout.Crew.Assignments.Single(t=>t.Current==gun.Equipment.Gun).Brigade.Number,
                Is.EqualTo(12));
            Assert.That(gun.Layout.Crew.Assignments.Single(t=>t.Current==gun.Equipment.TurretPost).Brigade.Number,
                Is.EqualTo(9));
            Run(r,3,Roof,Beam);
            var volley=r.Last;
            Assert.That(volley.Roof.Shots,Is.EqualTo(1));
            Assert.That(volley.Bow.Shots,Is.EqualTo(2));
            Assert.That(volley.Roof.Rounds,Is.EqualTo(7));
            Assert.That(volley.Bow.Charge,Is.EqualTo(80));
            Assert.That(volley.Bow.Heat,Is.EqualTo(42));
            Assert.That(volley.Flights.Single().Weapon,Is.EqualTo(RangeWeapon.HighExplosive));
            Assert.That(volley.Rays.Single().Weapon,Is.EqualTo(RangeWeapon.ContinuousLaser));
            Assert.That(volley.Facts.Where(f=>f.Notice==RangeNotice.Fired).Select(f=>f.ModuleId),
                Is.EquivalentTo(new Guid?[]{gun.Equipment.TurretPost.Id,gun.Equipment.Gun.Id}));
            Run(r,5,Beam,Roof);
            Assert.That(r.Last.Roof.Shots,Is.EqualTo(2));
            Assert.That(r.Last.Bow.Shots,Is.EqualTo(5));
            Assert.That(r.Journal[3].Roof.Work,Is.EqualTo(GunneryWork.Reload));
            Assert.That(r.Journal[3].Bow.Work,Is.EqualTo(GunneryWork.Fire));
            Assert.That(r.Journal[6].Bow.Work,Is.EqualTo(GunneryWork.Cooling));
            Assert.That(volley.Bow.Charge,Is.EqualTo(80));
            Assert.That(volley.Roof.Shots,Is.EqualTo(1));
        }

        [Test]
        public void SecondOrderCannotMoveDeployOrDoubleBookEitherGun()
        {
            var r=Start();
            Assert.That(r.Issue(null,3,Roof,Roof),Is.False);
            Assert.That(r.Issue(null,3,Beam,new GunneryOrder(2100,weapon:RangeWeapon.MachineGun)),Is.False);
            Assert.That(r.Issue(null,3,Beam,new GunneryOrder(2100,course:MarchOrder.Forward)),Is.False);
            Assert.That(r.Issue(null,3,Roof,new GunneryOrder(2100,scout:ScoutOrder.Send,
                weapon:RangeWeapon.Laser)),Is.False);
            Assert.That(r.Issue(null,3,Beam,new GunneryOrder(12)),Is.False);
            Assert.That(r.Tick,Is.Zero);
            Assert.That(r.Time,Is.Null);
            Assert.That(r.Own.Charge,Is.EqualTo(120));
            Assert.That(r.Journal,Is.Empty);
            Run(r,1,Roof,Beam);
            Assert.That(r.Last.Bow.Work,Is.EqualTo(GunneryWork.Tracking));
            Assert.That(r.Last.Roof.Work,Is.EqualTo(GunneryWork.Prepare));
        }

        [Test]
        public void NoOpticalFixBlocksOnlyDirectGun()
        {
            var r=Start(false);
            Assert.That(r.SetEnemy(null,false),Is.True);
            Run(r,3,Beam,Roof);
            Assert.That(r.Last.Bow.Work,Is.EqualTo(GunneryWork.NoFix));
            Assert.That(r.Last.Roof.Work,Is.EqualTo(GunneryWork.Fire));
            Assert.That(r.Own.Charge,Is.EqualTo(120));
            Assert.That(r.Last.Facts.Single(f=>f.Notice==RangeNotice.Fired).ModuleId,
                Is.EqualTo(r.Own.Equipment.TurretPost.Id));
            Run(r,8,Hold);
            Assert.That(r.Journal.SelectMany(j=>j.Events),Is.Empty);
            Assert.That(r.Journal.SelectMany(j=>j.Facts).Any(f=>f.Notice==RangeNotice.Contact ||
                f.Notice==RangeNotice.Miss || f.Notice==RangeNotice.Blast),Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LossOfOneWeaponStationDoesNotDisableTheOther(bool bowLost)
        {
            var r=Start();
            var gun=r.Own;
            (bowLost ? gun.Equipment.Gun : gun.Equipment.TurretPost).ApplyDamage(100);
            Run(r,1,Hold);
            Assert.That(gun.DirectOperable,Is.EqualTo(!bowLost));
            Assert.That(gun.Operable,Is.EqualTo(bowLost));
            Run(r,3,Roof,Beam);
            Assert.That(gun.DirectShots,Is.EqualTo(bowLost ? 0 : 2));
            Assert.That(gun.Shots,Is.EqualTo(bowLost ? 1 : 0));
            Assert.That((bowLost ? r.Last.Bow : r.Last.Roof).Work,Is.EqualTo(GunneryWork.NoCrew));
        }

        [Test]
        public void ReloadContinuesUnderDirectFireAndRefocusingPreservesTheOldShell()
        {
            var r=Start();
            Run(r,3,Roof);
            Assert.That(r.Own.ReloadLeft,Is.EqualTo(2));
            Run(r,2,Beam);
            Assert.That(r.Own.ReloadLeft,Is.Zero);
            Assert.That(r.Last.Roof.Work,Is.EqualTo(GunneryWork.Reload));
            Assert.That(r.Last.Bow.Work,Is.EqualTo(GunneryWork.Fire));
            Run(r,4,Beam,new GunneryOrder(2100,weapon:RangeWeapon.Piercing));
            Assert.That(r.Last.Events.Any(e=>e.Weapon==RangeWeapon.HighExplosive),Is.True);
            Assert.That(r.Last.Flights.Any(f=>f.Weapon==RangeWeapon.Piercing),Is.True);
            Assert.That(r.Last.Events.All(e=>e.Friendly && e.Strike.Impact==null),Is.True);
        }

        [Test]
        public void ReactionCommitsBothShotsOnlyOnce()
        {
            var r=Start();
            Assert.That(r.Issue(null,6,Roof,Beam),Is.True);
            Assert.That(r.Advance(r.Time) && r.Advance(r.Time),Is.True);
            var token=r.Time;
            Assert.That(r.Interrupt(token) && r.Advance(token),Is.True);
            var result=r.Last;
            Assert.That(result.Facts.Count(f=>f.Notice==RangeNotice.Fired),Is.EqualTo(2));
            Assert.That(result.Interrupted && !r.Resolving,Is.True);
            Assert.That(r.Advance(token) || r.Issue(token,3,Roof,Beam),Is.False);
            Assert.That(r.Own.Charge,Is.EqualTo(80));
            Assert.That(r.Own.Rounds,Is.EqualTo(7));
            Assert.That(r.Last,Is.SameAs(result));
        }

        [Test]
        public void PracticeIgnitionIsSingleUseAndPlanningDoesNotBurnAnything()
        {
            var blind=Start(false);
            Assert.That(blind.DrillMagazine(null),Is.False);
            var calibration=new GunneryRange(true,24,true,true);
            Assert.That(calibration.Issue(null,3,Roof,Beam) || calibration.DrillMagazine(null),Is.False);
            Assert.Throws<ArgumentException>(()=>new GunneryRange(true,24,battleStations:true));
            var r=Start();
            int hp=r.Own.Equipment.Store.CurrentDurability;
            Assert.That(r.DrillMagazine(null),Is.True);
            Assert.That(r.DrillMagazine(null),Is.False);
            Assert.That(r.DrillQueued,Is.True);
            Assert.That(r.Own.Equipment.Store.CurrentDurability,Is.EqualTo(hp));
            Assert.That(r.Own.Hazards.Phase,Is.Zero);
            Assert.That(r.Issue(null,1,Hold),Is.True);
            var token=r.Time;
            Assert.That(r.SetEmergency(token,RangeEmergency.SaveMagazine),Is.False);
            Assert.That(r.Advance(token),Is.True);
            var alarm=r.Last.Hazards;
            Assert.That(alarm.Drill && !r.DrillQueued,Is.True);
            Assert.That(alarm.MagazineCountdown,Is.EqualTo(4));
            Assert.That(r.Advance(token) || r.DrillMagazine(r.Time),Is.False);
            Assert.That(r.SetEmergency(r.Time,RangeEmergency.SaveMagazine),Is.True);
            Run(r,2,Hold);
            Assert.That(r.Last.Hazards.Saved,Is.True);
            Assert.That(r.Last.Facts.Count(f=>f.Notice==RangeNotice.StockSaved),Is.EqualTo(1));
            Assert.That(r.Own.Magazines,Is.EqualTo(2));
            Assert.That(alarm.MagazineCountdown,Is.EqualTo(4));
        }
    }
}
