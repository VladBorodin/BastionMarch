using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationBallisticsTests
    {
        private const double Precision=1e-7;
        private static OpPose West() => new(new OperationHull(OpFrame.Tracked),1500);
        private static OpPose East() => new(new OperationHull(OpFrame.Tracked),2100,true);

        private static OpContact Contact(OpTrajectory path,OpPose target)
        {
            Assert.That(path.Valid,Is.True,path.Error);
            for (int age=0;age<path.Duration;age++)
            {
                var pose=new OpPose(target.Hull,target.X+target.Velocity*age,target.East,
                    target.Y,target.Pitch,target.Velocity);
                var contact=OperationBallistics.Trace(path,age,pose);
                if (contact.Ended) return contact;
                Assert.That(contact.Hit,Is.False);
            }
            throw new InvalidOperationException("The flight did not end.");
        }

        private static OpContact Fire(OpPose target,OpPoint local,RangeWeapon weapon,int angle=0)
        {
            var path=OperationBallistics.Aim(West(),target.World(local),weapon,angle);
            var hit=Contact(path,target);
            Assert.That(hit.Hit,Is.True);
            return hit;
        }

        private static int TotalHp(OperationHull h) => h.TurretHp+h.GunHp+h.DriveHp+
            h.Panels.Sum(p=>p.Hp)+h.Rooms.Sum(r=>r.Hp)+h.Walls.Sum(w=>w.Hp);

        private static OpStrike Apply(OpPose target,OpContact hit,RangeWeapon weapon)
        {
            int before=TotalHp(target.Hull);
            var result=OperationBallistics.Apply(target.Hull,hit,weapon);
            Assert.That(result.Unspent,Is.InRange(0,result.Energy));
            Assert.That(before-TotalHp(target.Hull)+result.SealDamage,Is.EqualTo(result.Energy-result.Unspent));
            return result;
        }

        private static OpPanel BowSlope(OpPose pose,int deck=1) =>
            pose.Hull.Panels.Single(p=>p.Normal.X>0 && p.Start.Y==2*deck);

        [TestCase(0)]
        [TestCase(38)]
        [TestCase(50)]
        [TestCase(65)]
        public void BothBanksUseWorldElevationAndTheActualMuzzle(int angle)
        {
            foreach (OpFrame frame in Enum.GetValues(typeof(OpFrame)))
            foreach (bool east in new[]{false,true})
            foreach (double distance in new[]{180d,600d,2880d})
            {
                var h=new OperationHull(frame);
                double x=east ? 3240 : 360;
                var src=new OpPose(h,x,east,2,east ? -4 : 5,east ? -7 : 6);
                foreach (RangeWeather weather in Enum.GetValues(typeof(RangeWeather)))
                foreach (double y in new[]{0d,7d})
                {
                    var aim=new OpPoint(x+(east ? -distance : distance),y);
                    var path=OperationBallistics.Aim(src,aim,RangeWeapon.Standard,angle,weather);
                    Assert.That(path.Valid,Is.True,path.Error);
                    var axis=src.WorldVector(new OpPoint(1,0).Rotated(path.LocalAngle));
                    var muzzle=src.World(h.TurretPivot)+axis*h.BarrelLength;
                    Assert.That((path.Muzzle-muzzle).Length,Is.LessThan(Precision));
                    Assert.That((path.Tangent(0).Unit-axis).Length,Is.LessThan(Precision));
                    if (angle!=0) Assert.That(path.Elevation,Is.EqualTo(angle).Within(Precision));
                    Assert.That((path.At(path.AimTime)-aim).Length,Is.LessThan(Precision));
                    Assert.That(path.At(path.Duration).Y,Is.EqualTo(0).Within(Precision));
                    Assert.That(path.Acceleration.X,Is.EqualTo((double)GunneryWeather.Acceleration(weather)));
                }
            }
        }

        [TestCase(RangeWeapon.Piercing,2880)]
        [TestCase(RangeWeapon.Plasma,600)]
        public void VelocityEstimateLeadsTheShotButDoesNotGuaranteeContact(RangeWeapon weapon,int range)
        {
            var src=West();
            const double speed=26;
            var t=new OpPose(new OperationHull(OpFrame.Gravity),src.X+range,true,2,2,speed);
            var aim=new OpPoint(t.X,6);
            var path=OperationBallistics.Aim(src,aim,weapon,0,RangeWeather.WestWind,speed);
            Assert.That(path.Instant,Is.False);
            Assert.That(path.AimTime,Is.GreaterThan(1d));
            var hit=Contact(path,t);
            Assert.That(hit.Hit,Is.True);
            Assert.That(hit.Time,Is.InRange(0d,1d));
            var expected=t.LocalVector(path.Tangent(hit.PathTime)-new OpPoint(speed,0)).Unit;
            Assert.That((hit.Direction-expected).Length,Is.LessThan(Precision));
            Assert.That((hit.Point-t.World(hit.Local,hit.PathTime)).Length,Is.LessThan(Precision));
            var prediction=aim+new OpPoint(path.AimTime*speed,0);
            Assert.That((path.At(path.AimTime)-prediction).Length,Is.LessThan(Precision));
            if (weapon==RangeWeapon.Plasma)
            {
                // A flat shot can still catch a target moving along its ray.
                // Check the actual altitude again as it crosses the target.
                Assert.That(Contact(path,new OpPose(t.Hull,t.X,true,11,2,speed)).Hit,Is.False);
            }
            else
            {
                Assert.That(Contact(path,new OpPose(t.Hull,t.X,true,2,2,-speed)).Hit,Is.False);
                Assert.That(Contact(OperationBallistics.Aim(src,aim,weapon),t).Hit,Is.False);
            }
        }

        [Test]
        public void InvalidOrObstructedOrdersHaveNoLaunch()
        {
            var s=West();
            var point=new OpPoint(2100,6);
            var shortOfRoof=s.World(s.Hull.TurretPivot).X+12;
            Assert.That(OperationBallistics.Aim(s,new OpPoint(shortOfRoof,0),RangeWeapon.Standard,38).Error,
                Is.EqualTo("op.blocked"));
            Assert.That(OperationBallistics.Aim(s,point,RangeWeapon.Standard,42).Error,Is.EqualTo("op.arc"));
            Assert.That(OperationBallistics.Aim(s,new OpPoint(s.X-50,6),RangeWeapon.Standard).Valid,Is.False);
            Assert.That(OperationBallistics.Aim(s,new OpPoint(double.NaN,6),RangeWeapon.Laser).Valid,Is.False);
            Assert.That(OperationBallistics.Aim(s,new OpPoint(2700,6),RangeWeapon.Laser).Error,
                Is.EqualTo("op.range"));
        }

        [Test]
        public void TracingAndPreviewLeaveBothHullsUntouchedAndTheReceiptCanOnlyBeSpentOnce()
        {
            var s=West();
            var t=East();
            int shells=s.Hull.Shells,life=TotalHp(t.Hull);
            var aim=t.World(t.Hull.TurretPivot);
            var path=OperationBallistics.Aim(s,aim,RangeWeapon.Piercing);
            var hit=Contact(path,t);
            var preview=Contact(OperationBallistics.Aim(s,aim,RangeWeapon.Piercing),t);
            Assert.That(hit.Part,Is.EqualTo(OpRole.Turret));
            Assert.That(hit.Point,Is.EqualTo(preview.Point));
            Assert.That(s.Hull.Shells,Is.EqualTo(shells));
            Assert.That(t.Hull.Scars,Is.Empty);
            Assert.That(TotalHp(t.Hull),Is.EqualTo(life));
            Assert.Throws<ArgumentException>(()=>OperationBallistics.Apply(s.Hull,hit,path.Weapon));
            Assert.Throws<ArgumentException>(()=>OperationBallistics.Apply(t.Hull,hit,RangeWeapon.Laser));
            var strike=Apply(t,hit,path.Weapon);
            int after=TotalHp(t.Hull),marks=t.Hull.Scars.Count;
            Assert.That(strike.GearDamage,Is.GreaterThan(0));
            Assert.That(OperationBallistics.Apply(t.Hull,hit,path.Weapon),Is.EqualTo(strike));
            Assert.That(TotalHp(t.Hull),Is.EqualTo(after));
            Assert.That(t.Hull.Scars.Count,Is.EqualTo(marks));
        }

        [Test]
        public void RicochetReflectsAcrossTheRealSlopeAndSparesInterior()
        {
            var t=East();
            var panel=BowSlope(t,2);
            var point=(panel.Start+panel.End)*.5;
            var hit=Fire(t,point,RangeWeapon.MachineGun);
            Assert.That(hit.Time,Is.Zero);
            Assert.That(hit.Normal,Is.EqualTo(panel.Normal));
            Assert.That(hit.Incidence,Is.GreaterThan(65d));
            var strike=Apply(t,hit,RangeWeapon.MachineGun);
            Assert.That(strike.Mark,Is.EqualTo(OpMark.Ricochet));
            Assert.That(strike.Damage,Is.Zero);
            Assert.That(strike.WallDamage,Is.Zero);
            Assert.That(OpPoint.Dot(strike.Reflection,panel.Normal),
                Is.EqualTo(-OpPoint.Dot(hit.Direction,panel.Normal)).Within(Precision));
            var mark=t.Hull.Scars.Single();
            Assert.That((mark.Point-point).Length,Is.LessThan(Precision));
            Assert.That(mark.Direction,Is.EqualTo(hit.Direction));
        }

        [Test]
        public void WeldSharesOneImpactBetweenTheTwoAdjoiningPlates()
        {
            var t=East();
            var panel=BowSlope(t);
            var hit=Fire(t,panel.Start,RangeWeapon.Laser);
            var strike=Apply(t,hit,RangeWeapon.Laser);
            var touched=t.Hull.Panels.Where(p=>p.Hp<p.MaxHp).ToArray();
            Assert.That(touched.Length,Is.EqualTo(2));
            Assert.That(touched.All(p=>p.Start.Equals(panel.Start) || p.End.Equals(panel.Start)),Is.True);
            Assert.That(touched.Sum(p=>p.MaxHp-p.Hp),Is.EqualTo(strike.ArmorDamage));
            Assert.That(strike.Damage,Is.Zero);
        }

        [Test]
        public void ConcentratedHeatBurnsThroughLocallyAndAnAdjacentRoundStillMeetsArmor()
        {
            var t=East();
            var panel=BowSlope(t);
            var point=(panel.Start+panel.End)*.5;
            Assert.That(t.Hull.RoomAt(point),Is.Null);
            const RangeWeapon beam=RangeWeapon.ContinuousLaser;
            OpStrike Heat() => Apply(t,Fire(t,point,beam),beam);
            Assert.That(Heat().Mark,Is.EqualTo(OpMark.Scorch));
            double first=panel.Heat;
            Assert.That(Heat().Mark,Is.EqualTo(OpMark.Melt));
            Assert.That(panel.Heat,Is.GreaterThan(first));
            var third=Heat();
            Assert.That(third.Penetrated,Is.True);
            Assert.That(third.ThroughHole,Is.False);
            Assert.That(third.Damage,Is.GreaterThan(0));
            Assert.That(t.Hull.Rooms[third.RoomId].Fire,Is.GreaterThan(0));
            Assert.That(panel.Hp,Is.GreaterThan(0));
            var hole=t.Hull.Scars.Single(s=>s.Open);
            Assert.That(hole.PanelId,Is.EqualTo(panel.Id));

            const RangeWeapon round=RangeWeapon.MachineGun;
            var near=point+(panel.End-panel.Start).Unit*(hole.Size+.04);
            var outside=Apply(t,Fire(t,near,round),round);
            Assert.That(outside.ArmorDamage,Is.GreaterThan(0));
            Assert.That(outside.Damage,Is.Zero);
            var inside=Apply(t,Fire(t,point,round),round);
            Assert.That(inside.ThroughHole,Is.True);
            Assert.That(inside.ArmorDamage,Is.Zero);
            Assert.That(inside.Damage,Is.GreaterThan(0));
            Assert.That(t.Hull.RoomAt(inside.InternalEnd),Is.SameAs(t.Hull.Rooms[inside.RoomId]));
        }

        [Test]
        public void CoolingAndFieldRepairLeaveOnlyTheRemainingPatchToAbsorbEachNewBurst()
        {
            var run=new OperationRun(OpFrame.Tracked);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false),Is.True);
            Assert.That(run.Arrive(),Is.True);
            var h=run.Player;
            var target=new OpPose(h,2100,true);
            var slope=BowSlope(target);
            var point=(slope.Start+slope.End)*.5;
            const RangeWeapon beam=RangeWeapon.ContinuousLaser;
            for (int i=0;i<3;i++) Apply(target,Fire(target,point,beam),beam);
            var hole=h.Scars.Single(s=>s.Open);
            var mechanics=h.Crew.Teams.First(t=>t.Role==OpRole.Workshop);
            Assert.That(run.Assign(mechanics.Number,OpOrder.Seal,hole.RoomId),Is.True);

            const RangeWeapon burst=RangeWeapon.MachineGun;
            var stale=Fire(target,point,burst);
            var order=OpCommand.Initial;
            order.Phases=12;
            order.Roof=order.Bow=false;
            order.Scout=ScoutOrder.Keep;
            var battle=run.Battle;
            Assert.That(run.Issue(battle.Time,order),Is.True);
            double heat=hole.Heat;
            while (battle.Active)
            {
                Assert.That(run.Step(battle.Time),Is.True);
                Assert.That(hole.Heat,Is.LessThanOrEqualTo(heat));
                heat=hole.Heat;
            }
            Assert.That(hole.Heat,Is.Zero);
            Assert.That(hole.Seal,Is.EqualTo(20));
            Assert.Throws<InvalidOperationException>(()=>OperationBallistics.Apply(h,stale,burst));
            OpStrike Shoot() => Apply(target,Fire(target,point,burst),burst);
            Assert.That(Shoot().Mark,Is.EqualTo(OpMark.Patch));
            Assert.That(Shoot().Damage,Is.Zero);
            Assert.That(hole.Seal,Is.EqualTo(4));
            var breach=Shoot();
            Assert.That(breach.SealDamage,Is.EqualTo(4));
            Assert.That(breach.Damage,Is.EqualTo(breach.Energy-breach.SealDamage));
            Assert.That(hole.Open,Is.True);
            Assert.That(Shoot().ThroughHole,Is.True);
        }

        [Test]
        public void SpallStaysInsideFirstCompartmentThenRepeatedPiercingBreaksTheBulkhead()
        {
            var t=East();
            var point=new OpPoint(t.X,6);
            var path=OperationBallistics.Aim(West(),point,RangeWeapon.Piercing);
            var first=Contact(path,t);
            var spall=Apply(t,first,path.Weapon);
            Assert.That(spall.Penetrated,Is.False);
            Assert.That(spall.Damage,Is.GreaterThan(0));
            Assert.That(t.Hull.Walls.All(w=>w.Hp==w.MaxHp),Is.True);
            Assert.That(t.Hull.Scars.Any(s=>!s.External && s.Mark==OpMark.Spall),Is.True);

            var second=Apply(t,Contact(path,t),path.Weapon);
            Assert.That(second.Penetrated,Is.True);
            Assert.That(second.WallDamage,Is.GreaterThan(0));
            Assert.That(t.Hull.Rooms.Count(r=>r.Hp<r.MaxHp),Is.EqualTo(1));
            var third=Apply(t,Contact(path,t),path.Weapon);
            Assert.That(third.ThroughHole,Is.True);
            Assert.That(t.Hull.Walls.Any(w=>w.Hp==0),Is.True);
            Assert.That(t.Hull.Rooms.Count(r=>r.Hp<r.MaxHp),Is.GreaterThan(1));
            Assert.That(Math.Abs(OpPoint.Cross(third.InternalEnd-first.Local,first.Direction)),
                Is.LessThan(Precision));
        }

        [TestCase(OpRole.Gun)]
        [TestCase(OpRole.Engine)]
        [TestCase(OpRole.Radio)]
        public void ExternalFixturesSpendTheirShareBeforeAnyRemainingEnergyReachesTheHull(OpRole part)
        {
            var t=East();
            var h=t.Hull;
            var point=part switch
            {
                OpRole.Gun=>h.GunPivot,
                OpRole.Engine=>new OpPoint(h.Width-.31,-1),
                _=>OperationBallistics.MastBase(h)+new OpPoint(0,1.1)
            };
            var weapon=part==OpRole.Radio ? RangeWeapon.Piercing : RangeWeapon.Laser;
            var hit=Fire(t,point,weapon,65);
            Assert.That(hit.Part,Is.EqualTo(part));
            Assert.That(hit.PanelId,Is.EqualTo(-1));
            var result=Apply(t,hit,weapon);
            Assert.That(h.Scars.Any(s=>s.External && s.PanelId<0 && s.Point.Equals(hit.Local)),Is.True);
            if (part==OpRole.Engine)
            {
                Assert.That(result.ArmorDamage,Is.Zero);
                Assert.That(h.DriveHp,Is.EqualTo(100-result.GearDamage));
                Assert.That(h.Rooms[result.RoomId],Is.SameAs(h.Rooms.Where(r=>r.Role==part)
                    .OrderByDescending(r=>r.Center.X).First()));
            }
            else
            {
                Assert.That(result.ArmorDamage,Is.GreaterThan(0));
                if (part==OpRole.Radio) Assert.That(h.Find(part).Hp,Is.LessThan(h.Find(part).MaxHp));
                else Assert.That(h.GunHp,Is.EqualTo(100-result.GearDamage));
            }
        }

        [TestCase(RangeWeapon.Standard)]
        [TestCase(RangeWeapon.Piercing)]
        [TestCase(RangeWeapon.HighExplosive)]
        [TestCase(RangeWeapon.Incendiary)]
        [TestCase(RangeWeapon.Laser)]
        [TestCase(RangeWeapon.ContinuousLaser)]
        [TestCase(RangeWeapon.Plasma)]
        [TestCase(RangeWeapon.MachineGun)]
        public void EachPayloadHasOneBoundedDamageBudget(RangeWeapon weapon)
        {
            var s=West();
            var t=East();
            var shot=OperationBallistics.Aim(s,new OpPoint(t.X,6),weapon);
            Assert.That(shot.Valid,Is.True,shot.Error);
            if (RangeArmament.Direct(weapon))
            {
                var muzzle=s.World(s.Hull.GunPivot)+s.Hull.GunLength*shot.Tangent(0).Unit;
                Assert.That((muzzle-shot.Muzzle).Length,Is.LessThan(Precision));
                Assert.That(shot.Instant,Is.EqualTo(weapon!=RangeWeapon.Plasma));
            }
            var profile=RangeImpactResolver.Profile(weapon);
            var expected=profile.ExplosiveUnits+profile.KineticUnits+profile.ThermalUnits;
            for (int n=0;n<6;n++)
            {
                var hit=Contact(shot,t);
                Assert.That(hit.Hit,Is.True);
                var strike=Apply(t,hit,weapon);
                Assert.That(strike.Energy,Is.EqualTo((int)expected));
                Assert.That(t.Hull.Scars.All(scar=>scar.Heat>=0 && scar.Heat<=100),Is.True);
                Assert.That(t.Hull.Panels.All(p=>p.Hp>=0),Is.True);
                Assert.That(t.Hull.Walls.All(w=>w.Hp>=0),Is.True);
                Assert.That(t.Hull.Rooms.All(r=>r.Hp>=0),Is.True);
            }
        }
    }
}
