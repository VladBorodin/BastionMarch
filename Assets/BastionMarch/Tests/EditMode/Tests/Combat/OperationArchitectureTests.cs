using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationArchitectureTests
    {
        private static OpBlueprint Tracked => OpBlueprint.Template(OpFrame.Tracked).Upgrade();

        private static void Valid(OpBlueprint p)
        {
            var review=p.Review();
            Assert.IsTrue(review.Valid,string.Join(", ",review.Issues.Select(i=>i.Code)));
        }

        [Test]
        public void LiftMustHaveAnUnoccupiedAddressOnEveryDeck()
        {
            var draft=new OperationDraft(Tracked);
            draft.Commit(draft.Blank());
            draft.Commit(draft.FrameRect(3,0,9,0));
            Assert.IsFalse(draft.Current.CanMount(4,0,'S'));
            draft.Commit(draft.FrameRect(3,0,9,3));
            Assert.IsFalse(draft.Current.CanMount(4,4,'S'));
            Assert.AreSame(draft.Current,draft.Paint(4,4,'S'));
            draft.Commit(draft.Paint(5,2,'Q'));
            Assert.IsFalse(draft.Current.CanMount(5,1,'S'));
            Assert.AreSame(draft.Current,draft.Paint(5,1,'S'));
            Assert.IsTrue(draft.Current.CanMount(4,3,'S'));
            draft.Commit(draft.Paint(4,1,'S'));
            var fitted=draft.Current;
            Assert.AreEqual((4,0,1,4),fitted.Footprint(4,2));
            draft.Commit(draft.Dismantle(4,2));
            Assert.IsTrue(draft.Current.Rows.Take(4).All(r=>r[4]=='X'));
            Assert.IsTrue(draft.Undo());
            Assert.AreSame(fitted,draft.Current);
        }

        [Test]
        public void CopyMoveAndDismantleKeepTheEntireSiloAndNeverCutTheFrame()
        {
            var draft=new OperationDraft(Tracked);
            draft.Commit(draft.Blank());
            draft.Commit(draft.FrameRect(0,0,10,3));
            draft.Commit(draft.Paint(2,1,'w'));
            Assert.IsFalse(draft.Commit(draft.Paint(3,1,'w')));
            Assert.IsTrue(draft.Commit(draft.Transfer(3,2,5,2,true)));
            Assert.AreEqual((4,1,2,3),draft.Current.Footprint(4,3));
            Assert.IsTrue(draft.Commit(draft.Transfer(4,1,8,1,false)));
            string drawing=OperationDrawing.Write(draft.Current);
            Assert.That(drawing,Does.StartWith("D3:"));
            Assert.IsTrue(OperationDrawing.Read(drawing,out var saved));
            Assert.AreEqual(drawing,OperationDrawing.Write(saved));
            Assert.IsFalse(OperationDrawing.Read(drawing.Replace("ww","vv"),out _));
            draft=new OperationDraft(saved);
            draft.Commit(draft.Dismantle(8,3));
            Assert.IsTrue(draft.Current.Rows.Skip(1).Take(3).All(r=>r.Substring(2,8)=="wwXXXXXX"));
            Assert.IsTrue(draft.Undo());
            Assert.AreEqual((8,1,2,3),draft.Current.Footprint(9,2));
        }

        [TestCase('M')]
        [TestCase('F')]
        public void SealedDeckIsAWarningButSharedWallWithQuartersIsABlocker(char kind)
        {
            var draft=new OperationDraft(Tracked);
            draft.Commit(draft.Dismantle(26,0));
            draft.Commit(draft.FrameRect(23,3,24,3));
            draft.Commit(draft.Paint(23,3,kind));
            draft.Commit(draft.Paint(24,3,'N'));
            Valid(draft.Current);
            Assert.IsTrue(draft.Current.Review().Issues.Any(i=>i.Code=="housingDeck" && i.Severity==1));
            var conflict=draft.Paint(20,2,kind).Review();
            Assert.IsFalse(conflict.Valid);
            Assert.IsTrue(conflict.Issues.Any(i=>i.Code=="housing" && i.Severity==2));
        }

        [TestCase('A')]
        [TestCase('a')]
        [TestCase('b')]
        [TestCase('c')]
        public void AnyExposedDeckCanCarryAStationButTheEntireFootprintMustBeFree(char key)
        {
            var draft=new OperationDraft(OpBlueprint.Exhibition(OpFrame.Tracked));
            draft.Commit(draft.Dismantle(19,3));
            Assert.IsTrue(draft.Current.CanMount(19,3,key));
            draft.Commit(draft.Paint(19,3,key));
            Valid(draft.Current);
            int right=18+draft.Current.Part(key).Width;
            draft.Commit(draft.FrameRect(18,4,right,4));
            var issues=draft.Current.Review().Issues;
            Assert.IsTrue(issues.Any(i=>i.Code=="ledge" && i.X==19 && i.Y==3 && i.Severity==2));
            draft.Commit(draft.Dismantle(19,3));
            Assert.IsFalse(draft.Current.CanMount(19,3,key));
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Gravity)]
        public void ThePlatePathIsClosedAndAnIntactDraftPredictsTheActualJourney(OpFrame frame)
        {
            var design=OpBlueprint.Exhibition(frame);
            Valid(design);
            var report=design.Review();
            var run=OperationRun.Front(design);
            var h=run.Player;
            var joints=h.Panels.SelectMany(p=>new[]{p.Start,p.End}).GroupBy(p=>(p.X,p.Y));
            foreach(var joint in joints) Assert.AreEqual(2,joint.Count(),joint.Key.ToString());
            Assert.AreEqual(h.Posts.Count,report.Posts);
            var trip=run.Survey(OpPlace.Patrol,ConvoyRoute.Road);
            Assert.AreEqual(report.PatrolCost,trip.Cost);
            Assert.AreEqual(report.ReturnCost,trip.Reserve);
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false));
            Assert.IsTrue(run.Arrive());
            Assert.AreEqual(report.FuelLimit-report.PatrolCost,h.Fuel);
            Assert.Greater(run.RetreatFuel,report.ReturnCost);
            var cmd=run.Battle.InitialOrder;
            cmd.Fire=OpFire.Stop;
            cmd.Scout=ScoutOrder.Keep;
            cmd.Course=0;
            cmd.Phases=2;
            int start=h.Fuel;
            Assert.IsTrue(run.Issue(run.Battle.Time,cmd));
            while(run.Battle.Active) Assert.IsTrue(run.Step(run.Battle.Time));
            Assert.AreEqual(start,h.Fuel);
            cmd.Course=2;
            Assert.IsTrue(run.Issue(run.Battle.Time,cmd));
            while(run.Battle.Active) Assert.IsTrue(run.Step(run.Battle.Time));
            Assert.Less(h.Fuel,start);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Gravity)]
        public void OneFuelBayCanReachTheNeighbourButDoesNotGuaranteeAMission(OpFrame frame)
        {
            var p=OpBlueprint.Exhibition(frame);
            var rows=p.Rows.Select(row=>row.Replace("FF","FX")).ToArray();
            var design=new OpBlueprint(frame,rows,p.Armor,p.BowWeapon,modern:true);
            Valid(design);
            var estimate=design.Review();
            Assert.AreEqual(OpBlueprint.Fuel,estimate.FuelLimit);
            Assert.AreEqual(estimate.FuelLimit<estimate.PatrolCost+estimate.ReturnCost+estimate.ManeuverCost,
                estimate.Issues.Any(i=>i.Code=="reserveFuel"));
            var run=OperationRun.Front(design);
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false));
            Assert.IsTrue(run.Arrive());
            Assert.AreEqual(estimate.FuelLimit-estimate.PatrolCost,run.Player.Fuel);
        }

        [Test]
        public void UpgradeNeverEnlargesAnOldSingleBayGunOverItsNeighbour()
        {
            var p=OpBlueprint.Template(OpFrame.Tracked);
            var old=new OpBlueprint(p.Frame,p.Rows.Select(row=>row.Replace("TT","TX")),p.Armor,p.BowWeapon);
            Valid(old);
            var original=OperationDrawing.Write(old);
            var draft=new OperationDraft(old);
            Assert.IsTrue(draft.Commit(old.Upgrade()));
            Assert.AreEqual(old.Rows,draft.Current.Rows);
            Assert.IsTrue(draft.Current.Review().Issues.Any(i=>i.Code=="footprint" && i.Key=='T'));
            Assert.IsTrue(draft.Undo());
            Assert.AreEqual(original,OperationDrawing.Write(draft.Current));
        }

        [Test]
        public void FiveDrivesIncreasePayloadAndBurnMoreThanFourOrASmallGravVehicle()
        {
            var five=OpBlueprint.Exhibition(OpFrame.Tracked);
            var draft=new OperationDraft(five);
            var four=draft.Dismantle(26,0);
            Valid(four);
            var a=five.Review();
            var b=four.Review();
            Assert.AreEqual(5,a.DriveCount);
            Assert.AreEqual(4,b.DriveCount);
            Assert.AreEqual(a.FuelLimit,b.FuelLimit);
            Assert.Greater(a.FuelRate,b.FuelRate);
            Assert.Greater(a.CapacityKg,b.CapacityKg);
            Assert.Greater(a.PatrolCost,b.PatrolCost);
            Assert.Less(a.RangeUnits,b.RangeUnits);
            var grav=OpBlueprint.Exhibition(OpFrame.Gravity).Review();
            Assert.Greater(a.FuelRate,grav.FuelRate);
            Assert.GreaterOrEqual(a.PatrolCost,grav.PatrolCost);
            Assert.Greater(a.FuelRate,draft.Configure(OpBlueprint.MinArmor,five.BowWeapon).Review().FuelRate);
        }

        [Test]
        public void TrainingFireIsCancelablePhaseBoundAndCannotOverwriteACampaign()
        {
            var design=OpBlueprint.Exhibition(OpFrame.Tracked);
            var run=OperationRun.Training(design);
            Assert.IsFalse(run.TrySave(out _));
            Assert.IsFalse(run.FireDrill(0));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            var target=run.Player.Rooms.First(r=>r.Key=='Q');
            int before=target.Hp;
            Assert.IsTrue(run.FireDrill(target.Id));
            Assert.IsTrue(run.FireDrill(target.Id));
            Assert.AreEqual(-1,run.Battle.ExerciseRoom);
            Assert.IsTrue(run.FireDrill(target.Id));
            var cmd=run.Battle.InitialOrder;
            cmd.Course=0;
            cmd.Scout=ScoutOrder.Keep;
            cmd.Phases=2;
            Assert.IsTrue(run.Issue(run.Battle.Time,cmd));
            var tick=run.Battle.Time;
            Assert.IsFalse(run.FireDrill(0));
            Assert.AreEqual(before,target.Hp);
            Assert.IsTrue(run.Step(tick));
            Assert.IsFalse(run.Step(tick));
            Assert.Less(target.Hp,before);
            Assert.AreEqual(-1,run.Battle.ExerciseRoom);
            Assert.IsTrue(run.Step(run.Battle.Time));
            Assert.IsFalse(run.TrySave(out _));
            var campaign=OperationRun.Front(design);
            Assert.IsTrue(campaign.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && campaign.Arrive());
            Assert.IsFalse(campaign.FireDrill(target.Id));
            Assert.AreEqual(before,campaign.Player.Rooms[target.Id].Hp);
        }

        [Test]
        public void APartialSiloDoesNotConsumeAnUnrelatedRoomWhenMoved()
        {
            var broken=new OpBlueprint(OpFrame.Tracked,new[]{"wwXX","wQXX","wwXX"},48,RangeWeapon.Laser,modern:true);
            Assert.IsTrue(OperationDrawing.Read(OperationDrawing.Write(broken),out var saved));
            var draft=new OperationDraft(saved);
            Assert.IsFalse(saved.Review().Valid);
            Assert.AreSame(saved,draft.Dismantle(0,0));
            Assert.AreSame(saved,draft.Transfer(0,0,2,0,false));
            Assert.AreSame(saved,draft.Transfer(0,0,2,0,true));
            Assert.AreEqual('Q',saved.Rows[1][1]);
        }

        [TestCase(0)]
        [TestCase(8)]
        public void WithdrawalEstimatePaysForActualReversingDistanceAndTheRoad(int outbound)
        {
            var run=OperationRun.Front(OpBlueprint.Exhibition(OpFrame.Tracked));
            var road=run.Survey(OpPlace.Patrol).Cost;
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            var cmd=run.Battle.InitialOrder;
            cmd.Fire=OpFire.Stop;
            cmd.Scout=ScoutOrder.Keep;
            cmd.Course=1;
            if(outbound>0)
            {
                cmd.Phases=outbound;
                Assert.IsTrue(run.Issue(run.Battle.Time,cmd));
                while(run.Battle.Active) Assert.IsTrue(run.Step(run.Battle.Time));
            }
            int before=run.Player.Fuel;
            string state=run.Save();
            int prediction=run.RetreatFuel;
            Assert.Greater(prediction,road);
            Assert.AreEqual(state,run.Save());
            cmd.Withdraw=true;
            cmd.Phases=3;
            Assert.IsTrue(run.Issue(run.Battle.Time,cmd));
            while(run.Battle.Active) Assert.IsTrue(run.Step(run.Battle.Time));
            Assert.AreEqual(OpOutcome.Retreat,run.Result);
            Assert.AreEqual(before-run.Player.Fuel+road,prediction);
        }

        [Test]
        public void ReserveUsesTheShortPavedReturnOnceThePatrolIsGone()
        {
            var run=OperationRun.Front(OpBlueprint.Exhibition(OpFrame.Tracked));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road) && run.Arrive());
            var cmd=run.Battle.InitialOrder;
            cmd.Course=1;
            cmd.Fire=OpFire.Ready;
            for(int turn=0;turn<30 && run.Stage==OpStage.Battle;turn++)
            {
                Assert.IsTrue(run.Issue(run.Battle.Time,cmd));
                while(run.Battle.Active) Assert.IsTrue(run.Step(run.Battle.Time));
                cmd.Scout=ScoutOrder.Keep;
            }
            Assert.IsTrue(run.PatrolGone && run.AcceptReport());
            Assert.IsTrue(run.Depart(OpPlace.Home,ConvoyRoute.Road) && run.Arrive());
            var road=run.Survey(OpPlace.Redoubt,ConvoyRoute.Road);
            var quarry=run.Survey(OpPlace.Redoubt,ConvoyRoute.Quarry);
            Assert.AreEqual(185,road.Distance);
            Assert.Less(road.Cost,quarry.Cost);
            Assert.AreEqual(road.Cost,road.Reserve);
            Assert.AreEqual(road.Cost,quarry.Reserve);
        }

        [Test]
        public void SmallCalibresCanDrawShellsWithoutBroadcastingAnArtilleryReport()
        {
            var h=OpBlueprint.Exhibition(OpFrame.Tracked).Build();
            var aa=h.Posts.Single(p=>p.Spec.Key=='i');
            Assert.IsTrue(aa.UsesShells);
            Assert.AreEqual(OpSignal.Light,aa.Signature);
            Assert.AreEqual(OpSignal.Artillery,h.Posts.Single(p=>p.Spec.Key=='T').Signature);
            Assert.AreEqual(OpSignal.Light,h.Posts.Single(p=>p.Spec.Key=='d').Signature);
            Assert.AreEqual(OpSignal.Energy,Tracked.Build().Bow.Signature);
        }

        [Test]
        public void ChargingPriorityAllocatesTheSamePowerOnceAndSurvivesReplay()
        {
            var draft=new OperationDraft(Tracked);
            draft.Commit(draft.Shield(5,1,2));
            draft.Commit(draft.Dismantle(20,4));
            draft.Commit(draft.Paint(20,4,'j'));
            var runs=new[]{OperationRun.Front(draft.Current),OperationRun.Front(draft.Current)};
            foreach(var run in runs)
                Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,true) && run.Arrive());
            bool competed=false;
            for(int turn=0;turn<12 && !competed;turn++)
            {
                foreach(var run in runs)
                {
                    var order=run.Battle.InitialOrder;
                    order.Fire=OpFire.Area;
                    order.Scout=ScoutOrder.Keep;
                    order.Phases=8;
                    order.Course=1;
                    order.ChargeShieldsFirst=run==runs[1];
                    Assert.IsTrue(run.Issue(run.Battle.Time,order));
                }
                while(runs[0].Battle.Active)
                {
                    foreach(var run in runs)
                    {
                        var token=run.Battle.Time;
                        Assert.IsTrue(run.Step(token));
                        Assert.IsFalse(run.Step(token));
                    }
                    var guns=runs[0].Player;
                    var field=runs[1].Player;
                    if(competed || guns.ShieldCharge==field.ShieldCharge) continue;
                    Assert.Greater(field.ShieldCharge,guns.ShieldCharge);
                    Assert.Greater(guns.Charge,field.Charge);
                    Assert.AreEqual(field.ShieldCharge+field.Charge,guns.ShieldCharge+guns.Charge);
                    competed=true;
                }
            }
            Assert.IsTrue(competed);
            foreach(var run in runs)
            {
                var state=run.Save();
                Assert.IsTrue(OperationRun.TryRestore(state,out var again));
                Assert.AreEqual(state,again.Save());
                Assert.AreEqual(run.Player.Charge,again.Player.Charge);
                Assert.AreEqual(run.Player.ShieldCharge,again.Player.ShieldCharge);
            }
        }
    }
}
