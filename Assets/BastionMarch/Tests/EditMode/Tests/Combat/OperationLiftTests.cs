using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationLiftTests
    {
        private static OpBlueprint Tracked => OpBlueprint.Template(OpFrame.Tracked);

        private static OpBlueprint FootOnly()
        {
            var draft=new OperationDraft(Tracked);
            Assert.That(draft.Commit(draft.Stroke(20,0,21,0,'X')),Is.True);
            Assert.That(draft.Current.Review().Valid,Is.False);
            return draft.Paint(14,1,'I');
        }

        private static OperationRun Start(OpBlueprint drawing)
        {
            var run=OperationRun.Front(drawing);
            Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.False);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            return run;
        }

        private static void Phase(OperationRun run,int course=0)
        {
            var b=run.Battle;
            var order=b.InitialOrder;
            order.Phases=1;
            order.Course=course;
            order.Scout=ScoutOrder.Keep;
            order.Fire=OpFire.Hold;
            Assert.That(run.Issue(b.Time,order),Is.True);
            Assert.That(run.LiftOrder(0,OpFreight.Recall),Is.False);
            var token=b.Time;
            Assert.That(run.Step(token),Is.True);
            int after=run.Player.Tick;
            Assert.That(run.Step(token),Is.False);
            Assert.That(run.Player.Tick,Is.EqualTo(after));
        }

        private static OperationRun Restore(OperationRun run)
        {
            var save=run.Save();
            Assert.That(save,Does.StartWith("BM3,"));
            Assert.That(OperationRun.TryRestore(save,out var copy),Is.True);
            Assert.That(copy.Save(),Is.EqualTo(save));
            var lift=run.Player.Lifts.Single();
            var other=copy.Player.Lifts.Single();
            Assert.That(other.Deck,Is.EqualTo(lift.Deck));
            Assert.That(other.PreviousDeck,Is.EqualTo(lift.PreviousDeck));
            Assert.That(other.Load,Is.EqualTo(lift.Load));
            Assert.That(other.Stage,Is.EqualTo(lift.Stage));
            Assert.That(other.Stalled,Is.EqualTo(lift.Stalled));
            Assert.That(other.Team,Is.EqualTo(lift.Team));
            Assert.That(copy.Player.Belts,Is.EqualTo(run.Player.Belts));
            Assert.That(copy.Player.Tripod?.Loaded,Is.EqualTo(run.Player.Tripod?.Loaded));
            Assert.That(copy.Player.Crew.People.Select(p=>p.Outside),
                Is.EqualTo(run.Player.Crew.People.Select(p=>p.Outside)));
            return copy;
        }

        [Test]
        public void OneClickInstallsTheWholeColumnAndMoveOrCopyNeverTakesHalf()
        {
            var d=new OperationDraft(Tracked);
            Assert.That(d.Commit(d.Stroke(15,0,15,4,'X')),Is.True);
            Assert.That(d.Current.Review().Valid,Is.False);
            Assert.That(d.Commit(d.Paint(15,2,'S')),Is.True);
            Assert.That(d.Current.Rows,Is.EqualTo(Tracked.Rows));
            Assert.That(d.Paint(14,1,'S'),Is.SameAs(d.Current),"Do not silently remove W and C");
            Assert.That(d.Transfer(15,1,14,4,false),Is.SameAs(d.Current));
            Assert.That(d.Transfer(14,4,15,2,false),Is.SameAs(d.Current));
            Assert.That(d.Commit(d.Stroke(14,0,14,4,'X')),Is.True);
            var moved=d.Transfer(15,1,14,3,false);
            var copied=d.Transfer(15,4,14,0,true);
            for(int y=0;y<5;y++)
            {
                Assert.That(moved.Rows[y].Substring(14,2),Is.EqualTo("SX"));
                Assert.That(copied.Rows[y].Substring(14,2),Is.EqualTo("SS"));
            }
            Assert.That(moved.Build().Lifts.Count,Is.EqualTo(1));
            var h=copied.Build();
            Assert.That(h.Lifts.Count,Is.EqualTo(2));
            Assert.That(h.Crew.Teams.Count(t=>t.Role==OpRole.Shaft),Is.EqualTo(2));
            foreach(var lift in h.Lifts)
            {
                Assert.That(lift.Stops.Select(id=>h.Rooms[id].Y),Is.EqualTo(Enumerable.Range(0,h.Decks)));
                Assert.That(lift.Stops.All(id=>h.Rooms[id].X==lift.X),Is.True);
            }
            Assert.That(d.Commit(copied) && d.Undo() && d.Redo(),Is.True);
            Assert.That(d.Current,Is.SameAs(copied));
        }

        [Test]
        public void TwoLiftsMayReachTheSameFreeRoofPlateButCannotDispatchTheSameGun()
        {
            var drawing=new OperationDraft(Tracked).Stroke(13,0,13,4,'S');
            Assert.That(drawing.Review().Valid,Is.True,
                string.Join(", ",drawing.Review().Issues.Select(i=>i.Code)));
            var run=Start(drawing);
            var h=run.Player;
            Assert.That(h.Lifts.Count,Is.EqualTo(2));
            Assert.That(h.Lifts.All(l=>l.TripodCell==14-h.DesignLeft && l.CanSend(OpFreight.Tripod)),Is.True);
            Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.True);
            Assert.That(run.LiftOrder(1,OpFreight.Tripod),Is.False);
            Assert.That(run.LiftOrder(0,OpFreight.Recall),Is.True);
            Assert.That(run.LiftOrder(1,OpFreight.Tripod),Is.True);
            for(int i=0;i<h.Decks+1;i++) Phase(run);
            Assert.That(h.Tripod,Is.Not.Null);
            Assert.That(h.Tripod.Loaded+h.Belts,Is.EqualTo(h.BeltLimit));
            Assert.That(h.Events.Count(e=>e.Code=="op.liftRoof"),Is.EqualTo(1));
            Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.False);
            Assert.That(OperationRun.TryRestore(run.Save(),out var copy),Is.True);
            Assert.That(copy.Player.Tripod.Loaded+copy.Player.Belts,Is.EqualTo(h.BeltLimit));
        }

        [Test]
        public void FootOnlyColumnNeedsAssaultTeamAndRejectsScoutVehicle()
        {
            var plan=FootOnly();
            Assert.That(plan.Review().Valid,Is.True);
            Assert.That(plan.Review().Issues.Any(i=>i.Code=="footOnly" && i.Severity==1),Is.True);
            var run=Start(plan);
            Assert.That(run.Player.Find(OpRole.Hangar),Is.Null);
            var battle=run.Battle;
            var order=battle.InitialOrder;
            Assert.That(order.Scout,Is.EqualTo(ScoutOrder.Keep));
            order.Scout=ScoutOrder.Send;
            Assert.That(run.Issue(battle.Time,order),Is.False);
            Assert.That(run.LiftOrder(0,OpFreight.Assault),Is.True);
            Assert.That(run.Player.Tick,Is.Zero);
        }

        [Test]
        public void TripodAndBeltAreTransferredExactlyOnceThroughAReplay()
        {
            var run=Start(Tracked);
            var h=run.Player;
            int stock=h.Belts;
            int posts=h.Posts.Count;
            int depot=h.Find(OpRole.Magazine).Id;
            var lift=h.Lifts.Single();
            Assert.That(lift.TripodCell,Is.GreaterThanOrEqualTo(0));
            Assert.That(run.LiftOrder(-1,OpFreight.Tripod),Is.False);
            Assert.That(run.LiftOrder(1,OpFreight.Tripod),Is.False);
            Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.True);
            var before=run.Save();
            for(int i=0;i<5;i++)
            {
                Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.False);
                Assert.That(lift.CanSend(OpFreight.Tripod),Is.False);
                run.Battle.Preview(run.Battle.InitialOrder,0);
                h.FeedRoute(h.Roof);
                Assert.That(run.Save(),Is.EqualTo(before));
            }
            Assert.That(lift.Stage,Is.EqualTo(OpLiftStage.Collect));
            Assert.That(h.Tick,Is.Zero);
            Phase(run);
            Phase(run);
            Assert.That(lift.Deck,Is.EqualTo(1));
            Assert.That(lift.Stage,Is.EqualTo(OpLiftStage.Transit));
            run=Restore(run);
            h=run.Player;
            lift=h.Lifts.Single();
            for(int y=2;y<h.Decks;y++)
            {
                Phase(run);
                Assert.That(lift.Deck,Is.EqualTo(y));
                Assert.That(lift.PreviousDeck,Is.EqualTo(y-1));
                Assert.That(h.Tripod,Is.Null);
                Assert.That(h.Belts,Is.EqualTo(stock));
            }
            Assert.That(lift.RoofOpen && !lift.KeelOpen,Is.True);
            Phase(run);
            Assert.That(h.Tripod,Is.Not.Null);
            Assert.That(h.Tripod.Weapon,Is.EqualTo(RangeWeapon.MachineGun));
            Assert.That(h.Tripod.Loaded,Is.EqualTo(RangeArmament.Belt));
            Assert.That(h.BeltsAt(depot),Is.EqualTo(stock-RangeArmament.Belt));
            Assert.That(h.Belts+h.Tripod.Loaded,Is.EqualTo(stock));
            Assert.That(h.Posts.Count,Is.EqualTo(posts));
            Assert.That(lift.Stage,Is.EqualTo(OpLiftStage.Returning));
            for(int y=h.Decks-1;y>0;y--) Phase(run);
            Assert.That(lift.Stage,Is.EqualTo(OpLiftStage.Idle));
            Assert.That(lift.Deck,Is.Zero);
            Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.False);
            var restored=Restore(run);
            Assert.That(restored.Player.Events.Count(e=>e.Code=="op.liftRoof"),Is.EqualTo(1));
            Assert.That(restored.LiftOrder(0,OpFreight.Tripod),Is.False);
        }

        [Test]
        public void PowerLossStopsCarButKeepsTheLadderConnectedAndPreservesAmmo()
        {
            var run=Start(Tracked);
            var h=run.Player;
            var lift=h.Lifts.Single();
            int gen=h.Crew.Teams.Single(t=>t.Role==OpRole.Generator).Number;
            int stock=h.Belts;
            Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.True);
            Phase(run);
            Phase(run);
            int floor=lift.Deck;
            Assert.That(run.Assign(gen,OpOrder.Repair),Is.True);
            Assert.That(lift.Operable,Is.False);
            Phase(run);
            Phase(run);
            Assert.That(lift.Deck,Is.EqualTo(floor));
            Assert.That(lift.Stalled,Is.True);
            Assert.That(h.Events.Count(e=>e.Code=="op.liftStopped"),Is.EqualTo(1));
            for(int y=1;y<h.Decks;y++)
            {
                int lower=lift.Stops[y-1],upper=lift.Stops[y];
                Assert.That(h.Neighbors(lower).Any(r=>r.Id==upper),Is.True);
                Assert.That(h.Neighbors(upper).Any(r=>r.Id==lower),Is.True);
            }
            Assert.That(h.FeedRoute(h.Roof).Available,Is.False);
            Assert.That(h.Tripod,Is.Null);
            Assert.That(h.Belts,Is.EqualTo(stock));
            Restore(run);
            Assert.That(run.Assign(gen,OpOrder.Auto),Is.True);
            Phase(run);
            Assert.That(lift.Stalled,Is.False);
            Assert.That(lift.Deck,Is.EqualTo(floor+1));
            Assert.That(run.LiftOrder(0,OpFreight.Recall),Is.True);
            Assert.That(run.LiftOrder(0,OpFreight.Recall),Is.False);
            for(int i=0;i<h.Decks;i++) Phase(run);
            Assert.That(lift.Stage,Is.EqualTo(OpLiftStage.Idle));
            Assert.That(h.Belts,Is.EqualTo(stock));
            Assert.That(h.Tripod,Is.Null);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TheSameSquadReturnsBeforeTheVehicleCanMove(bool manual)
        {
            var run=Start(FootOnly());
            int number=run.Player.Crew.Teams.Single(t=>t.Role==OpRole.Assault).Number;
            Assert.That(run.LiftOrder(0,OpFreight.Assault),Is.True);
            Assert.That(run.LiftOrder(0,OpFreight.Assault),Is.False);
            for(int i=0;i<10 && !run.Player.Lifts.Single().OnGround;i++) Phase(run);
            run=Restore(run);
            var h=run.Player;
            var lift=h.Lifts.Single();
            var team=h.Crew.Team(number);
            Assert.That(lift.Team,Is.EqualTo(number));
            Assert.That(lift.OnGround && lift.KeelOpen && !lift.RoofOpen,Is.True);
            Assert.That(h.Crew.People.Where(p=>p.Outside).Select(p=>p.Id),
                Is.EquivalentTo(team.People.Select(p=>p.Id)));
            double x=run.Battle.WestPose.X;
            if(manual)
            {
                Assert.That(run.LiftOrder(0,OpFreight.Recall),Is.True);
                Assert.That(run.LiftOrder(0,OpFreight.Recall),Is.False);
            }
            Phase(run,manual ? 0 : 1);
            Assert.That(run.Battle.WestPose.X,Is.EqualTo(x));
            Assert.That(run.Battle.WestPose.Velocity,Is.Zero);
            Assert.That(h.Crew.People.Any(p=>p.Outside),Is.False);
            Assert.That(lift.KeelOpen,Is.False);
            Assert.That(h.Events.Count(e=>e.Code=="op.liftBack"),Is.EqualTo(1));
            Phase(run,1);
            var pose=run.Battle.WestPose;
            Assert.That(pose.X+pose.Velocity,Is.GreaterThan(x));
            Restore(run);
        }
    }
}
