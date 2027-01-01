using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationTacticsTests
    {
        private static OpBlueprint Default=>OpBlueprint.Flagship(OpFrame.Tracked);

        private static OperationRun Encounter(OpGarrison formation=OpGarrison.Redoubt,bool atBase=false,
            bool ai=true,RangeWeather weather=RangeWeather.Calm,OpFrame frame=OpFrame.Tracked,int seed=71)
        {
            var run=OperationRun.Sortie(OpBlueprint.Flagship(frame),seed);
            if(formation!=OpGarrison.Redoubt) Assert.IsTrue(run.SetGarrison(formation));
            Assert.IsTrue(run.Depart(atBase ? OpPlace.Redoubt : OpPlace.Patrol,ConvoyRoute.Road,ai,weather));
            Assert.IsTrue(run.Arrive());
            return run;
        }

        private static void Resolve(OperationRun run,OpCommand cmd)
        {
            var battle=run.Battle;
            Assert.IsTrue(run.Issue(battle.Time,cmd),"Order at "+battle.Tick);
            while(run.Stage==OpStage.Battle && battle.Active)
                Assert.IsTrue(run.Step(battle.Time));
        }

        private static OperationRun Replay(OperationRun run)
        {
            string log=run.Save();
            Assert.IsTrue(OperationRun.TryRestore(log,out var replay),log.Substring(0,20));
            Assert.AreEqual(log,replay.Save());
            Assert.AreEqual(run.Player.Alarm,replay.Player.Alarm);
            Assert.AreEqual(run.Player.PatrolReady,replay.Player.PatrolReady);
            Assert.AreEqual(run.Player.AvailableHorsePower,replay.Player.AvailableHorsePower);
            Assert.AreEqual(run.Battle?.VisibleBearing,replay.Battle?.VisibleBearing);
            Assert.AreEqual(run.Battle?.Decision,replay.Battle?.Decision);
            Assert.AreEqual(run.Garrison,replay.Garrison);
            CollectionAssert.AreEqual(run.Player.Posts.Select(p=>p.Fired),replay.Player.Posts.Select(p=>p.Fired));
            return replay;
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        public void PreviewAndRoadHaveOneSpeedCostAndPowerModel(OpFrame frame)
        {
            var drawing=OpBlueprint.Flagship(frame);
            var report=drawing.TacticalReview();
            Assert.IsTrue(report.Valid,string.Join(",",report.Issues.Select(i=>i.Code)));
            var run=OperationRun.Sortie(drawing);
            var h=run.Player;
            var leg=run.Survey(OpPlace.Patrol);
            Assert.AreEqual(report.HorsePower,h.AvailableHorsePower);
            Assert.AreEqual(report.Cruise,h.SpeedLimit,1e-8);
            Assert.AreEqual(report.PatrolCost,leg.Cost);
            Assert.AreEqual(report.ReturnCost,leg.Reserve);
            Assert.AreEqual(report.FuelRate,h.FuelRate);
            Assert.AreEqual(Math.Ceiling(leg.Distance/h.SpeedLimit),leg.Time);
            Assert.IsTrue(leg.Allowed);
            Assert.IsTrue(h.Posts.Any(p=>p.Artillery));
            double full=h.SpeedLimit;
            var engine=h.Find(OpRole.Engine);
            h.Damage(engine,engine.MaxHp);
            Assert.That(h.SpeedLimit,Is.GreaterThan(0).And.LessThan(full));
            Assert.Less(h.AvailableHorsePower,report.HorsePower);
            Assert.GreaterOrEqual(run.Survey(OpPlace.Patrol).Time,leg.Time);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        public void DemonstratorCanReachTheFortManeuverAndReturnIntact(OpFrame frame)
        {
            var drawing=OpBlueprint.Flagship(frame);
            var report=drawing.TacticalReview();
            var run=OperationRun.Sortie(drawing);
            var roads=Enumerable.Range(0,4)
                .Select(i=>run.Survey(OpPlace.Redoubt,(ConvoyRoute)i)).Where(leg=>leg.Allowed);
            Assert.Greater(report.ManeuverCost,0);
            Assert.IsTrue(roads.Any(leg=>leg.Cost+leg.Reserve+60*report.ManeuverCost<=run.Player.Fuel),
                "At least one route must leave 600 phases at cruise and the return reserve.");
        }

        [Test]
        public void GearRatioAndGrossMassBothMatter()
        {
            double Speed(OpFrame f)=>OpBlueprint.Flagship(f).TacticalReview().Cruise;
            Assert.Greater(Speed(OpFrame.Wheeled),Speed(OpFrame.Tracked)*1.5);
            Assert.Greater(Speed(OpFrame.Wheeled),Speed(OpFrame.Walker));
            Assert.Greater(Speed(OpFrame.Walker),Speed(OpFrame.Tracked));
            Assert.Greater(Speed(OpFrame.Tracked),Speed(OpFrame.Gravity));
            var d=new OperationDraft(Default);
            var light=d.Configure(OpBlueprint.MinArmor,Default.BowWeapon).BuildTactical();
            Assert.Greater(light.Cruise,Speed(OpFrame.Tracked));
            Assert.AreEqual(Default.TacticalReview().HorsePower,light.AvailableHorsePower);
        }

        [Test]
        public void PreviewDoesNotAccelerateAndReversingConsumesTheQuotedReserve()
        {
            var run=Encounter(ai:false);
            var b=run.Battle;
            var cmd=b.InitialOrder;
            cmd.Phases=1;
            cmd.Course=1;
            cmd.Scout=ScoutOrder.Keep;
            string snapshot=run.Save();
            for(int i=0;i<30;i++) b.Preview(cmd,0);
            Assert.AreEqual(snapshot,run.Save());
            Assert.AreEqual(0,b.WestPose.Velocity);
            Assert.IsTrue(run.Issue(b.Time,cmd));
            var token=b.Time;
            Assert.IsTrue(run.Step(token));
            var first=b.WestPose.Velocity;
            Assert.IsFalse(run.Step(token));
            Assert.AreEqual(first,b.WestPose.Velocity);
            cmd.Phases=8;
            Resolve(run,cmd);
            Assert.Greater(b.WestPose.Velocity,first);
            Assert.AreEqual(run.Player.SpeedLimit*OperationEngagement.TacticalSeconds/3.6,
                b.WestPose.Velocity,1e-7);
            int reverse=run.RetreatFuel-run.Route.Cost;
            Assert.Greater(reverse,0);
            int fuel=run.Player.Fuel;
            cmd.Withdraw=true;
            Resolve(run,cmd);
            Assert.AreEqual(OpOutcome.Retreat,b.Outcome);
            Assert.AreEqual(reverse,fuel-run.Player.Fuel);
        }

        [Test]
        public void LegacyHistoryKeepsItsRulesUntilTheConfirmedRefit()
        {
            var run=OperationRun.Front(OpFrame.Tracked);
            Assert.IsTrue(run.Save().StartsWith("BM2,"));
            Assert.IsTrue(run.Refit(OpBlueprint.Template(OpFrame.Tracked)));
            Assert.IsTrue(run.Save().StartsWith("BM3,"));
            Assert.IsFalse(run.Player.Tactical);
            run=Replay(run);
            Assert.IsFalse(run.SetGarrison(OpGarrison.Guard));
            Assert.IsTrue(run.RefitTactical(Default));
            Assert.IsTrue(run.Save().StartsWith("BM4,"));
            Assert.IsTrue(run.Save().Contains("\n14,"));
            Assert.IsTrue(run.SetGarrison(OpGarrison.Guard));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road));
            Assert.IsTrue(run.Arrive());
            Assert.IsTrue(run.SetAlarm(true));
            var c=run.Battle.InitialOrder;
            c.Scan=true;
            Resolve(run,c);
            Assert.IsTrue(Replay(run).Player.Tactical);
            Assert.IsFalse(OperationRun.TryRestore(run.Save().Replace("BM4,","BM3,"),out _));
        }

        [TestCase(OpGarrison.Outpost,RangeWeather.Calm,true,true)]
        [TestCase(OpGarrison.Outpost,RangeWeather.Rain,true,false)]
        [TestCase(OpGarrison.Outpost,RangeWeather.Calm,false,false)]
        [TestCase(OpGarrison.Guard,RangeWeather.Calm,true,false)]
        [TestCase(OpGarrison.Redoubt,RangeWeather.Calm,true,false)]
        public void OnlyAnOutmatchedInformedGarrisonLeavesBeforeContact(OpGarrison garrison,
            RangeWeather weather,bool ai,bool evacuates)
        {
            var run=Encounter(garrison,true,ai,weather);
            var b=run.Battle;
            Assert.IsFalse(run.CanSetGarrison);
            Assert.IsNull(b.VisibleBearing);
            Assert.IsNull(b.Observed);
            Assert.IsNull(b.Intel.IdentifiedX);
            var cmd=b.InitialOrder;
            cmd.Scout=ScoutOrder.Keep;
            cmd.Phases=6;
            Resolve(run,cmd);
            Assert.AreEqual(OpDecision.Fighting,b.Decision);
            Assert.IsFalse(run.Player.Events.Any(e=>e.Code.StartsWith("bearing")));
            run=Replay(run);
            b=run.Battle;
            for(int i=0;i<8 && run.Stage==OpStage.Battle;i++) Resolve(run,cmd);
            Assert.AreEqual(evacuates,b.Decision==OpDecision.Scuttled);
            Assert.AreEqual(evacuates,b.Stopped);
            Assert.AreEqual(evacuates,run.BaseGone);
            if(evacuates)
            {
                Assert.AreEqual(OpStage.Report,run.Stage);
                Assert.AreEqual(0,run.Player.Posts.Sum(p=>p.Fired));
                Assert.IsTrue(run.Player.Events.Any(e=>e.Code=="resultScuttled"));
            }
            Replay(run);
        }

        [Test]
        public void ModernDrawingCanAdoptTacticsWithoutAnArtificialEdit()
        {
            var fit=OpBlueprint.Exhibition(OpFrame.Tracked);
            var old=OperationRun.Front(fit);
            Assert.IsFalse(old.Refit(fit));
            Assert.IsTrue(old.RefitTactical(fit));
            var run=Replay(old);
            Assert.IsTrue(run.Player.Tactical);
            Assert.IsTrue(OperationDrawing.Same(run.Player.Design,fit));
            Assert.IsFalse(run.RefitTactical(fit));
        }

        [TestCase(1)]
        [TestCase(4)]
        [TestCase(5)]
        public void WithdrawalCannotReopenAPostDuringEvacuation(int wait)
        {
            var run=Encounter(OpGarrison.Outpost,true);
            var cmd=run.Battle.InitialOrder;
            cmd.Fire=OpFire.Stop;
            cmd.Course=0;
            cmd.Scout=ScoutOrder.Keep;
            cmd.Phases=wait;
            Resolve(run,cmd);
            cmd.Phases=3;
            cmd.Withdraw=true;
            Resolve(run,cmd);
            Assert.AreEqual(OpOutcome.Retreat,run.Battle.Outcome);
            run=Replay(run);
            cmd.Withdraw=false;
            for(int i=0;i<8 && run.Stage==OpStage.Battle;i++) Resolve(run,cmd);
            Assert.AreEqual(OpStage.Report,run.Stage);
            Assert.AreEqual(OpOutcome.Retreat,run.Result);
            Assert.AreEqual(OpDecision.Scuttled,run.Battle.Decision);
            Assert.IsTrue(run.BaseGone);
            Assert.IsTrue(run.AcceptReport());
            Assert.AreEqual(OpPlace.Home,run.Place);
            Assert.IsFalse(Replay(run).Survey(OpPlace.Redoubt).Allowed);
        }

        [Test]
        public void RetreatDoesNotAllowReplacingTheOpposition()
        {
            var run=Encounter(OpGarrison.Guard,true);
            var cmd=run.Battle.InitialOrder;
            cmd.Withdraw=true;
            cmd.Scout=ScoutOrder.Keep;
            do Resolve(run,cmd); while(run.Stage==OpStage.Battle && run.Battle.Tick<60);
            Assert.IsTrue(run.AcceptReport());
            Assert.IsFalse(run.CanSetGarrison);
            Assert.IsFalse(Replay(run).SetGarrison(OpGarrison.Outpost));
        }

        [Test]
        public void StandardEncounterAllowsRangingAndSustainedFireBeforeTheDecision()
        {
            var run=Encounter();
            var b=run.Battle;
            var cmd=b.InitialOrder;
            cmd.Course=1;
            cmd.Fire=OpFire.Ready;
            int fix=0,firstSalvo=0;
            while(run.Stage==OpStage.Battle && b.Tick<600)
            {
                Resolve(run,cmd);
                cmd.Scout=ScoutOrder.Keep;
                if(fix==0 && b.Intel.Visual) fix=b.Tick;
                if(firstSalvo==0 && run.Player.Posts.Any(p=>p.Fired>0)) firstSalvo=b.Tick;
            }
            Assert.That(fix,Is.InRange(120,260));
            Assert.That(firstSalvo,Is.InRange(fix,fix+24));
            Assert.Greater(b.Tick-firstSalvo,50);
            Assert.IsTrue(run.Player.Posts.Any(p=>p.Artillery && p.Fired>=4));
            Assert.That(b.Tick*OperationEngagement.TacticalSeconds/60,Is.InRange(10,23));
            Assert.IsTrue(b.Settled);
            Assert.IsTrue(run.PatrolGone);
            Replay(run);
        }
    }
}
