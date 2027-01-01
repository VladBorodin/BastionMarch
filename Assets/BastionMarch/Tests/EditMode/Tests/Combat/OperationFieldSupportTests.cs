using System.Linq;
using System.Reflection;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationFieldSupportTests
    {
        private const BindingFlags Internal=BindingFlags.Instance|BindingFlags.NonPublic;

        private static OperationRun Begin(bool field=true,bool ai=true,OpPlace site=OpPlace.Patrol,
            OpGarrison guard=OpGarrison.Redoubt)
        {
            var plan=OpBlueprint.Flagship(OpFrame.Tracked);
            var run=field ? OperationRun.FieldSortie(plan) : OperationRun.Sortie(plan);
            if(guard!=run.Garrison) Assert.IsTrue(run.SetGarrison(guard));
            Assert.IsTrue(run.Depart(site,ConvoyRoute.Road,ai) && run.Arrive());
            return run;
        }

        private static OpCommand Assign(OperationRun run,int destination)
        {
            var order=run.Battle.InitialOrder;
            order.Phases=1;
            order.Course=0;
            order.Fire=OpFire.Ready;
            order.ScoutX=destination;
            order.SetGroup(run.Player,OpBatteryGroup.All,OpMode.Patrol);
            return order;
        }

        private static void Advance(OperationRun run,ref OpCommand order)
        {
            var b=run.Battle;
            Assert.IsTrue(run.Issue(b.Time,order));
            var token=b.Time;
            Assert.IsTrue(run.Step(token));
            Assert.IsFalse(run.Step(token));
            order.Scout=ScoutOrder.Keep;
        }

        private static OperationHull Opponent(OperationEngagement battle)=>
            (OperationHull)typeof(OperationEngagement).GetField("_enemy",Internal).GetValue(battle);

        // Start closer to the crossing. Long reloads keep shell fire from the
        // far bank out of these fixtures. Patrol AI, sight and movement stay live.
        private static void Isolate(OperationEngagement battle)
        {
            typeof(OperationEngagement).GetField("_west",Internal).SetValue(battle,2100d);
            foreach(var post in Opponent(battle).Posts)
                typeof(OpMount).GetProperty(nameof(OpMount.Delay)).SetValue(post,1000);
        }

        [Test]
        public void AssignmentNeedsAContactAndDoesNotChangeThePreviousProtocol()
        {
            var old=Begin(false);
            var order=Assign(old,0);
            Assert.IsTrue(old.Player.Posts.All(p=>(order.GetPost(p.Id).Mode==OpMode.Patrol)==p.Intercepts));
            var heavy=order.GetPost(0);
            heavy.Mode=OpMode.Patrol;
            order.SetPost(0,heavy);
            Assert.IsFalse(old.Issue(old.Battle.Time,order));

            var run=Begin();
            order=Assign(run,0);
            Assert.IsTrue(run.Player.Posts.All(p=>order.GetPost(p.Id).Mode==OpMode.Patrol));
            Assert.IsNull(run.Battle.AimPoint(order,0));
            Assert.IsFalse(run.Battle.Supporting(order,0));
            Advance(run,ref order);
            Assert.AreEqual(0,run.Player.Posts.Sum(p=>p.Fired));
            Assert.IsTrue(OperationRun.TryRestore(run.Save(),out var copy));
            Assert.AreEqual(OpMode.Patrol,copy.Battle.LastOrder.GetPost(0).Mode);
            Assert.AreEqual(run.Save(),copy.Save());
        }

        [Test]
        public void ArtilleryGuardsItsPatrolAndNeverFollowsAnUndisclosedTarget()
        {
            var run=Begin();
            var b=run.Battle;
            var order=Assign(run,0);
            bool unsafeLane=false,launched=false,lost=false;
            for(int i=0;i<170;i++)
            {
                if(b.Intel.EnemyPatrolX.HasValue && b.Preview(order,0).Error=="op.smallRisk")
                {
                    Assert.IsTrue(b.Supporting(order,0));
                    int shots=run.Player.Roof.Fired;
                    Advance(run,ref order);
                    Assert.AreEqual(shots,run.Player.Roof.Fired);
                    unsafeLane=true;
                    continue;
                }
                Advance(run,ref order);
                launched|=run.Player.Roof.Fired>0 && b.ShotsInFlight>0;
                if(!launched || b.Intel.EnemyPatrolX.HasValue) continue;
                Assert.IsNull(b.AimPoint(order,0));
                Assert.IsFalse(b.Supporting(order,0));
                Assert.AreEqual("noPatrol",b.Preview(order,0).Error);
                lost=true;
                break;
            }
            Assert.IsTrue(unsafeLane && launched && lost);
        }

        [TestCase(true,true)]
        [TestCase(false,true)]
        [TestCase(false,false)]
        public void SupportNeedsFlightTimeAndDirectFireNeedsTheMeasuredLead(bool artillery,bool lead)
        {
            var run=Begin();
            var b=run.Battle;
            Isolate(b);
            var order=Assign(run,2900);
            order.SetGroup(run.Player,OpBatteryGroup.All,OpMode.Hold);
            order.SetGroup(run.Player,artillery ? OpBatteryGroup.Artillery : OpBatteryGroup.Direct,OpMode.Patrol);
            if(!artillery) order.SetGroup(run.Player,OpBatteryGroup.Defense,OpMode.Patrol);
            foreach(var post in run.Player.Posts)
            {
                var q=order.GetPost(post.Id);
                q.Lead=lead;
                order.SetPost(post.Id,q);
            }
            for(int i=0;i<130 && !b.Intel.EnemyPatrolX.HasValue;i++) Advance(run,ref order);
            Assert.IsNotNull(b.Intel.EnemyPatrolX);
            Assert.IsNull(b.Intel.EnemyPatrolVelocity);
            Assert.IsNull(b.SeenX);
            int start=b.Tick;
            bool fired=false,down=false;
            for(int i=0;i<10;i++)
            {
                Advance(run,ref order);
                if(!fired && b.ShotsInFlight>0)
                {
                    fired=true;
                    Assert.IsFalse(b.Intel.EnemyPatrolDestroyed);
                    Assert.IsTrue(b.Flights.Any(f=>f.Friendly && f.Path.AimTime>1));
                }
                if(!b.Intel.EnemyPatrolDestroyed) continue;
                Assert.IsTrue(fired && b.Tick>start+1);
                down=true;
                break;
            }
            Assert.IsTrue(fired);
            Assert.AreEqual(lead,down);
        }

        [Test]
        public void HeavySupportHonoursGeneralPermissionAndManualSight()
        {
            var run=Begin();
            var b=run.Battle;
            Isolate(b);
            var order=Assign(run,2900);
            order.Fire=OpFire.Hold;
            for(int i=0;i<130 && !b.Intel.EnemyPatrolX.HasValue;i++) Advance(run,ref order);
            Assert.IsTrue(b.Supporting(order,0));
            Advance(run,ref order);
            Advance(run,ref order);
            Assert.AreEqual(0,run.Player.Roof.Fired);
            var q=order.GetPost(0);
            q.Mode=OpMode.Player;
            q.Track=false;
            q.X=3550;
            order.SetPost(0,q);
            Assert.IsFalse(b.Supporting(order,0));
            Assert.AreEqual(3550d,b.AimPoint(order,0).Value.X);
            order.Fire=OpFire.Stop;
            Assert.IsNull(b.AimPoint(order,0));
        }

        [TestCase(OpGarrison.Outpost,1)]
        [TestCase(OpGarrison.Guard,2)]
        [TestCase(OpGarrison.Redoubt,4)]
        public void GarrisonMustersFiniteRealSectionsThatStayInsideWithAiOff(OpGarrison size,int sections)
        {
            var old=Begin(false,false,OpPlace.Redoubt,size);
            var run=Begin(true,false,OpPlace.Redoubt,size);
            var crew=Opponent(run.Battle).Crew;
            var reference=Opponent(old.Battle).Crew;
            Assert.AreEqual(reference.Teams.Count+sections,crew.Teams.Count);
            var added=crew.Teams.Skip(reference.Teams.Count).ToArray();
            Assert.IsTrue(added.All(t=>t.Role==OpRole.Gun && t.Alive==3));
            Assert.AreEqual(reference.Alive+3*sections,crew.Alive);
            var order=Assign(run,4800);
            order.Course=1;
            order.Fire=OpFire.Stop;
            for(int i=0;i<35;i++) Advance(run,ref order);
            Assert.IsTrue(added.All(t=>t.Duty==OpDuty.Watch && t.People.All(p=>!p.Outside)));
            Assert.IsEmpty(run.Battle.VisiblePosts);
        }

        [Test]
        public void PreparedPositionsOnlyHurtSmallUnitsAndDisappearWhenTheObserverLeaves()
        {
            var run=Begin(site:OpPlace.Redoubt);
            var b=run.Battle;
            Isolate(b);
            var order=Assign(run,4800);
            order.Fire=OpFire.Stop;
            var sections=Opponent(b).Crew.Teams.Reverse().Take(4).ToArray();
            int protection=run.Player.Protection;
            int integrity=run.Player.Integrity;
            bool hidden=false,fire=false;
            for(int i=0;i<230;i++)
            {
                Advance(run,ref order);
                hidden|=sections.Any(t=>t.People.All(p=>p.Outside)) && b.VisiblePosts.Count==0;
                foreach(var post in b.VisiblePosts.Where(p=>p.Fired))
                {
                    Assert.IsFalse(post.Walking || post.SettingUp);
                    Assert.AreEqual(b.Intel.PatrolX,post.TargetX);
                    Assert.IsTrue(b.Intel.PatrolDamage>0 || b.Intel.Patrol==ScoutStatus.Lost);
                    fire=true;
                }
                if(fire && b.VisiblePosts.Count==0) break;
            }
            Assert.IsTrue(hidden && fire);
            Assert.IsEmpty(b.VisiblePosts);
            Assert.AreEqual(protection,run.Player.Protection);
            Assert.AreEqual(integrity,run.Player.Integrity);
        }
    }
}
