using System;
using System.Linq;
using System.Reflection;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationCrewTests
    {
        // Only isolated fixtures arrange exceptional damage, closed passages
        // and individual watches. Campaign exercises use the real turn owner.
        private static object Call(object owner,string name,params object[] args) =>
            owner.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(owner,args);

        private static void Set(object owner,string name,object value) =>
            owner.GetType().GetProperty(name).GetSetMethod(true).Invoke(owner,new[] {value});

        private static void Step(OperationHull hull,int count=1)
        {
            for (int i=0;i<count;i++)
            {
                Call(hull,"BeginStep");
                Call(hull,"EndStep");
            }
        }

        private static OpCommand Hold(int phases=1,bool withdraw=false)
        {
            var cmd=OpCommand.Initial;
            cmd.Phases=phases;
            cmd.Scout=ScoutOrder.Keep;
            cmd.Roof=cmd.Bow=false;
            cmd.Withdraw=withdraw;
            return cmd;
        }

        private static OperationRun Run(OpFrame frame=OpFrame.Tracked,bool ai=false)
        {
            var run=new OperationRun(frame);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,ai) && run.Arrive(),Is.True);
            return run;
        }

        private static void Turn(OperationRun run,OpCommand cmd)
        {
            Assert.That(run.Issue(run.Battle.Time,cmd),Is.True);
            while (run.Battle.Active) Assert.That(run.Step(run.Battle.Time),Is.True);
        }

        private static void CheckRoster(OperationHull hull)
        {
            var crew=hull.Crew;
            Assert.That(crew.People.Select(p=>p.Id).Distinct().Count(),Is.EqualTo(crew.People.Count));
            Assert.That(crew.Teams.SelectMany(t=>t.People),Is.EquivalentTo(crew.People));
            Assert.That(crew.People.Where(p=>!p.Alive),Is.EquivalentTo(crew.Memorial));
            Assert.That(crew.People.Count,Is.EqualTo(crew.Alive+crew.Dead));
            Assert.That(crew.Alive,Is.EqualTo(crew.Teams.Sum(t=>t.Alive)));
            Assert.That(crew.Teams.Sum(t=>t.Capacity),Is.EqualTo(crew.Alive+crew.Vacancies));
            Assert.That(crew.People.Count(p=>p.Alive && !p.Ready),Is.EqualTo(
                crew.People.Count(p=>p.Health is OpHealth.Severe or OpHealth.Stable or OpHealth.Patient)));
            foreach (var team in crew.Teams)
            {
                Assert.That(team.People.Where(p=>p.Ready).All(p=>p.Room==team.Room),Is.True);
                Assert.That(team.People.All(p=>p.Team==team.Number),Is.True);
                if (team.Carrying<0) continue;
                Assert.That(crew.Person(team.Carrying).Room,Is.EqualTo(team.Room));
                Assert.That(crew.Person(team.Carrying).Health,Is.EqualTo(OpHealth.Stable));
                Assert.That(crew.Teams.Count(t=>t.Carrying==team.Carrying),Is.EqualTo(1));
            }
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        [TestCase(OpFrame.Base)]
        public void EveryActualPostHasASingleRosterWithStableNamesAndDistinctPeople(OpFrame frame)
        {
            var h=new OperationHull(frame);
            var crew=h.Crew;
            var expected=h.Rooms.Where(r=>r.Role!=OpRole.Hull && r.Role!=OpRole.Quarters).ToArray();
            Assert.That(crew.Teams.Select(t=>t.Home),Is.EquivalentTo(expected.Select(r=>r.Id)));
            Assert.That(crew.Teams.Select(t=>t.Number).Distinct().Count(),Is.EqualTo(crew.Teams.Count));
            Assert.That(crew.Teams.All(t=>t.Ready>=2 && t.Home==t.Room && crew.CanWork(t.Home)),Is.True);
            Assert.That(crew.Team(10).Role,Is.EqualTo(OpRole.Hospital));
            Assert.That(crew.Team(11).Role,Is.EqualTo(OpRole.Workshop));
            Assert.That(crew.Team(12).Role,Is.EqualTo(OpRole.Gun));
            Assert.That(crew.Alive,Is.LessThanOrEqualTo(h.Beds));
            Assert.That(crew.People.Select(p=>p.Name).Distinct().Count(),Is.EqualTo(crew.Alive));
            Assert.That(crew.People.Select(p=>p.NameEn).Distinct().Count(),Is.EqualTo(crew.Alive));
            var other=new OperationHull(frame);
            Assert.That(crew.People.Select(p=>p.Name),Is.EqualTo(other.Crew.People.Select(p=>p.Name)));
            Assert.That(crew.Person(-1),Is.Null);
            Assert.That(crew.CanWork(-1) || crew.CanWork(h.Rooms.Count),Is.False);
            CheckRoster(h);
        }

        [Test]
        public void CasualtiesTrackRealIndividualsAndTheMemorialSurvivesFreshRecruits()
        {
            var h=new OperationHull(OpFrame.Tracked);
            var crew=h.Crew;
            Call(crew,"Deploy");
            Call(crew,"Deploy");
            Step(h);
            var team=crew.Team(9);
            int original=crew.Alive;
            h.Damage(h.Find(OpRole.Turret),70);
            var dead=crew.Memorial.Single();
            var injured=team.People.Single(p=>p.Health==OpHealth.Severe);
            Assert.That(team.Ready,Is.EqualTo(1));
            Assert.That(crew.CanWork(team.Home),Is.False);
            Assert.That(crew.Vacancies,Is.EqualTo(1));
            Assert.That(dead.DeathTick,Is.EqualTo(1));
            Assert.That(dead.DeathSortie,Is.EqualTo(1));
            Assert.That(crew.Sorties,Is.EqualTo(1));
            var entries=dead.History.ToArray();
            Assert.That(entries.Last().Service,Is.EqualTo(OpService.Killed));
            Call(h,"Service");
            Call(h,"Service");
            Assert.That(crew.Alive,Is.EqualTo(original));
            Assert.That(crew.Vacancies,Is.Zero);
            Assert.That(crew.Dead,Is.EqualTo(1));
            Assert.That(crew.Wounded,Is.Zero);
            Assert.That(injured.Wounds,Is.EqualTo(1));
            Assert.That(injured.Health,Is.EqualTo(OpHealth.Fit));
            Assert.That(crew.Memorial.Single(),Is.SameAs(dead));
            var recruit=team.People.Single(p=>p.Sorties==0);
            Assert.That(recruit.Id,Is.GreaterThan(original));
            Assert.That(recruit.Name,Is.Not.EqualTo(dead.Name));
            Call(crew,"Deploy");
            Assert.That(team.Sorties,Is.EqualTo(2));
            Assert.That(injured.Sorties,Is.EqualTo(2));
            Assert.That(recruit.Sorties,Is.EqualTo(1));
            Assert.That(dead.History,Is.EqualTo(entries));
            Assert.That(dead.Alive || dead.Ready,Is.False);
            CheckRoster(h);
        }

        [Test]
        public void LightWoundCanWorsenWithoutDoubleCountingOrFreeReplacement()
        {
            var h=new OperationHull(OpFrame.Tracked);
            var team=h.Crew.Team(12);
            var gun=h.Find(OpRole.Gun);
            h.Damage(gun,13);
            var wounded=team.People.Single(p=>p.Health==OpHealth.Light);
            Assert.That(team.Ready,Is.EqualTo(team.Capacity));
            Assert.That(team.Morale,Is.LessThan(100));
            h.Damage(gun,34);
            Assert.That(wounded.Health,Is.EqualTo(OpHealth.Severe));
            Assert.That(wounded.Wounds,Is.EqualTo(1));
            Assert.That(team.Wounds,Is.EqualTo(1));
            Assert.That(team.Ready,Is.EqualTo(team.Capacity-1));
            Assert.That(h.Crew.Vacancies,Is.Zero);
            Assert.That(h.Crew.Wounded,Is.EqualTo(1));
            Assert.That(wounded.History.Select(e=>e.Service),Does.Contain(OpService.Light));
            Assert.That(wounded.History.Last().Service,Is.EqualTo(OpService.Severe));
            CheckRoster(h);
        }

        [Test]
        public void CreditsRotateAcrossContributorsAndTheBrigadeEarnsItsTraditionOnce()
        {
            var h=new OperationHull(OpFrame.Walker);
            var team=h.Crew.Team(9);
            Step(h,4);
            Assert.That(team.Merits,Is.Zero);
            for (int phase=0;phase<12;phase++)
            {
                Step(h);
                Call(h.Crew,"Credit",team.Home,1);
                Call(h.Crew,"Credit",team.Home,1);
            }
            Assert.That(team.People.Select(p=>p.Merits),Is.All.EqualTo(4));
            Assert.That(team.Merits,Is.EqualTo(12));
            Assert.That(team.Legendary,Is.False);
            Call(h,"Service");
            Step(h);
            Call(h.Crew,"Credit",team.Home,1);
            Assert.That(team.Legendary,Is.True);
            Step(h);
            Call(h.Crew,"Credit",team.Home,1);
            Assert.That(h.Events.Count(e=>e.Code=="crewLegend"),Is.EqualTo(1));
            Assert.That(team.Merits,Is.EqualTo(14));
            Assert.That(team.People.SelectMany(p=>p.History).Sum(item=>item.Merits),Is.EqualTo(team.Merits));
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        [TestCase(OpFrame.Base)]
        public void MedicsReachARealPostBeforeTheDeadlineAndCarryTheSamePatientBack(OpFrame frame)
        {
            var h=new OperationHull(frame);
            var med=h.Crew.Team(10);
            var target=h.Find(OpRole.Turret);
            h.Damage(target,35);
            var patient=h.Crew.People.Single(p=>p.Health==OpHealth.Severe);
            int deadline=patient.Deadline;
            Assert.That(deadline,Is.EqualTo(OperationCrew.AidWindow));
            for (int i=0;i<20 && patient.Health!=OpHealth.Patient;i++)
            {
                int from=med.Room;
                Step(h);
                Assert.That(med.From,Is.EqualTo(from));
                if (med.Room!=from)
                {
                    Assert.That(h.Neighbors(from).Any(n=>n.Id==med.Room),Is.True);
                    Assert.That(med.Duty,Is.EqualTo(med.Carrying<0 ? OpDuty.Move : OpDuty.Carry));
                    Assert.That(h.Crew.CanWork(med.Home),Is.False);
                }
                if (med.Duty==OpDuty.Aid)
                {
                    Assert.That(med.Room,Is.EqualTo(target.Id));
                    Assert.That(med.Assisted,Is.EqualTo(patient.Id));
                    Assert.That(patient.Deadline,Is.EqualTo(-1));
                    Assert.That(h.Tick,Is.LessThanOrEqualTo(deadline));
                }
                if (med.Carrying>0)
                {
                    Assert.That(med.Carrying,Is.EqualTo(patient.Id));
                    Assert.That(patient.Room,Is.EqualTo(med.Room));
                }
            }
            Assert.That(med.Room,Is.EqualTo(med.Home));
            Assert.That(patient.Room,Is.EqualTo(med.Home));
            Assert.That(patient.Health,Is.EqualTo(OpHealth.Patient));
            Assert.That(patient.Ready,Is.False);
            Assert.That(h.Crew.Rescued,Is.EqualTo(1));
            Assert.That(med.People.Sum(p=>p.Saved),Is.EqualTo(1));
            Assert.That(h.Events.Where(e=>e.Code is "crewAid" or "crewEvac" or "crewSaved")
                .Select(e=>e.Code),Is.EqualTo(new[] {"crewAid","crewEvac","crewSaved"}));
            Assert.That(h.Crew.Team(9).Ready,Is.EqualTo(2));
            Step(h,5);
            Assert.That(h.Crew.Rescued,Is.EqualTo(1));
            CheckRoster(h);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ClosedDoorBlocksRescueEvenWhenTheBulkheadLeaks(bool reached)
        {
            var h=new OperationHull(OpFrame.Tracked);
            var room=h.Find(OpRole.Turret);
            h.Damage(room,40);
            var patient=h.Crew.People.Single(p=>p.Health==OpHealth.Severe);
            if (reached)
            {
                for (int i=0;i<8 && patient.Health==OpHealth.Severe;i++) Step(h);
                Assert.That(patient.Health,Is.EqualTo(OpHealth.Stable));
            }
            var doors=h.Walls.Where(w=>(w.A==room.Id || w.B==room.Id) && w.Passage).ToArray();
            Assert.That(doors,Is.Not.Empty);
            foreach (var door in doors)
            {
                Set(door,"Closed",true);
                Set(door,"Hp",0);
            }
            Assert.That(h.Neighbors(room.Id),Is.Empty);
            Assert.That(h.Neighbors(room.Id,true),Is.Not.Empty);
            Step(h,OperationCrew.AidWindow+2);
            if (reached)
            {
                Assert.That(patient.Health,Is.EqualTo(OpHealth.Stable));
                Assert.That(h.Crew.Team(10).Duty,Is.EqualTo(OpDuty.Blocked));
                Assert.That(h.Crew.Team(10).Carrying,Is.EqualTo(patient.Id));
                Assert.That(patient.Room,Is.EqualTo(room.Id));
            }
            else
            {
                Assert.That(patient.Health,Is.EqualTo(OpHealth.Dead));
                Assert.That(patient.DeathTick,Is.EqualTo(OperationCrew.AidWindow));
                Assert.That(h.Events.Count(e=>e.Code=="crewBled"),Is.EqualTo(1));
            }
            foreach (var door in doors) Set(door,"Closed",false);
            Step(h,10);
            Assert.That(patient.Health,Is.EqualTo(reached ? OpHealth.Patient : OpHealth.Dead));
            CheckRoster(h);
        }

        [Test]
        public void APersonalRescueOrderReservesOnePatientAndCannotBeReplayedDuringTheWatch()
        {
            var run=Run();
            var h=run.Player;
            var target=h.Find(OpRole.Workshop);
            var team=h.Crew.Team(11);
            h.Damage(target,35);
            var casualty=h.Crew.People.Single(p=>p.Health==OpHealth.Severe);
            Assert.That(run.Assign(-1,OpOrder.Rescue,target.Id),Is.False);
            Assert.That(run.Assign(11,(OpOrder)99,target.Id),Is.False);
            Assert.That(run.Assign(11,OpOrder.Rescue,h.Rooms.Count),Is.False);
            Assert.That(run.Assign(11,OpOrder.Rescue,target.Id),Is.True);
            Assert.That(run.Assign(11,OpOrder.Rescue,target.Id),Is.False);
            Assert.That(h.Crew.CanWork(team.Home),Is.False);
            Assert.That(run.Issue(run.Battle.Time,Hold(2)),Is.True);
            var token=run.Battle.Time;
            Assert.That(run.Step(token),Is.True);
            Assert.That(team.Progress,Is.EqualTo(1));
            Assert.That(team.Duty,Is.EqualTo(OpDuty.Aid));
            Assert.That(casualty.Health,Is.EqualTo(OpHealth.Severe));
            Assert.That(run.Step(token) || run.Assign(11,OpOrder.Auto),Is.False);
            Call(h.Crew,"Advance");
            Assert.That(team.Progress,Is.EqualTo(1));
            Assert.That(run.Step(run.Battle.Time),Is.True);
            Assert.That(team.Carrying,Is.EqualTo(casualty.Id));
            Assert.That(casualty.Health,Is.EqualTo(OpHealth.Stable));
            Assert.That(h.Crew.Team(10).Room,Is.EqualTo(h.Crew.Team(10).Home));
            Assert.That(run.Assign(11,OpOrder.Repair,target.Id),Is.False);
            Turn(run,Hold(9));
            Assert.That(casualty.Health,Is.EqualTo(OpHealth.Patient));
            Assert.That(h.Events.Count(e=>e.Code=="crewAid"),Is.EqualTo(1));
            CheckRoster(h);
        }

        [TestCase(0,false)]
        [TestCase(1,true)]
        [TestCase(3,true)]
        [TestCase(4,false)]
        public void PumpMustWorkTwiceBeforeTheLiveMagazineExplodes(int delay,bool saved)
        {
            var run=Run();
            var h=run.Player;
            int initial=h.Shells;
            var magazine=h.Find(OpRole.Magazine);
            h.Damage(magazine,10,6);
            Turn(run,Hold(Math.Max(1,delay)));
            Assert.That(h.Fuse,Is.EqualTo(5-Math.Max(1,delay)));
            var order=Hold(8);
            order.Emergency=delay==0 ? OpOrder.Auto : OpOrder.Cool;
            Turn(run,order);
            Assert.That(h.Fuse,Is.Zero);
            Assert.That(h.Shells,Is.EqualTo(saved ? initial : 0));
            Assert.That(h.Events.Count(e=>e.Code=="crewCooled"),Is.EqualTo(saved ? 1 : 0));
            Assert.That(h.Events.Count(e=>e.Code=="blast"),Is.EqualTo(saved ? 0 : 1));
            Assert.That(h.Events.Where(e=>e.Code=="blast").Sum(e=>e.Value),Is.EqualTo(saved ? 0 : initial));
            Assert.That(magazine.Hp>0,Is.EqualTo(saved));
            Turn(run,Hold(12));
            Assert.That(h.Events.Count(e=>e.Code=="blast"),Is.EqualTo(saved ? 0 : 1));
            Assert.That(h.Safe,Is.True);
            CheckRoster(h);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CoolantUsesAPipeButRequiresThePoweredPumpAndItsCrew(bool failed)
        {
            var h=new OperationHull(OpFrame.Wheeled);
            var depot=h.Find(OpRole.Magazine);
            foreach (var wall in h.Walls.Where(w=>w.A==depot.Id || w.B==depot.Id)) Set(wall,"Closed",true);
            Assert.That(h.Neighbors(depot.Id),Is.Empty);
            Set(h,"Emergency",OpOrder.Cool);
            h.Damage(depot,5,4);
            Step(h,2);
            Assert.That(h.Cooling,Is.EqualTo(1));
            if (failed) h.Damage(h.Find(OpRole.Pump),35);
            Step(h,4);
            Assert.That(h.Events.Count(e=>e.Code=="blast"),Is.EqualTo(failed ? 1 : 0));
            Assert.That(h.Events.Count(e=>e.Code=="crewCooled"),Is.EqualTo(failed ? 0 : 1));
        }

        [Test]
        public void InterruptingCoolantResetsTheStreakEvenIfThePowerRecovers()
        {
            var h=new OperationHull(OpFrame.Tracked);
            Set(h,"Emergency",OpOrder.Cool);
            h.Damage(h.Find(OpRole.Magazine),1,3);
            Step(h,2);
            int fuel=h.Fuel;
            Assert.That(h.Cooling,Is.EqualTo(1));
            Set(h,"Fuel",0);
            Step(h);
            Assert.That(h.Cooling,Is.Zero);
            Set(h,"Fuel",fuel);
            Step(h);
            Assert.That(h.Cooling,Is.EqualTo(1));
            Step(h);
            Assert.That(h.Shells,Is.Positive);
            Assert.That(h.Events.Where(e=>e.Code=="crewPump").Select(e=>e.Value),Is.EqualTo(new[] {1,1,2}));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyOneEligibleHoseCanHoldTheFireBehindTheDoor(bool pump)
        {
            var h=new OperationHull(OpFrame.Tracked);
            if (!pump) h.Damage(h.Find(OpRole.Pump),100);
            var turret=h.Find(OpRole.Turret);
            var gun=h.Find(OpRole.Gun);
            h.Damage(turret,1,5);
            h.Damage(gun,1,6);
            Assert.That(h.Crew.CanContain(gun.Id),Is.EqualTo(pump));
            Assert.That(h.Crew.CanContain(turret.Id),Is.False);
            Step(h);
            Assert.That(h.Events.Count(e=>e.Code=="crewFight" && e.Team==13),Is.EqualTo(pump ? 1 : 0));
            Assert.That(gun.Fire,Is.EqualTo(pump ? 3 : 5));
            Assert.That(h.Crew.Team(12).Duty,Is.EqualTo(OpDuty.FightFire));
            Assert.That(h.Crew.CanWork(gun.Id),Is.False);
        }

        [Test]
        public void MechanicsWalkToTheAssignedStationAndNewDamageInterruptsTheirPatch()
        {
            var run=Run();
            var h=run.Player;
            var target=h.Find(OpRole.Gun);
            var team=h.Crew.Team(11);
            h.Damage(target,44);
            int start=h.Kits;
            Assert.That(run.Assign(11,OpOrder.Repair,target.Id),Is.True);
            for (int i=0;i<20 && team.Room!=target.Id;i++)
            {
                Turn(run,Hold());
                Assert.That(h.Neighbors(team.From).Any(r=>r.Id==team.Room),Is.True);
                Assert.That(team.Duty,Is.EqualTo(OpDuty.Move));
                Assert.That(h.Kits,Is.EqualTo(start));
            }
            Assert.That(team.Room,Is.EqualTo(target.Id));
            Turn(run,Hold());
            Assert.That(team.Progress,Is.EqualTo(1));
            h.Damage(target,4);
            int damaged=target.Hp;
            Turn(run,Hold());
            Assert.That(team.Progress,Is.EqualTo(1));
            Assert.That(target.Hp,Is.EqualTo(damaged));
            Turn(run,Hold());
            Assert.That(target.Hp,Is.GreaterThan(damaged));
            Assert.That(h.Kits,Is.EqualTo(start-1));
            Assert.That(target.Hp,Is.LessThanOrEqualTo(3*target.MaxHp/4));
            Assert.That(h.Events.Single(e=>e.Code=="crewPatch").Value,Is.EqualTo(target.Hp-damaged));
            CheckRoster(h);
        }

        [TestCase(OpRole.Engine,"DriveHp")]
        [TestCase(OpRole.Turret,"TurretHp")]
        [TestCase(OpRole.Gun,"GunHp")]
        public void FieldRepairsRestoreOnlySurvivingMountsAndStopAtThePatchLimit(OpRole role,string property)
        {
            var h=new OperationHull(OpFrame.Walker);
            var post=h.Find(role);
            int Health() => (int)h.GetType().GetProperty(property).GetValue(h);
            Set(h,property,0);
            Step(h,15);
            Assert.That(Health(),Is.Zero);
            Assert.That(h.Kits,Is.EqualTo(h.KitLimit));
            Set(h,property,45);
            Step(h,18);
            Assert.That(Health(),Is.EqualTo(75));
            Assert.That(h.Kits,Is.EqualTo(h.KitLimit-1));
            Assert.That(post.Hp,Is.EqualTo(post.MaxHp));
        }

        private static OpScar Hole(OperationHull h,OpRoom room)
        {
            var plate=h.Panels.First(p=>p.RoomId==room.Id);
            var scar=new OpScar();
            Set(scar,"PanelId",plate.Id);
            Set(scar,"RoomId",room.Id);
            Set(scar,"Point",(plate.Start+plate.End)*.5);
            Set(scar,"Mark",OpMark.Hole);
            Set(scar,"External",true);
            Set(scar,"Size",.8);
            h.Scar(scar);
            return scar;
        }

        [Test]
        public void ClosedPassagesPreventRepairUntilReopenedAndOnlyThenSpendSealStock()
        {
            var run=Run();
            var h=run.Player;
            var gun=h.Find(OpRole.Gun);
            var scar=Hole(h,gun);
            var panel=h.Panels[scar.PanelId];
            int integrity=panel.Hp;
            var walls=h.Walls.Where(w=>w.A==gun.Id || w.B==gun.Id).ToArray();
            foreach (var wall in walls) Set(wall,"Closed",true);
            Assert.That(run.Assign(11,OpOrder.Seal,gun.Id),Is.True);
            Turn(run,Hold(10));
            Assert.That(h.Crew.Team(11).Duty,Is.EqualTo(OpDuty.Blocked));
            Assert.That(h.Seals,Is.EqualTo(h.SealLimit));
            Assert.That(scar.Open,Is.True);
            foreach (var wall in walls) Set(wall,"Closed",false);
            for (int i=0;i<14 && scar.Open;i++) Turn(run,Hold());
            Assert.That(h.Crew.Team(11).SealSite,Is.SameAs(scar));
            Assert.That(scar.Open,Is.False);
            Assert.That(scar.Seal,Is.EqualTo(20));
            Assert.That(h.Seals,Is.EqualTo(h.SealLimit-1));
            Assert.That(h.Kits,Is.EqualTo(h.KitLimit));
            Assert.That(panel.Hp,Is.EqualTo(integrity));
            Assert.That(h.Events.Count(e=>e.Code=="crewSeal"),Is.EqualTo(1));
        }

        [Test]
        public void APersonalAssignmentTakesTheCrewOffTheGunAndCancellationDoesNotTeleport()
        {
            var run=Run();
            var h=run.Player;
            var team=h.Crew.Team(9);
            var gun=h.Find(OpRole.Gun);
            var hole=Hole(h,gun);
            Assert.That(run.Assign(9,OpOrder.Seal,gun.Id),Is.True);
            Assert.That(h.Working(OpRole.Turret),Is.False);
            Turn(run,Hold());
            int at=team.Room;
            Assert.That(at,Is.Not.EqualTo(team.Home));
            Assert.That(run.Assign(9,OpOrder.Auto),Is.True);
            Assert.That(team.Room,Is.EqualTo(at));
            Assert.That(h.Working(OpRole.Turret),Is.False);
            Turn(run,Hold(2));
            Assert.That(team.Room,Is.EqualTo(team.Home));
            Assert.That(h.Working(OpRole.Turret),Is.True);
            Assert.That(hole.Open,Is.True);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        public void SettledRetreatReplacesOnlyVacanciesAndHistorySurvivesASecondEncounter(OpFrame frame)
        {
            var run=Run(frame);
            var h=run.Player;
            var crew=h.Crew;
            int first=crew.Alive;
            h.Damage(h.Find(OpRole.Magazine),10,6);
            for (int i=0;i<8 && run.Stage==OpStage.Battle;i++)
                Turn(run,Hold(12,true));
            Assert.That(run.Stage,Is.EqualTo(OpStage.Report));
            Assert.That(run.Result,Is.EqualTo(OpOutcome.Retreat));
            Assert.That(run.Battle.Settled && h.Safe,Is.True);
            Assert.That(h.Fuse+crew.Severe+h.Rooms.Sum(r=>r.Fire),Is.Zero);
            Assert.That(crew.Vacancies,Is.EqualTo(crew.Dead));
            Assert.That(crew.Dead,Is.Positive);
            var fallen=crew.Memorial.ToArray();
            Assert.That(run.AcceptReport(),Is.True);
            Assert.That(run.Place,Is.EqualTo(OpPlace.Home));
            Assert.That(crew.Vacancies+crew.Wounded,Is.Zero);
            Assert.That(crew.Alive,Is.EqualTo(first));
            Assert.That(crew.Memorial,Is.EqualTo(fallen));
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            Assert.That(crew.Sorties,Is.EqualTo(2));
            Assert.That(crew.Memorial.All(p=>p.Sorties==1 && !p.Alive),Is.True);
            Assert.That(crew.People.Count(p=>p.Alive && p.Sorties==1),Is.EqualTo(fallen.Length));
            Assert.That(crew.People.Count(p=>p.Alive && p.Sorties==2),Is.EqualTo(first-fallen.Length));
            h.Damage(h.Find(OpRole.Turret),35);
            Turn(run,Hold(10));
            Assert.That(h.Crew.Team(9).People.Any(p=>p.Health==OpHealth.Patient),Is.True);
            Assert.That(crew.Memorial,Is.EqualTo(fallen));
            CheckRoster(h);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        [TestCase(OpFrame.Base)]
        public void BurningWreckWithoutPowerOrMobileTeamsCannotKeepTheOperationWaitingForever(OpFrame frame)
        {
            var h=new OperationHull(frame);
            foreach (var room in h.Rooms) h.Damage(room,room.MaxHp,6);
            for (int tick=0;tick<96 && !h.Safe;tick++) Step(h);
            Assert.That(h.Safe,Is.True);
            Assert.That(h.Fuse+h.Crew.Severe+h.Rooms.Sum(r=>r.Fire),Is.Zero);
            int dead=h.Crew.Dead;
            Assert.That(dead,Is.Positive);
            Step(h,4);
            Assert.That(h.Crew.Dead,Is.EqualTo(dead));
            Assert.That(h.Events.Count(e=>e.Code=="blast"),Is.EqualTo(1));
            CheckRoster(h);
        }

        [Test]
        public void AcceptedOrdersRecreateTheSameServiceRecordsWithoutDuplicatingTheDeployment()
        {
            var run=Run();
            var pump=run.Player.Find(OpRole.Pump);
            Assert.That(run.Assign(11,OpOrder.Cool,pump.Id),Is.True);
            Turn(run,Hold(2));
            string save=run.Save();
            Assert.That(OperationRun.TryRestore(save,out var copy),Is.True);
            Assert.That(copy.Save(),Is.EqualTo(save));
            var a=run.Player.Crew;
            var b=copy.Player.Crew;
            Assert.That(b.Sorties,Is.EqualTo(1));
            Assert.That(b.Team(11).Order,Is.EqualTo(OpOrder.Cool));
            Assert.That(b.Team(11).Room,Is.EqualTo(a.Team(11).Room));
            Assert.That(b.People.Select(p=>p.Name),Is.EqualTo(a.People.Select(p=>p.Name)));
            Assert.That(b.People.SelectMany(p=>p.History),Is.EqualTo(a.People.SelectMany(p=>p.History)));
            Assert.That(copy.Assign(11,OpOrder.Auto),Is.True);
            Assert.That(a.Team(11).Order,Is.EqualTo(OpOrder.Cool));
            Turn(copy,Hold(8));
            Assert.That(b.Team(11).Room,Is.EqualTo(b.Team(11).Home));
            CheckRoster(copy.Player);
        }

        [Test]
        public void RealIncomingFireAndTheRescueLogSurviveCampaignReplay()
        {
            var run=Run(OpFrame.Tracked,true);
            for (int i=0;i<10 && run.Stage==OpStage.Battle && run.Player.Crew.Dead==0;i++)
                Turn(run,Hold(12));
            var before=run.Player.Crew;
            Assert.That(before.Wounded+before.Dead,Is.Positive);
            Assert.That(before.People.Any(p=>p.History.Any(entry=>entry.Service==OpService.Stabilized)),Is.True);
            var save=run.Save();
            Assert.That(OperationRun.TryRestore(save,out var restored),Is.True);
            Assert.That(restored.Save(),Is.EqualTo(save));
            var after=restored.Player.Crew;
            Assert.That(after.Memorial.Select(p=>p.Id),Is.EqualTo(before.Memorial.Select(p=>p.Id)));
            Assert.That(after.People.Select(p=>p.Health),Is.EqualTo(before.People.Select(p=>p.Health)));
            Assert.That(after.People.Select(p=>p.Room),Is.EqualTo(before.People.Select(p=>p.Room)));
            Assert.That(after.People.SelectMany(p=>p.History),Is.EqualTo(before.People.SelectMany(p=>p.History)));
            Assert.That(after.Teams.Select(t=>t.Merits),Is.EqualTo(before.Teams.Select(t=>t.Merits)));
            CheckRoster(restored.Player);
        }

        [Test]
        public void AtTheLastWarningTheActualMagazineTeamTakesOneAccessibleExit()
        {
            var h=new OperationHull(OpFrame.Tracked);
            var store=h.Find(OpRole.Magazine);
            var team=h.Crew.Team(8);
            h.Damage(store,1,3);
            Step(h,4);
            Assert.That(h.Fuse,Is.EqualTo(1));
            Assert.That(team.Room,Is.EqualTo(store.Id));
            Step(h);
            Assert.That(team.From,Is.EqualTo(store.Id));
            Assert.That(h.Neighbors(store.Id).Any(r=>r.Id==team.Room),Is.True);
            Assert.That(team.People.Any(p=>p.Room==team.Room),Is.True);
            Assert.That(h.Shells,Is.Zero);
            CheckRoster(h);
        }

        [Test]
        public void ARecoveryDetailCanBeLostWhileWorkingAtAnotherTeamsStation()
        {
            var run=Run();
            var h=run.Player;
            var post=h.Find(OpRole.Gun);
            var med=h.Crew.Team(10);
            h.Damage(post,36);
            for (int i=0;i<8 && med.Carrying<0;i++) Turn(run,Hold());
            Assert.That(med.Carrying,Is.Positive);
            Assert.That(med.Room,Is.EqualTo(post.Id));
            var patient=h.Crew.Person(med.Carrying);
            var count=h.Crew.Dead;
            h.Damage(post,post.Hp);
            Assert.That(h.Crew.Dead,Is.EqualTo(count+1));
            Assert.That(h.Crew.Memorial.Last().Team,Is.EqualTo(med.Number));
            Assert.That(med.Ready,Is.LessThan(med.Capacity));
            Assert.That(patient.Room,Is.EqualTo(post.Id));
            Assert.That(med.People.Count(p=>!p.Alive),Is.EqualTo(1));
            CheckRoster(h);
        }
    }
}
