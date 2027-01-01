using System.Linq;
using System.Reflection;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationReconTests
    {
        private const BindingFlags Internal=BindingFlags.Instance|BindingFlags.NonPublic;
        private static OpBlueprint Flagship=>OpBlueprint.Flagship(OpFrame.Tracked);

        private static OperationRun Begin(OpBlueprint plan=null)
        {
            var run=OperationRun.Sortie(plan ?? Flagship);
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            return run;
        }

        // Bring the two fixtures into sensor range without spending hundreds
        // of unrelated phases on the road. Both banks remain on their side.
        private static void Range(OperationEngagement battle,double west,double east)
        {
            typeof(OperationEngagement).GetField("_west",Internal).SetValue(battle,west);
            typeof(OperationEngagement).GetField("_east",Internal).SetValue(battle,east);
        }

        private static void Advance(OperationRun run,int phases=1,ScoutOrder scout=ScoutOrder.Keep,
            EngineerMission kit=EngineerMission.BridgeLayer,bool scan=false,int waypoint=0)
        {
            var b=run.Battle;
            while(phases>0)
            {
                var cmd=b.InitialOrder;
                cmd.Phases=System.Math.Min(12,phases);
                cmd.Course=0;
                cmd.Scout=scout;
                cmd.Kit=kit;
                cmd.Scan=scan;
                cmd.ScoutX=waypoint;
                cmd.Fire=OpFire.Stop;
                Assert.IsTrue(run.Issue(b.Time,cmd));
                while(b.Active)
                {
                    var before=b.Time;
                    Assert.IsTrue(run.Step(before));
                    Assert.IsFalse(run.Step(before));
                }
                phases-=cmd.Phases;
                scout=ScoutOrder.Keep;
                scan=false;
            }
        }

        [TestCase(EngineerMission.BridgeLayer,15,OpRole.Hangar)]
        [TestCase(EngineerMission.Scout,23,OpRole.Scouts)]
        [TestCase(EngineerMission.Carrier,17,OpRole.Engineers)]
        [TestCase(EngineerMission.Foot,2.4,OpRole.Engineers)]
        public void SortieUsesOneRealTeamAndKeepsItsLoadoutAfterRestore(EngineerMission mission,double speed,OpRole role)
        {
            var run=Begin();
            var h=run.Player;
            int parked=h.PatrolReady;
            Assert.AreEqual(2,parked);
            Assert.IsTrue(run.Battle.CanDispatch(mission));
            Advance(run,1,ScoutOrder.Send,mission);
            var team=h.Crew.Team(h.PatrolTeam);
            Assert.AreEqual(role,team.Role);
            Assert.AreEqual(OpDuty.Sortie,team.Duty);
            Assert.IsFalse(h.Crew.CanWork(team.Home));
            Assert.IsFalse(run.Assign(team.Number,OpOrder.Rescue));
            Assert.IsTrue(team.People.All(p=>p.Outside));
            Assert.AreEqual(mission==EngineerMission.Foot ? parked : parked-1,h.PatrolReady);
            Assert.AreEqual(180m+(decimal)speed,run.Battle.Intel.PatrolX);
            Advance(run,1,ScoutOrder.Send,EngineerMission.BridgeLayer,false,1200);
            Assert.AreEqual(180m+2*(decimal)speed,run.Battle.Intel.PatrolX);
            Assert.AreEqual(mission,run.Battle.Intel.Mission);
            var save=run.Save();
            Assert.IsTrue(OperationRun.TryRestore(save,out var copy));
            Assert.AreEqual(save,copy.Save());
            Assert.AreEqual(h.PatrolReady,copy.Player.PatrolReady);
            Assert.AreEqual(h.PatrolTeam,copy.Player.PatrolTeam);
            Assert.AreEqual(mission,copy.Battle.Intel.Mission);
            Advance(copy,2,ScoutOrder.Recall);
            Assert.AreEqual(parked,copy.Player.PatrolReady);
            Assert.AreEqual(0,copy.Player.PatrolTeam);
            Assert.IsFalse(copy.Player.Crew.People.Any(p=>p.Outside));
        }

        [Test]
        public void FieldKitsRequireTheirOwnPeopleAndAMissingRadioRecallsTheObserver()
        {
            var run=Begin(OpBlueprint.Exhibition(OpFrame.Wheeled));
            Assert.IsFalse(run.Battle.CanDispatch(EngineerMission.Carrier));
            Assert.IsFalse(run.Battle.CanDispatch(EngineerMission.Foot));
            Assert.IsTrue(run.Battle.CanDispatch(EngineerMission.Scout));
            Advance(run,4,ScoutOrder.Send,EngineerMission.Scout);
            var radio=run.Player.Find(OpRole.Radio);
            run.Player.Damage(radio,radio.MaxHp);
            Advance(run);
            Assert.AreEqual(ScoutStatus.Returning,run.Battle.Intel.Patrol);
            Assert.IsFalse(run.Battle.Intel.PatrolLinked);
            Advance(run,3);
            Assert.AreEqual(1,run.Player.PatrolReady);
        }

        [Test]
        public void AutomaticSearchWithdrawsAcrossTheBridgeEvenAfterTheParapetHidesTheTarget()
        {
            var run=Begin();
            Range(run.Battle,2150,3140);
            Advance(run,42,ScoutOrder.Send,waypoint:2700);
            Assert.IsTrue(run.Battle.Intel.BridgeKnown);
            Assert.AreEqual(2700m,run.Battle.Intel.PatrolX);
            Range(run.Battle,2150,2897);
            Advance(run,30,ScoutOrder.Send);
            Assert.That(run.Battle.Intel.PatrolX,Is.LessThan(2400m));
            Assert.IsTrue(run.Battle.Intel.Visual);
            Assert.IsTrue(run.Battle.Searching);
        }

        [Test]
        public void RadarEmitsAfterChargingWithoutAnOpticalContactAndDisclosesNoRoom()
        {
            var run=Begin(OpBlueprint.Exhibition(OpFrame.Wheeled));
            var h=run.Player;
            Range(run.Battle,1390,3680);
            Assert.IsTrue(h.CanScan);
            Assert.IsFalse(h.ScannerOnline);
            Advance(run,1,scan:true);
            Assert.AreEqual(2,h.ScanLeft);
            Assert.AreEqual(RangeArmament.Capacity-6,h.Charge);
            Assert.IsNull(run.Battle.Intel.MinX);
            var command=run.Battle.InitialOrder;
            command.Scan=true;
            Assert.IsFalse(run.Issue(run.Battle.Time,command));
            Advance(run,2);
            var i=run.Battle.Intel;
            Assert.AreEqual(OpSignal.Radar,i.Signal);
            Assert.IsFalse(i.Visual || i.Heard);
            Assert.IsNull(run.Battle.Observed);
            Assert.IsTrue(i.CanAim(3680));
            Assert.IsEmpty(i.Snapshot.Structures);
            var reports=(RangeIntel)typeof(OperationEngagement).GetField("_intel",Internal).GetValue(run.Battle);
            Assert.AreEqual(OpSignal.Emission,reports.East.Signal);
            Assert.IsFalse(reports.East.Visual || reports.East.Heard);
            Assert.IsTrue(reports.East.CanAim(1390));
            Assert.IsFalse(h.CanScan);
        }

        [Test]
        public void AnInterruptedScanDoesNotInventAContactOrRefundItsCharge()
        {
            var run=Begin();
            var h=run.Player;
            Assert.IsTrue(h.ScannerOnline);
            Advance(run,1,scan:true);
            Assert.AreEqual(3,h.ScanLeft);
            var save=run.Save();
            Assert.IsTrue(OperationRun.TryRestore(save,out var copy));
            Assert.AreEqual(3,copy.Player.ScanLeft);
            Assert.AreEqual(h.Charge,copy.Player.Charge);
            var radar=h.Find(OpRole.Radar);
            h.Damage(radar,radar.MaxHp);
            Advance(run);
            Assert.AreEqual(0,h.ScanLeft);
            Assert.IsFalse(h.CanScan);
            Assert.IsTrue(h.Events.Any(e=>e.Code=="op.pulseFail"));
            Assert.IsNull(run.Battle.Intel.Survey);
            Assert.IsNull(run.Battle.Intel.MinX);
            Advance(copy,3);
            Assert.IsTrue(copy.Player.Events.Any(e=>e.Code=="op.pulseEmpty"));
        }

        [Test]
        public void DeepSurveyRevealsOnlyTheRecordedStageAndNeverFollowsTheHiddenHull()
        {
            var run=Begin();
            Range(run.Battle,2100,2990);
            for(int stage=1;stage<=3;stage++)
            {
                if(stage>1) Advance(run,run.Player.ScanCooldown);
                Assert.IsTrue(run.Player.CanScan);
                Advance(run,4,scan:true);
                var i=run.Battle.Intel;
                Assert.AreEqual(stage,i.Survey.Grade);
                Assert.IsFalse(i.Visual);
                Assert.IsNull(run.Battle.VisiblePose);
                var structure=i.Snapshot.Structures.Single();
                Assert.AreEqual(BattleIntelStructureSource.TacticalScanner,structure.Source);
                Assert.AreSame(i.Survey.Plan,structure.Plan);
                Assert.AreEqual(stage>=2,structure.Plan.HasCompleteCellCoverage);
                Assert.AreEqual(stage==3,i.Survey.LifeSigns.Count>0);
            }
            var last=run.Battle.Intel.Survey;
            Range(run.Battle,420,4600);
            Advance(run,25);
            Assert.IsNull(run.Battle.Intel.MinX);
            Assert.AreSame(last,run.Battle.Intel.Survey);
            Assert.AreSame(last.Plan,run.Battle.Intel.Snapshot.Structures.Single().Plan);
            Assert.IsFalse(run.Battle.Intel.Visual);
        }

        [Test]
        public void DamagedAndLostSlotsRemainUnavailableUntilPaidServiceAndSurviveRefit()
        {
            var run=OperationRun.Sortie(Flagship);
            int supply=run.Player.PatrolSupplies;
            var damage=typeof(OpPatrolVehicle).GetProperty(nameof(OpPatrolVehicle.Damage));
            damage.SetValue(run.Player.PatrolFleet[0],100);
            damage.SetValue(run.Player.PatrolFleet[1],50);
            Assert.AreEqual(0,run.Player.PatrolReady);
            Assert.IsFalse(run.ServicePatrol(0));
            Assert.IsFalse(run.ServicePatrol(3));
            Assert.IsTrue(run.Refit(OpBlueprint.Exhibition(OpFrame.Tracked)));
            Assert.AreEqual(0,run.Player.PatrolReady);
            Assert.AreEqual(50,run.Player.PatrolFleet[1].Damage);
            Assert.IsTrue(run.ServicePatrol(1));
            Assert.IsFalse(run.ServicePatrol(1));
            Assert.IsTrue(run.Refit(Flagship));
            Assert.AreEqual(supply-6,run.Player.PatrolSupplies);
            Assert.IsTrue(run.ServicePatrol(2));
            Assert.AreEqual(2,run.Player.PatrolReady);
            Assert.AreEqual(supply-8,run.Player.PatrolSupplies);
            Assert.AreEqual(2,run.ServiceDays);
        }

        [Test]
        public void LostLastVehicleCannotSendTheNextPrebattleReport()
        {
            var run=OperationRun.Sortie(Flagship);
            Assert.IsTrue(run.SetGarrison(OpGarrison.Outpost));
            Assert.IsTrue(run.Depart(OpPlace.Redoubt,ConvoyRoute.Quarry,true,RangeWeather.Rain));
            Assert.IsTrue(run.Arrive());
            var b=run.Battle;
            var defenders=(OperationHull)typeof(OperationEngagement).GetField("_enemy",Internal).GetValue(b);
            Assert.AreEqual(1,defenders.PatrolReady);
            void Order(int phases,bool target=false,bool withdraw=false)
            {
                var cmd=b.InitialOrder;
                cmd.Course=0;
                cmd.Scout=ScoutOrder.Keep;
                cmd.Fire=OpFire.Hold;
                cmd.Phases=phases;
                cmd.Withdraw=withdraw;
                if(target)
                {
                    var shot=cmd.GetPost(run.Player.Roof.Id);
                    shot.Mode=OpMode.Player;
                    shot.Track=false;
                    shot.X=2517;
                    shot.Height=0;
                    shot.Weapon=RangeWeapon.HighExplosive;
                    cmd.SetPost(run.Player.Roof.Id,shot);
                }
                Assert.IsTrue(run.Issue(b.Time,cmd));
                while(b.Active) Assert.IsTrue(run.Step(b.Time));
            }
            while(b.Tick<135) Order(System.Math.Min(8,135-b.Tick));
            Order(10,target:true);
            Order(9);
            Assert.IsTrue(defenders.PatrolFleet.Single().Lost);
            Order(3,withdraw:true);
            Assert.IsTrue(run.AcceptReport());
            Assert.IsTrue(OperationRun.TryRestore(run.Save(),out var replay));
            Assert.IsTrue(replay.Depart(OpPlace.Redoubt,ConvoyRoute.Quarry,true,RangeWeather.Calm));
            Assert.IsTrue(replay.Arrive());
            Advance(replay,16);
            Assert.IsFalse(replay.Battle.Stopped);
            Assert.IsFalse(replay.BaseGone);
        }

        [TestCase(1080,true)]
        [TestCase(1070,false)]
        public void ARealBlastCostsAVehicleOrDamagesItAndServiceReplaysExactly(int aim,bool destroyed)
        {
            var run=Begin();
            var h=run.Player;
            var b=run.Battle;
            Advance(run,60,ScoutOrder.Send,waypoint:1080);
            Assert.AreEqual(1080m,b.Intel.PatrolX);
            var cmd=b.InitialOrder;
            cmd.Phases=10;
            cmd.Course=0;
            cmd.Scout=ScoutOrder.Keep;
            var shot=cmd.GetPost(h.Roof.Id);
            shot.Mode=OpMode.Player;
            shot.Track=false;
            shot.X=aim;
            shot.Height=0;
            shot.Weapon=RangeWeapon.HighExplosive;
            cmd.SetPost(h.Roof.Id,shot);
            Assert.IsTrue(run.Issue(b.Time,cmd));
            while(b.Active) Assert.IsTrue(run.Step(b.Time));
            Advance(run,6);
            Assert.AreEqual(ScoutStatus.Returning,b.Intel.Patrol);
            Assert.AreEqual(destroyed,b.Intel.Evacuating);
            Assert.AreEqual(destroyed,h.PatrolFleet[0].Lost);
            Assert.AreEqual(destroyed ? 100 : 25,h.PatrolFleet[0].Damage);
            Assert.AreEqual(destroyed ? 1 : 0,h.Crew.Dead);
            Assert.AreEqual(1,h.PatrolReady);
            Assert.IsFalse(b.CanDispatch(EngineerMission.BridgeLayer));
            Assert.IsTrue(OperationRun.TryRestore(run.Save(),out var copy));
            Assert.AreEqual(destroyed,copy.Battle.Intel.Evacuating);
            Assert.AreEqual(b.Intel.PatrolX,copy.Battle.Intel.PatrolX);

            var recall=b.InitialOrder;
            recall.Withdraw=true;
            recall.Scout=ScoutOrder.Keep;
            Assert.IsTrue(run.Issue(b.Time,recall));
            while(b.Active) Assert.IsTrue(run.Step(b.Time));
            Assert.IsTrue(run.AcceptReport());
            Assert.AreEqual(0,h.PatrolTeam);
            Assert.AreEqual(1,h.PatrolReady);
            Assert.IsFalse(h.Crew.People.Any(p=>p.Outside));
            Assert.IsTrue(run.ServicePatrol(1));
            Assert.AreEqual(2,h.PatrolReady);
            Assert.IsTrue(OperationRun.TryRestore(run.Save(),out var serviced));
            Assert.AreEqual(h.PatrolReady,serviced.Player.PatrolReady);
            Assert.AreEqual(h.PatrolSupplies,serviced.Player.PatrolSupplies);
            Assert.AreEqual(h.Crew.Dead,serviced.Player.Crew.Dead);
        }
    }
}
