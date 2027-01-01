using System.Linq;
using System.Reflection;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationAlarmTests
    {
        private static OpBlueprint Flagship=>OpBlueprint.Flagship(OpFrame.Tracked);

        private static OperationRun Begin(OpBlueprint drawing=null)
        {
            var run=OperationRun.Sortie(drawing ?? Flagship);
            Assert.IsFalse(run.SetAlarm(true));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            return run;
        }

        private static void Phase(OperationRun run,int priority=-1)
        {
            var battle=run.Battle;
            var order=battle.InitialOrder;
            order.Phases=1;
            order.Course=0;
            order.Scout=ScoutOrder.Keep;
            order.Fire=OpFire.Stop;
            order.Priority=priority;
            Assert.IsTrue(run.Issue(battle.Time,order));
            var token=battle.Time;
            Assert.IsFalse(run.SetAlarm(!run.Player.Alarm));
            Assert.IsFalse(run.PrioritizeLift(0,run.Player.Lifts[0].NextPriority));
            Assert.IsTrue(run.Step(token));
            Assert.IsFalse(run.Step(token));
        }

        // Exceptional simultaneous arrivals and broken doors are arranged
        // locally. Movement, cooling and treatment still run on the real clock.
        private static void Set(object owner,string name,object value)=>
            owner.GetType().GetProperty(name).GetSetMethod(true).Invoke(owner,new[]{value});

        private static void At(OpTeam team,int id)
        {
            Set(team,"Room",id);
            Set(team,"From",id);
            foreach(var person in team.People)
            {
                Set(person,"Room",id);
                Set(person,"From",id);
            }
        }

        [Test]
        public void AlarmSendsReliefThroughTheDoorAndLeavesLiveWeaponsManned()
        {
            var run=Begin();
            var h=run.Player;
            var shop=h.Find(OpRole.Workshop);
            var fire=h.Neighbors(shop.Id).Single(r=>r.X>shop.X && r.Y==shop.Y);
            Assert.IsTrue(run.Assign(13,OpOrder.Repair));
            h.Damage(fire,1,5);
            Assert.IsTrue(run.SetAlarm(true));
            Assert.IsFalse(run.SetAlarm(true));
            Assert.AreEqual(0,h.Tick);
            Assert.AreEqual(0,h.Crew.AlarmResponding);
            Assert.IsTrue(h.Crew.AlarmReserve>=2);
            Phase(run,fire.Id);
            var detail=h.Crew.Team(11);
            Assert.IsTrue(detail.Responding);
            Assert.AreEqual(OpDuty.FightFire,detail.Duty);
            Assert.AreEqual(shop.Id,detail.Room);
            Assert.AreEqual(fire.Id,detail.Target);
            Assert.AreEqual(4,fire.Fire);
            Assert.AreEqual(OpOrder.Repair,h.Crew.Team(13).Order);
            Assert.IsTrue(h.Posts.All(p=>h.Crew.CanWork(p.RoomId)));
            Assert.IsTrue(h.Traction && h.RadioOnline && h.Working(OpRole.Helm));
            for(int i=0;i<4;i++) Phase(run);
            Assert.IsTrue(h.Safe);
            Assert.IsFalse(h.Events.Any(e=>e.Code=="spread"));
            Assert.IsTrue(run.SetAlarm(false));
            Assert.IsFalse(run.SetAlarm(false));
            Assert.IsFalse(h.Alarm);
        }

        [Test]
        public void APersonalHoseOrderCanExtinguishThePumpItselfFromTheAdjacentRoom()
        {
            var run=Begin();
            var h=run.Player;
            var pump=h.Find(OpRole.Pump);
            var mechanic=h.Crew.Team(11);
            var access=h.Neighbors(pump.Id).First(r=>r.Y==pump.Y);
            At(mechanic,access.Id);
            h.Damage(pump,0,6);
            Assert.IsTrue(run.Assign(11,OpOrder.Cool,pump.Id));
            Phase(run);
            Assert.AreEqual(OpDuty.FightFire,mechanic.Duty);
            Assert.AreEqual(pump.Id,mechanic.Target);
            Assert.AreEqual(access.Id,mechanic.Room);
            Assert.IsFalse(h.Events.Any(e=>e.Code=="crewPump"));
            for(int i=0;i<5;i++) Phase(run);
            Assert.AreEqual(0,pump.Fire);
            Assert.IsTrue(h.Working(OpRole.Pump));
        }

        [Test]
        public void AnExplicitOrderRemovesTheDetailFromTheAlarmRoster()
        {
            var run=Begin();
            var h=run.Player;
            int reserve=h.Crew.AlarmReserve;
            var shop=h.Crew.Team(11);
            Assert.IsTrue(run.SetAlarm(true));
            Assert.IsTrue(run.Assign(shop.Number,OpOrder.Cool,h.Find(OpRole.Pump).Id));
            Assert.AreEqual(reserve-1,h.Crew.AlarmReserve);
            h.Damage(h.Find(OpRole.Fuel),42);
            Phase(run);
            Assert.IsFalse(shop.Responding);
            Assert.AreEqual(OpOrder.Cool,shop.Order);
            Assert.AreEqual(h.Find(OpRole.Pump).Id,shop.Target);
            Assert.IsTrue(run.Assign(shop.Number,OpOrder.Auto));
            Assert.AreEqual(1,h.Tick);
        }

        [Test]
        public void ALocalDetailCanStabiliseBeforeTheHospitalArrives()
        {
            var run=Begin();
            var h=run.Player;
            h.Damage(h.Find(OpRole.Workshop),70);
            var wounded=h.Crew.People.Single(p=>p.Health==OpHealth.Severe);
            Assert.IsTrue(run.SetAlarm(true));
            Phase(run);
            Assert.AreEqual(OpDuty.Aid,h.Crew.Team(11).Duty);
            Phase(run);
            Assert.AreEqual(OpHealth.Stable,wounded.Health);
            int before=wounded.Room;
            Phase(run);
            Assert.AreEqual(before,wounded.Room,"The loaded stretcher takes two watches across the larger bay");
            Assert.IsTrue(h.Crew.Team(11).InTransit);
            for(int i=0;i<20 && wounded.Health!=OpHealth.Patient;i++) Phase(run);
            Assert.AreEqual(OpHealth.Patient,wounded.Health);
            Assert.AreEqual(1,h.Crew.Rescued);
            Assert.AreEqual(1,h.Events.Count(e=>e.Code=="crewSaved"));
        }

        [Test]
        public void PumpsProtectDistinctRoomsAndRespectAPinnedFire()
        {
            var drawing=new OperationDraft(Flagship).Paint(14,1,'P');
            var run=Begin(drawing);
            var h=run.Player;
            var lines=h.Crew.Teams.Where(t=>t.Role==OpRole.Pump).ToArray();
            Assert.AreEqual(2,lines.Length);
            var fires=h.Rooms.Where(r=>r.Role==OpRole.Hull && r.Y==1).Take(3).ToArray();
            // Traceable independent fires on the same side of both pumps.
            foreach(var r in fires) h.Damage(r,0,3);
            Phase(run,fires[2].Id);
            var attacks=h.Events.Where(e=>e.Code=="crewFight").ToArray();
            Assert.AreEqual(2,attacks.Length);
            Assert.AreEqual(fires[2].Id,attacks[0].RoomId);
            Assert.AreEqual(2,attacks.Select(e=>e.RoomId).Distinct().Count());
            Assert.That(attacks.Select(e=>e.Team),Is.EquivalentTo(lines.Select(t=>t.Number)));
            Assert.AreEqual(1,fires[2].Fire);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CoolingStartsAutomaticallyButStillNeedsTwoPoweredWatches(bool keepPower)
        {
            var run=Begin();
            var h=run.Player;
            var store=h.Find(OpRole.Magazine);
            int shells=h.Shells;
            h.Damage(store,12,6);
            Phase(run);
            Assert.AreEqual(4,h.FuseAt(store.Id));
            Phase(run);
            Assert.AreEqual(1,h.CoolingAt(store.Id));
            if(!keepPower) Assert.IsTrue(run.Assign(3,OpOrder.Repair));
            Phase(run);
            Assert.AreEqual(keepPower ? 2 : 0,h.CoolingAt(store.Id));
            Phase(run);
            Assert.AreEqual(0,h.CoolingAt(store.Id));
            Phase(run);
            Assert.AreEqual(0,h.FuseAt(store.Id));
            Assert.AreEqual(keepPower ? shells : 0,h.Shells);
            Assert.AreEqual(keepPower ? 1 : 0,h.Events.Count(e=>e.Code=="crewCooled"));
            Assert.AreEqual(keepPower ? 0 : 1,h.Events.Count(e=>e.Code=="blast"));
        }

        [Test]
        public void FoamProtectsLocalBaysAtMostOnceEachWatchAndOnlyServiceRefillsIt()
        {
            var run=Begin();
            var h=run.Player;
            var bank=h.Find(OpRole.Suppression);
            var store=h.Find(OpRole.Magazine);
            Assert.AreEqual(0,OpTeam.Staff(OpRole.Suppression));
            Assert.IsFalse(h.Crew.Teams.Any(t=>t.Home==bank.Id));
            Assert.AreEqual(OperationHull.FoamCapacity,h.FoamAt(bank.Id));
            Assert.IsTrue(h.FoamOnline(bank.Id));
            Assert.IsFalse(h.Spraying(store.Id));
            h.Damage(h.Find(OpRole.Workshop),0,1);
            Phase(run);
            Assert.AreEqual(OperationHull.FoamCapacity,h.FoamAt(bank.Id));
            for(int left=OperationHull.FoamCapacity-1;left>=0;left--)
            {
                h.Damage(store,0,3);
                Phase(run);
                Assert.IsTrue(h.Spraying(store.Id));
                Assert.AreEqual(0,h.FuseAt(store.Id));
                Assert.AreEqual(left,h.FoamAt(bank.Id));
            }
            h.Damage(store,0,3);
            Phase(run);
            Assert.IsFalse(h.Spraying(store.Id));
            Assert.AreEqual(4,h.FuseAt(store.Id));
            Assert.AreEqual(OperationHull.FoamCapacity,h.Events.Count(e=>e.Code=="crewFoam"));
            typeof(OperationHull).GetMethod("Service",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(h,null);
            Assert.AreEqual(OperationHull.FoamCapacity,h.FoamAt(bank.Id));
            Assert.IsFalse(h.Spraying(store.Id));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyAnUncontrolledSecondWatchCanCrossAnOpenBulkhead(bool closed)
        {
            var run=Begin();
            var h=run.Player;
            var fire=h.Rooms.First(r=>r.Role==OpRole.Hull && r.Y==2);
            Assert.IsTrue(run.Assign(3,OpOrder.Repair));
            Assert.IsFalse(h.FoamOnline(h.Find(OpRole.Suppression).Id));
            if(closed)
                foreach(var wall in h.Walls.Where(w=>w.A==fire.Id || w.B==fire.Id)) Set(wall,"Closed",true);
            h.Damage(fire,1,6);
            Phase(run);
            Assert.IsFalse(h.Events.Any(e=>e.Code=="spread"));
            Phase(run);
            Assert.AreEqual(closed ? 0 : 1,h.Events.Count(e=>e.Code=="spread"));
        }

        [Test]
        public void TwoLaddersAndOneCarRespectOpposingTrafficAndExplicitPriority()
        {
            var run=Begin();
            var h=run.Player;
            var lift=h.Lifts.Single();
            foreach(int number in new[]{1,2,7,9,16}) At(h.Crew.Team(number),lift.Stops[0]);
            At(h.Crew.Team(14),lift.Stops[1]);
            Phase(run);
            Assert.AreEqual(1,lift.ShuttleTeam);
            Assert.AreEqual(lift.Stops[1],h.Crew.Team(1).Room);
            Assert.AreEqual(3,lift.QueuedCount);
            Assert.AreEqual(1,h.Crew.Team(9).QueuePosition);
            Assert.AreEqual(2,h.Crew.Team(14).QueuePosition);
            Assert.AreEqual(CargoShaftSide.Left,h.Crew.Team(2).LadderSide);
            Assert.AreEqual(CargoShaftSide.Right,h.Crew.Team(7).LadderSide);
            Assert.IsFalse(run.PrioritizeLift(0,2),"A brigade already climbing must finish the section");
            Assert.IsTrue(run.PrioritizeLift(0,14));
            Assert.IsFalse(run.PrioritizeLift(0,14));
            Phase(run);
            Assert.AreEqual(14,lift.ShuttleTeam);
            Assert.AreEqual(lift.Stops[0],h.Crew.Team(14).Room);
            Assert.AreEqual(0,lift.PriorityTeam);
            Assert.AreEqual(2,lift.QueuedCount);
            Assert.AreEqual(lift.Stops[1],h.Crew.Team(2).Room);
            Assert.AreEqual(lift.Stops[1],h.Crew.Team(7).Room);
            Phase(run);
            Assert.AreEqual(9,lift.ShuttleTeam);
            for(int i=0;i<14;i++) Phase(run);
            Assert.AreEqual(0,lift.QueuedCount);
            Assert.AreEqual(0,lift.Deck);
            Assert.IsTrue(h.Crew.Teams.All(t=>t.Room==t.Home && !t.InTransit));
        }

        [Test]
        public void LossOfPowerLeavesLaddersUsableAndAClosedDoorIsRecheckedBeforeArrival()
        {
            var run=Begin();
            var h=run.Player;
            var lift=h.Lifts.Single();
            Assert.IsTrue(run.Assign(3,OpOrder.Repair));
            foreach(int number in new[]{1,2,7}) At(h.Crew.Team(number),lift.Stops[0]);
            Phase(run);
            Assert.IsFalse(lift.Operable);
            Assert.AreEqual(0,lift.Deck);
            Assert.AreEqual(1,lift.QueuedCount);
            Assert.AreEqual(2,h.Crew.Teams.Count(t=>t.InTransit));
            var wall=h.Walls.Single(w=>w.A==lift.Stops[0] && w.B==lift.Stops[1]);
            Set(wall,"Closed",true);
            Phase(run);
            Assert.AreEqual(0,lift.QueuedCount);
            Assert.IsTrue(h.Crew.Team(1).People.All(p=>p.Room==lift.Stops[0]));
            Assert.AreEqual(OpDuty.Blocked,h.Crew.Team(1).Duty);
            Set(wall,"Closed",false);
            Phase(run);
            Phase(run);
            Assert.AreEqual(lift.Stops[1],h.Crew.Team(1).Room);
        }

        [Test]
        public void StretcherCallsCarThenRidesOnTheSameDeckAsItsAssignedTeam()
        {
            var run=Begin();
            var h=run.Player;
            var lift=h.Lifts.Single();
            var medics=h.Crew.Team(10);
            At(h.Crew.Team(4),lift.Stops[4]);
            At(medics,lift.Stops[4]);
            h.Damage(h.Rooms[lift.Stops[4]],33);
            var wounded=h.Crew.People.Single(p=>p.Health==OpHealth.Severe);
            Phase(run);
            Assert.AreEqual(wounded.Id,medics.Carrying);
            for(int deck=1;deck<=4;deck++)
            {
                Phase(run);
                Assert.IsTrue(lift.Calling);
                Assert.AreEqual(10,lift.ShuttleTeam);
                Assert.AreEqual(deck,lift.Deck);
                Assert.AreEqual(lift.Stops[4],wounded.Room);
                Assert.AreEqual(wounded.Room,medics.Room);
            }
            for(int deck=3;deck>=1;deck--)
            {
                Phase(run);
                Assert.IsFalse(lift.Calling);
                Assert.AreEqual(wounded.Id,lift.ShuttlePatient);
                Assert.AreEqual(lift.Stops[deck],wounded.Room);
                Assert.AreEqual(wounded.Room,medics.Room);
            }
            for(int i=0;i<8;i++) Phase(run);
            Assert.AreEqual(OpHealth.Patient,wounded.Health);
            Assert.AreEqual(1,h.Events.Count(e=>e.Code=="crewEvac"));
            Assert.AreEqual(1,h.Events.Count(e=>e.Code=="crewSaved"));
        }

        [Test]
        public void AnAutomaticRepairKeepsItsClaimThroughCorridorsAndLadders()
        {
            var run=Begin();
            var h=run.Player;
            var target=h.Rooms.First(r=>r.Role==OpRole.Hull && r.Y==2);
            var shop=h.Find(OpRole.Workshop);
            var engineers=h.Crew.Teams.Single(t=>t.Role==OpRole.Engineers);
            int start=h.Kits;
            h.Damage(target,35);
            bool climbed=false;
            for(int i=0;i<50;i++)
            {
                Phase(run);
                climbed|=h.Crew.Team(11).LadderSide.HasValue;
                Assert.AreEqual(engineers.Home,engineers.Room,"A second detail left for the same repair");
                Assert.IsFalse(engineers.HasKit);
                Assert.AreEqual(h.Kits,h.KitsAt(shop.Id)+h.Crew.Teams.Count(t=>t.HasKit));
            }
            Assert.IsTrue(climbed);
            Assert.AreEqual(target.MaxHp*3/4,target.Hp);
            Assert.AreEqual(start-1,h.KitsAt(shop.Id));
            Assert.IsTrue(run.Battle.CanDispatch(EngineerMission.Carrier));
        }

        [Test]
        public void RelievedEngineersWalkTheUnusedKitBackBeforeLaunching()
        {
            var run=Begin();
            var h=run.Player;
            var target=h.Rooms.First(r=>r.Role==OpRole.Hull && r.Y==2);
            var shop=h.Find(OpRole.Workshop);
            var engineers=h.Crew.Teams.Single(t=>t.Role==OpRole.Engineers);
            int start=h.Kits;
            h.Damage(target,35);
            Assert.IsTrue(run.Assign(engineers.Number,OpOrder.Repair,target.Id));
            for(int i=0;i<12 && (!engineers.HasKit || engineers.Room==shop.Id);i++) Phase(run);
            Assert.IsTrue(engineers.HasKit);
            Assert.AreNotEqual(shop.Id,engineers.Room);
            Assert.IsTrue(run.Assign(engineers.Number,OpOrder.Auto));
            Assert.IsTrue(run.Assign(11,OpOrder.Repair,target.Id));
            Phase(run);
            Assert.IsTrue(engineers.HasKit);
            Assert.IsFalse(run.Battle.CanDispatch(EngineerMission.Carrier));
            Assert.AreEqual(start-2,h.KitsAt(shop.Id));
            for(int i=0;i<12 && engineers.HasKit;i++) Phase(run);
            Assert.IsFalse(engineers.HasKit);
            Assert.AreEqual(shop.Id,engineers.Room);
            Assert.AreEqual(start-1,h.KitsAt(shop.Id));
            Assert.AreEqual(start,h.Kits);
            for(int i=0;i<35;i++) Phase(run);
            Assert.AreEqual(start-1,h.Kits);
            Assert.AreEqual(start-1,h.KitsAt(shop.Id));
            Assert.AreEqual(engineers.Home,engineers.Room);
            Assert.IsTrue(run.Battle.CanDispatch(EngineerMission.Carrier));
        }

        [Test]
        public void ReplayRestoresTheQueueAndManualCallWithoutConsumingTheNextWatch()
        {
            var run=Begin();
            var h=run.Player;
            var lift=h.Lifts.Single();
            Assert.IsTrue(run.SetAlarm(true));
            int pump=h.Find(OpRole.Pump).Id;
            foreach(int number in new[]{1,2,7,9,16,14,18,22,32,33})
                Assert.IsTrue(run.Assign(number,OpOrder.Cool,pump));
            for(int i=0;i<12 && lift.QueuedCount==0;i++) Phase(run);
            Assert.That(lift.QueuedCount,Is.Positive);
            Assert.IsTrue(run.PrioritizeLift(0,lift.NextPriority));
            var save=run.Save();
            Assert.That(save,Does.StartWith("BM4,"));
            Assert.IsTrue(OperationRun.TryRestore(save,out var copy));
            Assert.AreEqual(save,copy.Save());
            Assert.IsTrue(copy.Player.Alarm);
            var other=copy.Player.Lifts.Single();
            Assert.AreEqual(lift.PriorityTeam,other.PriorityTeam);
            Assert.AreEqual(lift.QueuedCount,other.QueuedCount);
            for(int i=0;i<12;i++)
            {
                Phase(run);
                Phase(copy);
                Assert.AreEqual(lift.Deck,other.Deck);
                Assert.AreEqual(lift.ShuttleTeam,other.ShuttleTeam);
                Assert.That(copy.Player.Crew.Teams.Select(t=>(t.Room,t.QueuePosition,t.TransitStep,t.LadderSide)),
                    Is.EqualTo(h.Crew.Teams.Select(t=>(t.Room,t.QueuePosition,t.TransitStep,t.LadderSide))));
            }
            var classic=OperationRun.Front(Flagship);
            Assert.IsTrue(classic.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && classic.Arrive());
            Assert.IsFalse(classic.SetAlarm(true));
            Assert.IsFalse(classic.PrioritizeLift(0,1));
            Assert.IsFalse(classic.Player.Tactical);
        }
    }
}
