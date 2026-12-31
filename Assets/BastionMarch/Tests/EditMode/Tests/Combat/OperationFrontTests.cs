using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationFrontTests
    {
        private static OperationRun Start(OpPlace place=OpPlace.Patrol,bool ai=true,OpFrame frame=OpFrame.Tracked)
        {
            var run=OperationRun.Front(frame);
            Assert.That(run.Depart(place,ConvoyMobility.Limit(run.Player.Chassis),ai),Is.True);
            Assert.That(run.Arrive(),Is.True);
            return run;
        }

        private static void Execute(OperationRun run,ref OpCommand cmd)
        {
            var b=run.Battle;
            var time=b.Time;
            Assert.That(run.Issue(time,cmd),Is.True);
            Assert.That(run.Issue(time,cmd),Is.False);
            while(b.Active)
            {
                time=b.Time;
                Assert.That(run.Step(time),Is.True);
                Assert.That(run.Step(time),Is.False);
            }
            cmd.Scout=ScoutOrder.Keep;
            cmd.Smoke=false;
        }

        private static OperationRun Restore(OperationRun run)
        {
            Assert.That(run.TrySave(out var snapshot),Is.True);
            Assert.That(snapshot,Is.EqualTo(run.Save()));
            Assert.That(snapshot.StartsWith("BM2,",StringComparison.Ordinal),Is.True);
            Assert.That(OperationRun.TryRestore(snapshot,out var copy),Is.True);
            Assert.That(copy.Save(),Is.EqualTo(snapshot));
            Assert.That(copy.Player.Events,Is.EqualTo(run.Player.Events));
            Assert.That(copy.Player.SmokeCharges,Is.EqualTo(run.Player.SmokeCharges));
            Assert.That(copy.Player.Posts.Select(p=>(p.Hp,p.Loaded,p.Heat,p.Status,p.Angle,p.Fired,p.Report,p.ReportTick,p.ReportWeapon)),
                Is.EqualTo(run.Player.Posts.Select(p=>(p.Hp,p.Loaded,p.Heat,p.Status,p.Angle,p.Fired,p.Report,p.ReportTick,p.ReportWeapon))));
            return copy;
        }

        [TestCase(OpFrame.Tracked,5,RangeWeapon.ContinuousLaser)]
        [TestCase(OpFrame.Walker,4,RangeWeapon.Plasma)]
        [TestCase(OpFrame.Wheeled,3,RangeWeapon.MachineGun)]
        [TestCase(OpFrame.Gravity,3,RangeWeapon.Laser)]
        [TestCase(OpFrame.Base,4,RangeWeapon.Plasma)]
        public void FrontMountsHaveDistinctCompartmentsAndCrews(OpFrame frame,int count,RangeWeapon bow)
        {
            var h=OperationHull.Front(frame);
            Assert.That(h.Posts.Count,Is.EqualTo(count));
            Assert.That(h.Posts.Select(p=>p.Id),Is.EqualTo(Enumerable.Range(0,count)));
            Assert.That(h.Posts.Select(p=>p.RoomId).Distinct().Count(),Is.EqualTo(count));
            Assert.That(h.Posts.Select(p=>p.Pivot).Distinct().Count(),Is.EqualTo(count));
            Assert.That(h.Posts.All(p=>h.Crew.CanWork(p.RoomId)),Is.True);
            Assert.That(h.Posts.All(p=>p.Options.Contains(p.Weapon)),Is.True);
            Assert.That(h.Posts[2].Light,Is.True);
            Assert.That(h.Bow.Weapon,Is.EqualTo(bow));
            Assert.That(h.Demand,Is.LessThanOrEqualTo(h.Generation));
            if(!h.Stationary) Assert.That(h.MassKg,Is.LessThanOrEqualTo(h.CapacityKg));
        }

        [Test]
        public void EdgeDeploymentDoesNotDiscloseOpposingForceOrFireHeavyGuns()
        {
            var r=Start();
            var b=r.Battle;
            var cmd=b.InitialOrder;
            Assert.That(b.Length,Is.EqualTo(5000));
            Assert.That(b.X,Is.LessThan(250));
            Assert.That(b.Intel.MinX,Is.Null);
            Assert.That(b.AimPoint(cmd,0),Is.Null);
            Assert.That(b.SeenX,Is.Null);
            Assert.That(cmd.Fire,Is.EqualTo(OpFire.Hold));
            Assert.That(cmd.Course,Is.EqualTo(2));
            Execute(r,ref cmd);
            Assert.That(b.X,Is.GreaterThan(250));
            Assert.That(b.SeenX,Is.Null);
            Assert.That(b.Intel.MinX,Is.Null);
            Assert.That(b.ShotsInFlight,Is.Zero);
            Assert.That(r.Player.Posts.All(p=>p.Fired==0),Is.True);
            Assert.That(r.Player.Integrity,Is.EqualTo(100));
            Assert.That(r.Player.Events.Any(e=>e.Code=="screen"),Is.False);
        }

        [Test]
        public void UnsupportedLoadoutIsRejectedWithoutCommittingAPhase()
        {
            var r=Start();
            var b=r.Battle;
            var order=b.InitialOrder;
            var changed=order.GetPost(1);
            changed.Weapon=RangeWeapon.Plasma;
            order.SetPost(1,changed);
            Assert.That(r.Issue(b.Time,order),Is.False);
            Assert.That(b.Tick,Is.Zero);
            Assert.That(b.LastOrder.GetPost(1).Weapon,Is.EqualTo(RangeWeapon.ContinuousLaser));
            Assert.That(b.Preview(order,1).Valid,Is.False);
            Assert.That(OperationRun.TryRestore(r.Save().Replace("BM2,","BM7,"),out _),Is.False);
        }

        [Test]
        public void PersonalFireOrderDoesNotBindOtherStationsOrChangeDuringExecution()
        {
            var r=Start(ai:false);
            var b=r.Battle;
            var cmd=b.InitialOrder;
            cmd.Course=0;
            cmd.Scout=ScoutOrder.Keep;
            var q=cmd.GetPost(0);
            q.Mode=OpMode.Player;
            q.Track=false;
            q.X=2000;
            q.Height=3;
            q.Angle=50;
            cmd.SetPost(0,q);
            Assert.That(b.Preview(cmd,0).Valid,Is.True);
            Assert.That(b.Preview(cmd,4).Valid,Is.False);
            Assert.That(b.AimPoint(cmd,4),Is.Null);
            var before=r.Save();
            for(int j=0;j<20;j++)
            foreach(var p in r.Player.Posts)
            {
                b.Preview(cmd,p.Id);
                b.Readiness(cmd,p.Id);
            }
            Assert.That(r.Save(),Is.EqualTo(before));
            Assert.That(r.Issue(b.Time,cmd),Is.True);
            q.X=3000;
            cmd.SetPost(0,q);
            while(b.Active) Assert.That(r.Step(b.Time),Is.True);
            Assert.That(b.LastOrder.GetPost(0).X,Is.EqualTo(2000));
            Assert.That(r.Player.Roof.Fired,Is.Positive);
            Assert.That(r.Player.Posts.Skip(1).All(p=>p.Fired==0),Is.True);
            var copy=Restore(r);
            Assert.That(copy.Battle.LastOrder.GetPost(0).Angle,Is.EqualTo(50));
            cmd.Fire=OpFire.Stop;
            var firedType=q.Weapon;
            q.Weapon=RangeWeapon.Incendiary;
            cmd.SetPost(0,q);
            int launches=r.Player.Roof.Fired;
            Execute(r,ref cmd);
            Assert.That(r.Player.Roof.Fired,Is.EqualTo(launches));
            Assert.That(r.Player.Roof.Report,Is.EqualTo("impactUnknown"));
            Assert.That(r.Player.Roof.ReportWeapon,Is.EqualTo(firedType));
        }

        [TestCase(OpFire.Hold,OpMode.Crew,true)]
        [TestCase(OpFire.Hold,OpMode.Hold,false)]
        [TestCase(OpFire.Stop,OpMode.Crew,false)]
        public void OnlyPermittedLightGunsInterceptAnObservedPatrol(OpFire fire,OpMode mode,bool permitted)
        {
            var r=Start();
            var b=r.Battle;
            var cmd=b.InitialOrder;
            cmd.Fire=fire;
            foreach(var post in r.Player.Posts.Where(p=>p.Light))
            {
                var q=cmd.GetPost(post.Id);
                q.Mode=mode;
                cmd.SetPost(post.Id,q);
            }
            for(int j=0;j<14;j++) Execute(r,ref cmd);
            Assert.That(r.Player.Events.Any(e=>e.Code=="patrolSeen"),Is.True);
            Assert.That(r.Player.Posts.Where(p=>!p.Light).All(p=>p.Fired==0),Is.True);
            var gun=r.Player.Posts[2];
            Assert.That(gun.Fired>0,Is.EqualTo(permitted));
            Assert.That(gun.Loaded,Is.EqualTo(gun.Capacity-gun.Fired*RangeArmament.Burst));
            Assert.That(r.Player.Events.Any(e=>e.Code=="patrolFire"),Is.EqualTo(permitted));
            if(permitted)
                Assert.That(r.Player.Events.Any(e=>e.Code=="patrolDown" && e.Team==3),Is.True);
        }

        [Test]
        public void SmokeHidesTheTargetAndCancelsTrackingWithoutReaiming()
        {
            var r=Start(OpPlace.Redoubt,false);
            var b=r.Battle;
            var cmd=b.InitialOrder;
            for(int j=0;j<7;j++) Execute(r,ref cmd);
            Assert.That(b.Intel.Visual,Is.True);
            Assert.That(b.SeenX,Is.GreaterThan(4700));
            Assert.That(b.Readiness(cmd,0),Is.EqualTo("pending"));
            Assert.That(b.Readiness(cmd,1),Is.EqualTo("op.range"));
            Assert.That(r.Player.Roof.Fired,Is.Zero);
            cmd.Phases=1;
            cmd.Scout=ScoutOrder.Recall;
            cmd.Smoke=true;
            // Smoke around the firing vehicle must not remove observations
            // made by a remote friendly patrol. Recall breaks their contact.
            for(int j=0;j<3;j++) Execute(r,ref cmd);
            Assert.That(b.Searching,Is.False);
            Assert.That(r.Player.SmokeCharges,Is.EqualTo(1));
            Assert.That(b.Intel.SmokeLeft,Is.Positive);
            Assert.That(b.SeenX,Is.Null);
            var target=cmd.GetPost(0);
            target.Mode=OpMode.Player;
            cmd.SetPost(0,target);
            Assert.That(b.AimPoint(cmd,0),Is.Null);
            Assert.That(b.Readiness(cmd,0),Is.EqualTo("noFix"));
            Assert.That(b.Preview(cmd,0).Valid,Is.False);
            Execute(r,ref cmd);
            Assert.That(r.Player.Roof.Fired,Is.Zero);
            cmd.Smoke=true;
            Assert.That(r.Issue(b.Time,cmd),Is.False);
            Assert.That(Restore(r).Battle.Intel.SmokeLeft,Is.EqualTo(b.Intel.SmokeLeft));
        }

        [TestCase(OpPlace.Patrol)]
        [TestCase(OpPlace.Redoubt)]
        public void FrontWithdrawalReturnsByTheSameRoute(OpPlace place)
        {
            var r=Start(place);
            var cmd=r.Battle.InitialOrder;
            Execute(r,ref cmd);
            cmd.Withdraw=true;
            Execute(r,ref cmd);
            Assert.That(r.Result,Is.EqualTo(OpOutcome.Retreat));
            Assert.That(r.Stage,Is.EqualTo(OpStage.Report));
            Assert.That(Restore(r).AcceptReport(),Is.True);
            Assert.That(r.AcceptReport(),Is.True);
            Assert.That(r.Place,Is.EqualTo(OpPlace.Home));
            Assert.That(r.Stage,Is.EqualTo(OpStage.Map));
        }

        [Test]
        public void ForwardOrderBringsIndependentBowLaserIntoThePatrolEngagement()
        {
            var r=Start();
            var cmd=r.Battle.InitialOrder;
            cmd.Fire=OpFire.Ready;
            cmd.Course=1;
            for(int turn=0;turn<20 && r.Stage==OpStage.Battle;turn++)
                Execute(r,ref cmd);
            Assert.That(r.Player.Bow.Fired,Is.Positive);
            Assert.That(r.Player.Roof.Fired,Is.Positive);
            Assert.That(r.Player.Posts[4].Fired,Is.Positive);
            Assert.That(r.Result,Is.EqualTo(OpOutcome.Suppressed));
        }

        [Test]
        public void ForwardPatrolThenRedoubtAndHomeWithoutReloadingAtTheDepot()
        {
            var r=Start();
            foreach(var place in new[]{OpPlace.Patrol,OpPlace.Redoubt})
            {
                if(place==OpPlace.Redoubt)
                {
                    Assert.That(r.Depart(place,ConvoyRoute.Road),Is.True);
                    Assert.That(r.Arrive(),Is.True);
                }
                var cmd=r.Battle.InitialOrder;
                cmd.Fire=OpFire.Ready;
                for(int turn=0;turn<30 && r.Stage==OpStage.Battle;turn++)
                    Execute(r,ref cmd);
                Assert.That(r.Result,Is.EqualTo(OpOutcome.Suppressed));
                Assert.That(r.Player.Events.Any(e=>e.Code=="hit"),Is.True);
                Assert.That(r.AcceptReport(),Is.True);
                Assert.That(r.ServiceDays,Is.Zero);
            }
            Assert.That(r.Depart(OpPlace.Home,ConvoyRoute.Road) && r.Arrive(),Is.True);
            Assert.That(r.Stage,Is.EqualTo(OpStage.Victory));
            Assert.That(Restore(r).Stage,Is.EqualTo(OpStage.Victory));
            Assert.That(r.Player.Posts.All(p=>p.Hp==100 && p.Loaded==p.Capacity),Is.True);
        }
    }
}
