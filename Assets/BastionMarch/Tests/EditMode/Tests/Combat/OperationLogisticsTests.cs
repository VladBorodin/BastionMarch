using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationLogisticsTests
    {
        private static OpBlueprint Fit(int x=5,string modules="")
        {
            var template=OpBlueprint.Template(OpFrame.Tracked);
            var rows=template.Rows.ToArray();
            Assert.That(rows[1].Substring(x,modules.Length),Is.EqualTo(new string('X',modules.Length)));
            rows[1]=rows[1].Remove(x,modules.Length).Insert(x,modules);
            return new OpBlueprint(template.Frame,rows,template.Armor,template.BowWeapon);
        }

        // Exceptional conditions are confined to the fixture. The simulation
        // still owns time, deployment, damage, service and resource accounting.
        private static void Set(object owner,string name,object value)=>
            owner.GetType().GetProperty(name).GetSetMethod(true).Invoke(owner,new[]{value});

        private static OperationRun Start(OpBlueprint design)
        {
            var run=OperationRun.Front(design);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            return run;
        }

        private static void Tick(OperationRun run,int count=1,OpOrder order=OpOrder.Auto,int target=-1)
        {
            var cmd=run.Battle.InitialOrder;
            cmd.Phases=count;
            cmd.Scout=ScoutOrder.Keep;
            cmd.Course=0;
            cmd.Emergency=order;
            cmd.Priority=target;
            Execute(run,cmd);
        }

        private static void Execute(OperationRun run,OpCommand cmd)
        {
            var battle=run.Battle;
            Assert.That(run.Issue(battle.Time,cmd),Is.True);
            while(battle.Active)
            {
                var token=battle.Time;
                Assert.That(run.Step(token),Is.True);
                Assert.That(run.Step(token),Is.False);
            }
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        public void ActualStoresWatchesAndSupplyPathsAgreeWithTheManifest(OpFrame frame)
        {
            var drawing=OpBlueprint.Template(frame);
            var h=drawing.Build();
            Assert.That(h.Crew.Alive,Is.EqualTo(drawing.Review().Crew));
            Assert.That(h.Crew.Teams.Count(t=>t.Role==OpRole.Shaft),Is.EqualTo(1));
            Assert.That(h.AvailablePower,Is.EqualTo(h.Generation));
            Assert.That(h.Rooms.Sum(r=>h.ShellsAt(r.Id)),Is.EqualTo(h.ShellLimit));
            Assert.That(h.Rooms.Sum(r=>h.BeltsAt(r.Id)),Is.EqualTo(h.BeltLimit));
            Assert.That(h.Rooms.Sum(r=>h.FuelAt(r.Id)),Is.EqualTo(h.FuelLimit));
            Assert.That(h.Rooms.Sum(r=>h.KitsAt(r.Id)),Is.EqualTo(h.KitLimit));
            foreach(var post in h.Posts)
            {
                var path=h.FeedRoute(post);
                Assert.That(path.Available,Is.EqualTo(post.Artillery || post.Light));
                if(!path.Available) continue;
                Assert.That(path.Path.Last(),Is.EqualTo(post.RoomId));
                Assert.That(h.Rooms[path.Depot].Role,Is.EqualTo(OpRole.Magazine));
                for(int i=1;i<path.Path.Count;i++)
                    Assert.That(h.Neighbors(path.Path[i-1]).Any(r=>r.Id==path.Path[i]),Is.True);
            }
            Assert.That(h.FeedRoute(OpBlueprint.Template(frame).Build().Roof).Available,Is.False);
        }

        [Test]
        public void FeedDependsOnDistanceAndAnActiveConnectedLoader()
        {
            var standard=Fit().Build();
            var near=Fit(14,"M").Build();
            var machine=Fit(14,"L").Build();
            var far=standard.FeedRoute(standard.Roof);
            var shortTrip=near.FeedRoute(near.Roof);
            var rapid=machine.FeedRoute(machine.Roof);
            Assert.That(shortTrip.Depot,Is.EqualTo(near.Rooms.Single(r=>r.Y==1 && r.Role==OpRole.Magazine).Id));
            Assert.That(shortTrip.Phases,Is.LessThan(far.Phases));
            Assert.That(rapid.Automatic,Is.True);
            Assert.That(rapid.Phases,Is.LessThan(far.Phases));
            machine.Damage(machine.Find(OpRole.Feed),500);
            Assert.That(machine.FeedRoute(machine.Roof).Automatic,Is.False);
            Assert.That(machine.FeedRoute(machine.Roof).Phases,Is.EqualTo(far.Phases));
        }

        [Test]
        public void NewlyBlockedPassageRestartsTheTripWithoutDoubleCharging()
        {
            var run=Start(Fit(14,"M"));
            var h=run.Player;
            var post=h.Roof;
            Set(post,"Loaded",0);
            var original=h.FeedRoute(post);
            var nearby=original.Depot;
            int local=h.ShellsAt(nearby);
            int total=h.Shells;
            for(int i=0;i<8;i++)
                Assert.That(run.Battle.Readiness(run.Battle.InitialOrder,0),Is.EqualTo("loading"));
            Assert.That(post.Delivery.Progress,Is.Zero);
            Tick(run);
            Assert.That(post.Delivery.Progress,Is.EqualTo(1));
            foreach(var wall in h.Walls.Where(w=>w.Passage && (w.A==nearby || w.B==nearby)))
                Set(wall,"Closed",true);
            var alternate=h.FeedRoute(post);
            Assert.That(alternate.Depot,Is.Not.EqualTo(nearby));
            Assert.That(alternate.Progress,Is.Zero);
            Tick(run,alternate.Phases-1);
            Assert.That(post.Loaded,Is.Zero);
            Assert.That(h.Shells,Is.EqualTo(total));
            Tick(run);
            Assert.That(post.Loaded,Is.EqualTo(post.Capacity));
            Assert.That(h.ShellsAt(nearby),Is.EqualTo(local));
            Assert.That(h.Shells+post.Loaded,Is.EqualTo(total));
            Assert.That(h.Events.Count(e=>e.Code=="op.resupply"),Is.EqualTo(1));
        }

        [Test]
        public void ABlockedShaftStopsLoadingUntilTheDoorOpens()
        {
            var run=Start(Fit());
            var h=run.Player;
            Set(h.Roof,"Loaded",0);
            Tick(run);
            var lift=h.Find(OpRole.Shaft);
            var hatch=h.Walls.First(w=>w.Passage && w.A==lift.Id && h.Rooms[w.B].Role==OpRole.Shaft);
            Set(hatch,"Closed",true);
            Tick(run,3);
            Assert.That(h.Roof.Status,Is.EqualTo("feed"));
            Assert.That(h.Roof.Delivery.Available,Is.False);
            Assert.That(h.Shells,Is.EqualTo(h.ShellLimit));
            Set(hatch,"Closed",false);
            Tick(run,h.FeedRoute(h.Roof).Phases);
            Assert.That(h.Roof.Loaded,Is.EqualTo(h.Roof.Capacity));
        }

        [Test]
        public void ConcurrentBatteriesConserveBothTypesOfAmmunition()
        {
            var run=Start(Fit());
            var h=run.Player;
            var users=h.Posts.Where(p=>p.Artillery || p.Light).ToArray();
            foreach(var p in users) Set(p,"Loaded",0);
            Tick(run,users.Max(p=>h.FeedRoute(p).Phases));
            Assert.That(users.All(p=>p.Loaded==p.Capacity),Is.True);
            Assert.That(h.Shells+users.Where(p=>p.Artillery).Sum(p=>p.Loaded),Is.EqualTo(h.ShellLimit));
            Assert.That(h.Belts+users.Where(p=>p.Light).Sum(p=>p.Loaded),Is.EqualTo(h.BeltLimit));
            Assert.That(h.Events.Count(e=>e.Code=="op.resupplyBelt"),Is.EqualTo(users.Count(p=>p.Light)));
        }

        [Test]
        public void IndependentFusesCoolOnlyTheSelectedMagazine()
        {
            var run=Start(Fit(14,"M"));
            var h=run.Player;
            var stores=h.Rooms.Where(r=>r.Role==OpRole.Magazine).ToArray();
            int retained=h.ShellsAt(stores[1].Id);
            int retainedBelts=h.BeltsAt(stores[1].Id);
            foreach(var room in stores) h.Damage(room,1,1);
            Tick(run);
            Assert.That(stores.All(r=>h.FuseAt(r.Id)==4),Is.True);
            Tick(run,2,OpOrder.Cool,stores[1].Id);
            Assert.That(h.FuseAt(stores[1].Id),Is.Zero);
            Assert.That(h.FuseAt(stores[0].Id),Is.EqualTo(2));
            Tick(run,2);
            var explosion=h.Events.Single(e=>e.Code=="blast");
            Assert.That(explosion.RoomId,Is.EqualTo(stores[0].Id));
            Assert.That(h.Shells,Is.EqualTo(retained));
            Assert.That(h.ShellsAt(stores[0].Id),Is.Zero);
            Assert.That(h.Belts,Is.EqualTo(retainedBelts));
        }

        [Test]
        public void LosingOneTankOrWorkshopCannotSpendTheOtherStores()
        {
            var run=Start(Fit(13,"FW"));
            var h=run.Player;
            var tanks=h.Rooms.Where(r=>r.Role==OpRole.Fuel).ToArray();
            var shops=h.Rooms.Where(r=>r.Role==OpRole.Workshop).ToArray();
            Assert.That(tanks.Sum(r=>h.FuelAt(r.Id)),Is.EqualTo(h.Fuel));
            Assert.That(h.Fuel,Is.LessThan(h.FuelLimit));
            int reserve=h.FuelAt(tanks[1].Id);
            int kits=h.KitsAt(shops[1].Id);
            h.Damage(tanks[0],500);
            h.Damage(shops[0],500);
            int fuel=h.Fuel;
            Tick(run);
            Assert.That(h.Fuel,Is.LessThan(fuel));
            Assert.That(h.FuelAt(tanks[1].Id),Is.EqualTo(reserve));
            Assert.That(h.KitsAt(shops[0].Id),Is.Zero);
            Assert.That(h.Kits,Is.EqualTo(kits));
            Assert.That(h.Working(OpRole.Workshop),Is.True);
        }

        [Test]
        public void SpareCommandAndHelmPreventAnEarlyLoss()
        {
            var run=Start(Fit(5,"COGG"));
            var h=run.Player;
            h.Damage(h.Find(OpRole.Command),500);
            h.Damage(h.Find(OpRole.Helm),500);
            h.Damage(h.Find(OpRole.Generator),500);
            Tick(run);
            Assert.That(h.Powered && h.Working(OpRole.Generator),Is.True);
            Assert.That(h.Working(OpRole.Command) && h.Working(OpRole.Helm),Is.True);
            Assert.That(run.Battle.Outcome,Is.EqualTo(OpOutcome.Fighting));
            foreach(var room in h.Rooms.Where(r=>r.Role is OpRole.Command or OpRole.Helm))
                h.Damage(room,500);
            Tick(run);
            Assert.That(run.Battle.Outcome,Is.EqualTo(OpOutcome.Overrun));
        }

        [Test]
        public void AKitGoesWithTheWorkshopDetailAndIsSpentAtTheRepair()
        {
            var run=Start(Fit());
            var h=run.Player;
            var shop=h.Find(OpRole.Workshop);
            var crew=h.Crew.Teams.Single(t=>t.Home==shop.Id);
            var room=h.Find(OpRole.Helm);
            h.Damage(room,50);
            int before=room.Hp;
            Assert.That(run.Assign(crew.Number,OpOrder.Repair,room.Id),Is.True);
            Tick(run);
            Assert.That(crew.HasKit,Is.True);
            Assert.That(h.KitsAt(shop.Id),Is.EqualTo(h.KitLimit-1));
            Assert.That(h.Kits,Is.EqualTo(h.KitLimit));
            Assert.That(room.Hp,Is.EqualTo(before));
            for(int i=0;i<25 && room.Hp==before;i++) Tick(run);
            Assert.That(room.Hp,Is.GreaterThan(before));
            Assert.That(crew.HasKit,Is.False);
            Assert.That(h.Kits,Is.EqualTo(h.KitLimit-1));
        }

        [Test]
        public void SpecialistsHaveRealPostsAndLeaveForTheReserveAtRefit()
        {
            var run=OperationRun.Front(Fit(5,"IEZL"));
            var h=run.Player;
            int people=h.Crew.Alive;
            foreach(var role in new[]{OpRole.Assault,OpRole.Engineers,OpRole.Scouts,OpRole.Feed})
            {
                var team=h.Crew.Teams.Single(t=>t.Role==role);
                Assert.That(team.Ready,Is.EqualTo(OpTeam.Staff(role)));
                Assert.That(h.Working(role),Is.True);
            }
            Assert.That(run.Refit(Fit()),Is.True);
            h=run.Player;
            Assert.That(h.Crew.Alive+h.Crew.InReserve,Is.EqualTo(people));
            Assert.That(h.Crew.InReserve,Is.GreaterThan(0));
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            Tick(run,3);
            Assert.That(h.Crew.People.Where(p=>p.InReserve).All(p=>p.Room<0 && p.Alive),Is.True);
        }

        [Test]
        public void InadequateBerthsLowerWatchMoraleOnlyWhenActuallyOnTheRoad()
        {
            var template=OpBlueprint.Template(OpFrame.Gravity);
            var drawing=new OpBlueprint(template.Frame,template.Rows.Select(r=>r.Replace('Q','B')),
                template.Armor,template.BowWeapon);
            var run=OperationRun.Front(drawing);
            var h=run.Player;
            int watch=(h.Crew.Alive+1)/2;
            int shortfall=watch-h.Beds;
            Assert.That(shortfall,Is.Positive);
            Assert.That(run.Survey(OpPlace.Patrol,ConvoyRoute.Road).Allowed,Is.True);
            Assert.That(h.Crew.Teams.All(t=>t.Morale==100),Is.True);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false),Is.True);
            int expected=100-(20*shortfall+watch-1)/watch;
            Assert.That(h.Crew.Teams.All(t=>t.Morale==expected),Is.True);
            Assert.That(h.Tick,Is.Zero);
            Assert.That(run.Arrive(),Is.True);
            Assert.That(OperationRun.TryRestore(run.Save(),out var copy),Is.True);
            Assert.That(copy.Player.Crew.Teams.All(t=>t.Morale==expected),Is.True);
        }

        [Test]
        public void ASecondHospitalCanAdmitAPatientAfterLosingTheFirst()
        {
            var run=Start(Fit(14,"H"));
            var h=run.Player;
            var wards=h.Rooms.Where(r=>r.Role==OpRole.Hospital).ToArray();
            h.Damage(wards[0],500);
            var patientRoom=h.Rooms.Single(r=>r.Y==1 && r.Role==OpRole.Vent);
            h.Damage(patientRoom,35);
            var patient=h.Crew.People.Single(p=>p.Room==patientRoom.Id && p.Health==OpHealth.Severe);
            Tick(run,9);
            Assert.That(patient.Room,Is.EqualTo(wards[1].Id));
            Assert.That(patient.Health,Is.EqualTo(OpHealth.Patient));
            Assert.That(h.Events.Any(e=>e.Code=="crewSaved" && e.RoomId==wards[1].Id),Is.True);
        }

        [Test]
        public void APartialBlackoutKeepsPriorityServicesButStopsTheBattery()
        {
            var run=Start(Fit(14,"G"));
            var h=run.Player;
            h.Damage(h.Find(OpRole.Generator),500);
            Assert.That(h.AvailablePower,Is.EqualTo(OpBlueprint.Power));
            Assert.That(h.AvailablePower,Is.LessThan(h.Demand));
            Assert.That(h.RadioOnline && h.CanLeave,Is.True);
            Assert.That(run.Battle.Readiness(run.Battle.InitialOrder,0),Is.EqualTo("power"));
            Tick(run);
            Assert.That(h.Roof.Status,Is.EqualTo("power"));
        }

        [Test]
        public void ReplayRestoresTheTripBetweenWatchesOfAnActualGun()
        {
            var run=Start(Fit(14,"L"));
            var cmd=run.Battle.InitialOrder;
            cmd.Phases=1;
            cmd.Course=0;
            cmd.Scout=ScoutOrder.Keep;
            var shot=cmd.GetPost(0);
            shot.Mode=OpMode.Player;
            shot.Track=false;
            shot.X=2000;
            shot.Height=3;
            shot.Angle=50;
            cmd.SetPost(0,shot);
            for(int i=0;i<100 && !run.Player.Roof.Delivery.Available;i++) Execute(run,cmd);
            var trip=run.Player.Roof.Delivery;
            Assert.That(trip.Available,Is.True);
            Assert.That(OperationRun.TryRestore(run.Save(),out var copy),Is.True);
            var restored=copy.Player.Roof.Delivery;
            Assert.That(restored.Progress,Is.EqualTo(trip.Progress));
            Assert.That(restored.Path,Is.EqualTo(trip.Path));
            for(int i=trip.Progress;i<trip.Phases;i++)
            {
                Execute(run,cmd);
                Execute(copy,cmd);
            }
            Assert.That(copy.Player.Roof.Loaded,Is.EqualTo(copy.Player.Roof.Capacity));
            Assert.That(copy.Player.Shells,Is.EqualTo(run.Player.Shells));
            Assert.That(copy.Save(),Is.EqualTo(run.Save()));
        }
    }
}
