using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationLandingTests
    {
        private static OperationRun Begin(OpFrame frame=OpFrame.Tracked,bool legacy=false)
        {
            var plan=OpBlueprint.Flagship(frame);
            var run=legacy ? OperationRun.Sortie(plan) : OperationRun.FieldSortie(plan);
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            return run;
        }

        private static void Step(OperationRun run,ScoutOrder order=ScoutOrder.Keep,
            EngineerMission kit=EngineerMission.BridgeLayer,bool scan=false)
        {
            var b=run.Battle;
            var cmd=b.InitialOrder;
            cmd.Phases=1;
            cmd.Course=1;
            cmd.Scout=order;
            cmd.ScoutX=order==ScoutOrder.Send ? 1600 : 0;
            cmd.Kit=kit;
            cmd.Scan=scan;
            Assert.IsTrue(run.Issue(b.Time,cmd));
            var token=b.Time;
            Assert.IsTrue(run.Step(token));
            Assert.IsFalse(run.Step(token));
        }

        [TestCase(EngineerMission.Carrier)]
        [TestCase(EngineerMission.Foot)]
        [TestCase(EngineerMission.Scout)]
        [TestCase(EngineerMission.BridgeLayer)]
        public void StopLowerAndOpenBeforeLeavingThenCloseBeforeResuming(EngineerMission kit)
        {
            var run=Begin();
            var b=run.Battle;
            var h=run.Player;
            var ramp=h.Landing;
            int fleet=h.PatrolReady;
            Step(run);
            Assert.Greater(b.WestPose.Velocity,0);
            Step(run,ScoutOrder.Send,kit,true);
            Assert.AreEqual(OpLandingStage.Braking,ramp.Stage);
            Assert.IsTrue(ramp.Pending);
            Assert.Greater(h.ScanLeft,0,"The radar is independent of the drive lock");
            double x=b.WestPose.X;
            Assert.AreEqual(0,b.WestPose.Velocity);
            Assert.IsNull(b.Intel.PatrolX);
            Step(run);
            Assert.AreEqual(OpLandingStage.Lowering,ramp.Stage);
            Assert.Less(ramp.Height,ramp.PreviousHeight);
            Step(run);
            Assert.AreEqual(OpLandingStage.Opening,ramp.Stage);
            Assert.AreEqual(0,h.PatrolTeam);
            Assert.AreEqual(fleet,h.PatrolReady);
            Assert.IsNull(b.Intel.PatrolX);
            string save=run.Save();
            StringAssert.StartsWith("BM5,",save);
            Assert.IsTrue(OperationRun.TryRestore(save,out var copy));
            Assert.IsTrue(copy.Player.Landing.Pending);
            Step(run);
            Step(copy);
            Assert.AreEqual(run.Save(),copy.Save());
            Assert.AreEqual(OpLandingStage.Open,ramp.Stage);
            Assert.IsFalse(ramp.Pending);
            Assert.AreEqual(x,b.WestPose.X);
            Assert.AreEqual(0,b.WestPose.Velocity);
            Assert.AreEqual(kit,b.Intel.Mission);
            var door=h.Rooms[ramp.Room];
            bool foot=kit==EngineerMission.Foot;
            Assert.AreEqual(foot ? OpRole.Shaft : OpRole.Hangar,door.Role);
            Assert.AreEqual(fleet-(foot ? 0 : 1),h.PatrolReady);
            Assert.IsTrue(h.Crew.Team(h.PatrolTeam).People.All(p=>p.Outside));
            Assert.That((double)(b.Intel.PatrolX.Value-b.Intel.PatrolVelocity),
                Is.EqualTo(x+door.Center.X-h.Width*.5).Within(.00001));
            Step(run);
            Assert.AreEqual(OpLandingStage.Closing,ramp.Stage);
            Step(run);
            Assert.AreEqual(OpLandingStage.Raising,ramp.Stage);
            Assert.AreEqual(x,b.WestPose.X);
            Step(run);
            Assert.Greater(b.WestPose.Velocity,0);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Gravity)]
        public void CancelPendingDoesNotConsumePersonnelOrVehicle(OpFrame frame)
        {
            var run=Begin(frame);
            int fleet=run.Player.PatrolReady;
            Step(run,ScoutOrder.Send);
            Assert.IsTrue(run.Player.Landing.Pending);
            Assert.That(run.Battle.WestPose.Y,Is.InRange((double)MarchSuspension.HatchClearance,1.9999));
            Step(run,ScoutOrder.Recall);
            for(int i=0;i<5;i++) Step(run);
            Assert.IsFalse(run.Player.Landing.Pending);
            Assert.IsFalse(run.Player.Landing.Open);
            Assert.IsNull(run.Battle.Intel.PatrolX);
            Assert.AreEqual(fleet,run.Player.PatrolReady);
            Assert.AreEqual(0,run.Player.PatrolTeam);
            Assert.Greater(run.Battle.WestPose.Velocity,0);
        }

        [Test]
        public void AQueuedAssaultCannotOpenTheKeelAtSpeed()
        {
            var draft=new OperationDraft(OpBlueprint.Flagship(OpFrame.Tracked));
            var run=OperationRun.FieldSortie(draft.Paint(14,1,'I'));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            var h=run.Player;
            Step(run);
            Assert.IsTrue(run.LiftOrder(0,OpFreight.Assault));
            var lift=h.Lifts[0];
            for(int i=0;i<35 && !lift.OnGround;i++)
            {
                Step(run);
                Assert.AreEqual(0,run.Battle.WestPose.Velocity);
                if(lift.KeelOpen) Assert.IsTrue(h.Landing.Halted);
            }
            Assert.IsTrue(lift.OnGround);
            Step(run);
            Assert.IsFalse(lift.KeelOpen);
            Assert.AreEqual(0,run.Battle.WestPose.Velocity);
        }

        [Test]
        public void FourthEditionReplaysItsImmediateLaunch()
        {
            var run=Begin(legacy:true);
            Step(run,ScoutOrder.Send);
            Assert.IsNotNull(run.Battle.Intel.PatrolX);
            StringAssert.StartsWith("BM4,",run.Save());
            Assert.IsTrue(OperationRun.TryRestore(run.Save(),out var same));
            Assert.IsFalse(same.Player.FieldOps);
            Assert.AreEqual(run.Save(),same.Save());
        }
    }
}
