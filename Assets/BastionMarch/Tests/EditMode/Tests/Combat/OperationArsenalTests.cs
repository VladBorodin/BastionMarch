using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationArsenalTests
    {
        private static OpBlueprint Tracked(string roof="..........AXTTXSXd",bool silos=false,bool belts=false)
        {
            return new OpBlueprint(OpFrame.Tracked,new[]
            {
                "..DFFXXDXGGGDXXSBBKKDXMMMMDkk",
                belts ? "...UUXXXWXXPPXXSVVHHXXLXXXUU" : "...XJJXXWXXPPXXSVVHHXXLXXXUX",
                silos ? ".....hXQQXCCCCXSvwwQQXXiXX" : ".....hXQQXCCCCXSXXXQQXXiXX",
                silos ? ".......aXRXXOOXSvwwccX" : ".......aXRXXOOXSXXXccX",
                roof
            },48,RangeWeapon.Laser,3,"71",true);
        }

        private static OperationRun Begin(OpBlueprint drawing,bool refit=false)
        {
            var review=drawing.Review();
            Assert.That(review.Valid,Is.True,string.Join(", ",review.Issues.Select(i=>i.Code)));
            var run=refit ? OperationRun.Front(drawing.Frame) : OperationRun.Front(drawing);
            if(refit) Assert.That(run.Refit(drawing),Is.True);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false),Is.True);
            Assert.That(run.Arrive(),Is.True);
            return run;
        }

        private static OpCommand Manual(OperationRun run,int phases)
        {
            var order=run.Battle.InitialOrder;
            order.Phases=phases;
            order.Scout=ScoutOrder.Keep;
            order.Course=0;
            order.SetGroup(run.Player,OpBatteryGroup.All,OpMode.Player);
            foreach(var gun in run.Player.Posts)
            {
                var setting=order.GetPost(gun.Id);
                setting.X=2815+gun.Id;
                setting.Offset=-42+gun.Id;
                setting.Track=false;
                order.SetPost(gun.Id,setting);
            }
            return order;
        }

        private static void Execute(OperationRun run,OpCommand order)
        {
            var battle=run.Battle;
            Assert.That(run.Issue(battle.Time,order),Is.True);
            order.SetGroup(run.Player,OpBatteryGroup.All,OpMode.Hold);
            while(battle.Active)
            {
                var time=battle.Time;
                Assert.That(run.Step(time),Is.True);
                Assert.That(run.Step(time),Is.False);
            }
        }

        private static OperationRun Replay(OperationRun run)
        {
            Assert.That(run.TrySave(out var data),Is.True);
            Assert.That(data,Does.StartWith("BM3,"));
            Assert.That(OperationRun.TryRestore(data,out var copy),Is.True);
            Assert.That(copy.Save(),Is.EqualTo(data));
            Assert.That(OperationDrawing.Same(run.Player.Design,copy.Player.Design),Is.True);
            Assert.That(copy.Player.Posts.Select(p=>p.Fired),Is.EqualTo(run.Player.Posts.Select(p=>p.Fired)));
            Assert.That(copy.Player.Posts.Select(p=>p.Loaded),Is.EqualTo(run.Player.Posts.Select(p=>p.Loaded)));
            return copy;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LargeBatteryRetainsAllIndependentOrdersAcrossReplay(bool refit)
        {
            var run=Begin(Tracked("........UUAXTTXSXdU",belts:true),refit);
            var guns=run.Player.Posts;
            var order=Manual(run,10);
            Assert.That(guns.Count,Is.EqualTo(13));
            Assert.That(guns.Select(p=>p.RoomId).Distinct().Count(),Is.EqualTo(guns.Count));
            Assert.That(guns.Count(p=>p.Spec.Key=='U'),Is.GreaterThan(5));
            Assert.That(order.PostCount,Is.EqualTo(guns.Count));
            var copy=order;
            int local=guns.Count(p=>p.Intercepts);
            Assert.That(copy.SetGroup(run.Player,OpBatteryGroup.All,OpMode.Patrol),Is.EqualTo(local));
            Assert.That(copy.SetGroup(run.Player,OpBatteryGroup.Defense,OpMode.Patrol),Is.Zero);
            foreach(var gun in guns)
            {
                Assert.That(copy.GetPost(gun.Id).Mode,Is.EqualTo(gun.Intercepts ? OpMode.Patrol : OpMode.Player));
                Assert.That(copy.GetPost(gun.Id).X,Is.EqualTo(2815+gun.Id));
                Assert.That(order.GetPost(gun.Id).Mode,Is.EqualTo(OpMode.Player));
            }
            var invalid=copy;
            var q=copy.GetPost(guns.Count-1);
            q.Weapon=RangeWeapon.Plasma;
            invalid.SetPost(guns.Count-1,q);
            Assert.That(run.Issue(run.Battle.Time,invalid),Is.False);
            Execute(run,order);
            Assert.That(guns.Where(g=>g.Artillery).All(g=>g.Fired>0),Is.True);
            Assert.That(guns.Single(g=>g.Spec.Key=='h').Id,Is.GreaterThan(5));
            Assert.That(run.Save().Split('\n').Single(line=>line.StartsWith("3,",StringComparison.Ordinal)).Length,
                Is.GreaterThan(256));
            var replay=Replay(run);
            Execute(replay,order);
            Execute(run,order);
            Assert.That(replay.Save(),Is.EqualTo(run.Save()));
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Gravity)]
        public void UnarmedTransportNeedsNeitherAMagazineNorDummyOrders(OpFrame frame)
        {
            var original=OpBlueprint.Template(frame);
            var rows=original.Rows.Select(row=>new string(row.Select(key=>
                key=='M' || OpWeapons.For(key)!=null ? 'X' : key).ToArray()));
            var run=Begin(new OpBlueprint(frame,rows,original.Armor,original.BowWeapon,modern:true));
            var hull=run.Player;
            var order=Manual(run,6);
            order.Course=1;
            Assert.That(hull.Posts,Is.Empty);
            Assert.That(hull.Find(OpRole.Magazine),Is.Null);
            Assert.That(hull.Bow.Id,Is.EqualTo(-1));
            Assert.That(hull.Roof.Id,Is.EqualTo(-1));
            Assert.That(order.PostCount,Is.Zero);
            Assert.That(order.SetGroup(hull,OpBatteryGroup.All,OpMode.Crew),Is.Zero);
            Assert.That(run.Battle.Preview(order,false).Valid,Is.False);
            Assert.That(run.Battle.Preview(order,true).Valid,Is.False);
            Assert.That(run.Battle.Readiness(order,0),Is.EqualTo("op.mount"));
            int fuel=hull.Fuel;
            Execute(run,order);
            Assert.That(hull.Fuel,Is.LessThan(fuel));
            Assert.That(run.Battle.Outcome,Is.EqualTo(OpOutcome.Fighting));
            Assert.That(Replay(run).Player.Posts,Is.Empty);
        }

        [Test]
        public void DeckHeightDefinesEveryPivotAndTheRearRoofCanBeMasked()
        {
            var run=Begin(Tracked());
            var hull=run.Player;
            foreach(var post in hull.Posts)
            {
                var room=hull.Rooms[post.RoomId];
                Assert.That(post.Spec.Key,Is.EqualTo(room.Key));
                Assert.That(post.Pivot.Y,Is.EqualTo(post.InBow ? room.Center.Y : room.Max.Y+post.Spec.Elevation));
                Assert.That(post.BarrelProfile.Max(p=>p.X),Is.EqualTo(post.Length).Within(1e-8));
                Assert.That(post.BaseProfile,Is.Not.Empty);
            }
            var lower=hull.Posts.Single(p=>p.Spec.Key=='i');
            Assert.That(lower.Pivot.Y,Is.LessThan(hull.Height));
            var pose=new OpPose(hull,600);
            // The AA mount on the landing can fire forward, not through its own upper decks.
            var forward=OperationBallistics.Aim(pose,new OpPoint(1000,8),lower.Weapon,station:lower);
            var rear=OperationBallistics.Aim(pose,new OpPoint(200,8),lower.Weapon,station:lower);
            Assert.That(forward.Valid,Is.True,forward.Error);
            Assert.That(rear.Error,Is.EqualTo("op.blocked"));
            Assert.That(lower.UsesShells,Is.True);
            Assert.That(lower.RoundsPerShot,Is.EqualTo(2));
            Assert.That(lower.Intercepts,Is.True);
        }

        [Test]
        public void DirectKineticRoundKeepsItsOwnLeadPayloadAndReceipt()
        {
            var run=Begin(Tracked());
            var gun=run.Player.Posts.Single(p=>p.Spec.Key=='k');
            var source=new OpPose(run.Player,500);
            var target=new OpPose(OperationHull.Front(OpFrame.Tracked),1570,true,velocity:-8);
            var shot=OperationBallistics.Aim(source,new OpPoint(target.X,4),gun.Weapon,
                lead:target.Velocity,station:gun);
            Assert.That(shot.Valid,Is.True,shot.Error);
            Assert.That(shot.Instant,Is.False);
            Assert.That(shot.Effect,Is.EqualTo(RangeWeapon.Piercing));
            Assert.That(shot.Target.X,Is.EqualTo(target.X+target.Velocity*shot.AimTime).Within(1e-7));
            Assert.That(shot.AimTime,Is.GreaterThan(1));
            Assert.That(gun.RoundsPerShot,Is.EqualTo(1));
            Assert.That(gun.Light,Is.False);
            var standard=OperationBallistics.Aim(source,new OpPoint(target.X,4),
                RangeWeapon.Piercing,station:run.Player.Roof);
            Assert.That(standard.Valid,Is.True,standard.Error);
            Assert.That(shot.Energy,Is.EqualTo(standard.Energy*gun.Spec.PowerPercent/100));
            Assert.That(OperationBallistics.Trace(shot,0,target,true).Hit,Is.False);
            var hit=OperationBallistics.Trace(shot,1,target,true);
            Assert.That(hit.Hit,Is.True);
            var impact=OperationBallistics.Apply(target.Hull,hit,shot.Weapon);
            Assert.That(impact.Energy,Is.EqualTo(shot.Energy));
            Assert.That(impact.Unspent,Is.GreaterThanOrEqualTo(0));
            int scars=target.Hull.Scars.Count;
            OperationBallistics.Apply(target.Hull,hit,shot.Weapon);
            Assert.That(target.Hull.Scars.Count,Is.EqualTo(scars));
        }

        [Test]
        public void SiegeTurretRequiresAWorkingLoaderAndTwoCompletedStationaryPhases()
        {
            var unsupported=Tracked(".........ttttttSAX").Review();
            Assert.That(unsupported.Valid,Is.False);
            Assert.That(unsupported.Issues.Any(i=>i.Code=="needFeeder"),Is.True);
            var run=Begin(Tracked(".........ttttttSLA"));
            var hull=run.Player;
            var siege=hull.Posts.Single(g=>g.Spec.Key=='t');
            var order=Manual(run,1);
            Assert.That(hull.FeedRoute(siege).Automatic,Is.True);
            order.Course=1;
            Assert.That(run.Battle.Readiness(order,siege.Id),Is.EqualTo("stationary"));
            Execute(run,order);
            order.Course=0;
            for(int phase=0;phase<OpMount.DeploymentPhases;phase++)
            {
                Assert.That(run.Battle.Readiness(order,siege.Id),Is.EqualTo("deploy"));
                Assert.That(run.Battle.Preview(order,siege.Id).Valid,Is.True);
                Assert.That(siege.Deployment,Is.EqualTo(phase));
                Execute(run,order);
                Assert.That(siege.Fired,Is.Zero);
            }
            order.Phases=7;
            Execute(run,order);
            Assert.That(siege.Fired,Is.EqualTo(1));
            Assert.That(siege.Loaded,Is.EqualTo(siege.Capacity-1));
            order.Course=1;
            order.Phases=1;
            Execute(run,order);
            Assert.That(siege.Deployment,Is.Zero);
            Assert.That(Replay(run).Player.Posts[siege.Id].Deployment,Is.Zero);
            foreach(var loader in hull.Rooms.Where(room=>room.Role==OpRole.Feed))
                hull.Damage(loader,loader.MaxHp);
            Assert.That(hull.FeedRoute(siege).Available,Is.False);
            Assert.That(run.Battle.Readiness(order,siege.Id),Is.EqualTo("feed"));
        }

        [TestCase('v')]
        [TestCase('w')]
        public void VerticalLauncherDependsOnEverySegmentButOwnsOnlyOnePost(char key)
        {
            var run=Begin(Tracked("..........AXTTXSvww",silos:true));
            var launcher=run.Player.Posts.Single(g=>g.Spec.Key==key);
            var rooms=run.Player.Rooms.Where(r=>r.Key==key).OrderBy(r=>r.Y).ToArray();
            Assert.That(rooms.Length,Is.EqualTo(launcher.Spec.Height));
            Assert.That(launcher.RoomId,Is.EqualTo(rooms[^1].Id));
            var cmd=Manual(run,10);
            Assert.That(run.Battle.Preview(cmd,launcher.Id).Valid,Is.True);
            Execute(run,cmd);
            Assert.That(launcher.Fired,Is.Positive);
            Replay(run);
            run.Player.Damage(rooms[0],rooms[0].MaxHp);
            Assert.That(rooms[^1].Active,Is.True);
            Assert.That(run.Player.InstallationReady(launcher.RoomId),Is.False);
            Assert.That(run.Battle.Readiness(cmd,launcher.Id),Is.EqualTo("op.mount"));
            Assert.That(run.Battle.Preview(cmd,launcher.Id).Error,Is.EqualTo("op.mount"));
        }

        [TestCase('A')]
        [TestCase('a')]
        public void EachAerialOwnsItsContactAndDamage(char key)
        {
            var hull=Begin(Tracked()).Player;
            var aerial=hull.Aerials.Single(r=>r.Key==key);
            var target=new OpPose(hull,1700,true);
            var local=OperationBallistics.MastBase(hull,aerial.Id)+new OpPoint(0,2.1);
            var aim=target.World(local);
            var gun=OperationHull.Front(OpFrame.Gravity);
            var pose=new OpPose(gun,1900,true,aim.Y-gun.Bow.Pivot.Y);
            var shot=OperationBallistics.Aim(pose,aim,RangeWeapon.Laser,station:gun.Bow);
            Assert.That(shot.Valid,Is.True,shot.Error);
            var hit=OperationBallistics.Trace(shot,0,target,true);
            Assert.That(hit.Surface,Is.EqualTo(OpSurface.Mast));
            Assert.That(hit.RoomId,Is.EqualTo(aerial.Id));
            Assert.That(hit.Part,Is.EqualTo(aerial.Role));
            OperationBallistics.Apply(hull,hit,shot.Weapon);
            Assert.That(aerial.Hp,Is.LessThan(aerial.MaxHp));
            Assert.That(hull.Scars.Single(s=>s.Surface==OpSurface.Mast).RoomId,Is.EqualTo(aerial.Id));
            Assert.That(hull.Aerials.Single(r=>r!=aerial).Hp,Is.EqualTo(hull.Aerials.Single(r=>r!=aerial).MaxHp));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BowMuzzleCannotStartAProjectileInsideTheParapet(bool east)
        {
            var hull=Begin(Tracked()).Player;
            var bow=hull.Posts.Single(p=>p.InBow);
            double stop=hull.Width*.5+14;
            var source=OperationEngagement.Pose(hull,east ? OpField.GapEast+stop : OpField.GapWest-stop,east,0);
            var target=new OpPoint(east ? 2460 : 2540,7);
            var path=OperationBallistics.Aim(source,target,bow.Weapon,station:bow);
            Assert.That(path.Valid,Is.True);
            var parapet=OpField.Cover[east ? 1 : 0];
            Assert.That(path.Muzzle.X,Is.InRange(parapet.Left,parapet.Right));
            Assert.That(path.Muzzle.Y,Is.LessThan(parapet.Height));
            Assert.That(OperationBallistics.Aim(source,target,bow.Weapon,field:true,station:bow).Error,
                Is.EqualTo("op.blocked"));
            var raised=OperationBallistics.Aim(source,new OpPoint(target.X,22),bow.Weapon,field:true,station:bow);
            Assert.That(raised.Valid,Is.True,raised.Error);
        }

        [TestCase(false,1)]
        [TestCase(true,2)]
        public void SixGunsShareOneRealMagazineWithoutDuplicatingOrLosingBatches(bool assisted,int limit)
        {
            var drawing=new OpBlueprint(OpFrame.Tracked,new[]
            {
                "..DFFXXDXGGGDXXSBBKKDXMMMMDXX",
                "...XJJXXWXXPPXXSVVHHXXLXXXXX",
                ".....XXQQXCCCCXSXXXQQXXXXX",
                assisted ? ".......XXRXXOOLSXXXXXX" : ".......XXRXXOOXSXXXXXX",
                "..........AXhhhShhh"
            },48,RangeWeapon.Laser,modern:true);
            var run=Begin(drawing);
            var hull=run.Player;
            var order=Manual(run,12);
            var depot=hull.Rooms.Single(r=>r.Role==OpRole.Magazine);
            Assert.That(hull.Posts.Count,Is.EqualTo(6));
            Assert.That(hull.Posts.All(p=>hull.FeedRoute(p).Automatic==assisted),Is.True);
            int peak=0, batch=hull.Posts[0].Capacity;
            int total=hull.Shells+hull.Posts.Sum(p=>p.Loaded);
            for(int i=0;i<3;i++)
            {
                Assert.That(run.Issue(run.Battle.Time,order),Is.True);
                while(run.Battle.Active)
                {
                    int before=hull.Shells;
                    Assert.That(run.Step(run.Battle.Time),Is.True);
                    int sent=before-hull.Shells;
                    Assert.That(sent,Is.InRange(0,limit*batch));
                    Assert.That(sent%batch,Is.Zero);
                    peak=Math.Max(peak,sent);
                    Assert.That(hull.ShellsAt(depot.Id),Is.EqualTo(hull.Shells));
                    Assert.That(hull.Shells+hull.Posts.Sum(p=>p.Loaded+p.Fired),Is.EqualTo(total));
                }
            }
            Assert.That(peak,Is.EqualTo(limit*batch));
            Assert.That(hull.Posts.All(p=>p.Fired>batch),Is.True);
            Replay(run);
        }

        [TestCase('T'),TestCase('Y'),TestCase('N'),TestCase('U')]
        [TestCase('b'),TestCase('c'),TestCase('d'),TestCase('e'),TestCase('f'),TestCase('g')]
        [TestCase('h'),TestCase('i'),TestCase('j'),TestCase('k'),TestCase('l'),TestCase('m')]
        [TestCase('n'),TestCase('o'),TestCase('p'),TestCase('q'),TestCase('r'),TestCase('s')]
        [TestCase('t'),TestCase('u'),TestCase('v'),TestCase('w')]
        public void EveryStandardInstallationCanBeTheOnlyWeaponOnBoard(char key)
        {
            var spec=OpWeapons.For(key);
            var gun=new string(key,spec.Width);
            string baseDeck=spec.Bow && spec.Width>2 ? "..DFFXXDXGGGDXXSBBKKDXMXXXXXX" :
                "..DFFXXDXGGGDXXSBBKKDXMMMMDXX";
            if(spec.Bow) baseDeck=baseDeck.Substring(0,baseDeck.Length-spec.Width)+gun;
            if(spec.Energy) baseDeck=baseDeck.Replace('M','X');
            string stack=spec.Height>1 ? gun.PadRight(3,'X') : "XXX";
            string top=spec.Bow ? "XX" : spec.Height>1 ? stack : gun+"X";
            var drawing=new OpBlueprint(OpFrame.Tracked,new[]
            {
                baseDeck, "...XJJXXWXXPPXXSVVHHXXLXXXXX",
                ".....XXQQXCCCCXS"+stack+"QQXXXXX",
                ".......XXRXXOOXS"+stack+"XXX",
                key=='t' ? ".........ttttttSLA" : "..........AXXXXS"+top
            },48,RangeWeapon.Laser,modern:true);
            var run=Begin(drawing);
            var hull=run.Player;
            var post=hull.Posts.Single();
            Assert.That(post.Spec,Is.SameAs(spec));
            Assert.That(post.Id,Is.Zero);
            Assert.That(post.Loaded,Is.EqualTo(spec.Capacity));
            Assert.That(hull.FeedRoute(post).Available,Is.EqualTo(!spec.Energy));
            Assert.That(post.RoundsPerShot,Is.EqualTo(spec.Energy ? 0 : spec.Burst));
            Assert.That(spec.Options,Does.Contain(run.Battle.InitialOrder.GetPost(0).Weapon));
            var source=new OpPose(hull,500);
            foreach(var weapon in post.Options)
            {
                var shot=OperationBallistics.Aim(source,new OpPoint(1050,5),weapon,station:post);
                Assert.That(shot.Valid,Is.True,$"{weapon} {shot.Error}");
                if(post.InBow && post.Artillery)
                {
                    var forced=OperationBallistics.Aim(source,new OpPoint(1050,5),weapon,65,station:post);
                    Assert.That(forced.Error,Is.EqualTo("op.blocked"));
                }
                Assert.That(shot.Spec,Is.SameAs(spec));
                Assert.That(shot.Energy,Is.Positive);
                Assert.That(post.Cost(weapon)>0,Is.EqualTo(spec.Energy));
                Assert.That(spec.ReloadDelay(weapon),Is.Positive);
                var far=new OpPoint(500+spec.ReachFor(weapon)+hull.Width+post.Length,5);
                Assert.That(OperationBallistics.Aim(source,far,weapon,station:post).Error,Is.EqualTo("op.range"));
            }
        }
    }
}
