using System.Linq;
using System.Text;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationBlockTests
    {
        private static OpBlueprint Tracked => OpBlueprint.Flagship(OpFrame.Tracked);

        private static OperationDraft Empty()
        {
            var draft=new OperationDraft(Tracked);
            draft.Commit(draft.Blank());
            draft.Commit(draft.FrameRect(0,0,31,4));
            return draft;
        }

        private static void Box(OpBlueprint plan,int x,int y,int width,int height,char key)
        {
            for(int i=x;i<x+width;i++)
            for(int d=y;d<y+height;d++)
            {
                Assert.AreEqual(key,plan.Rows[d][i]);
                Assert.AreEqual((x,y,width,height),plan.Footprint(i,d));
            }
        }

        [Test]
        public void StandardRoomsExactlyMatchFactoryRunsAndDoNotChangeDrawingVersion()
        {
            var old=OpBlueprint.Template(OpFrame.Tracked).Upgrade();
            Box(old,4,0,2,1,'F');
            var draft=new OperationDraft(old);
            draft.Commit(draft.Dismantle(5,0));
            Assert.IsTrue(draft.Current.CanMount(4,0,'F',2,1));
            Assert.IsFalse(draft.Current.CanMount(5,0,'F',2,1));
            var rebuilt=draft.SystemBlock(4,0,'F',2,1);
            Assert.AreEqual(OperationDrawing.Write(old),OperationDrawing.Write(rebuilt));
            Assert.AreEqual(old.TacticalReview().FuelLimit,rebuilt.TacticalReview().FuelLimit);
            foreach(char key in "FGMCORVBPWHQK")
            {
                var fit=Empty();
                int left=0;
                for(int w=1;w<=4;w++)
                {
                    Assert.IsTrue(fit.Commit(fit.SystemBlock(left,0,key,w,1)));
                    left+=w;
                }
                var data=OperationDrawing.Write(fit.Current);
                StringAssert.StartsWith("D3:",data);
                Assert.IsTrue(OperationDrawing.Read(data,out var plan));
                left=0;
                for(int w=1;w<=4;w++)
                {
                    Box(plan,left,0,w,1,key);
                    left+=w;
                }
            }
        }

        [TestCase('F')]
        [TestCase('G')]
        [TestCase('M')]
        [TestCase('W')]
        [TestCase('H')]
        [TestCase('Q')]
        [TestCase('I')]
        [TestCase('E')]
        [TestCase('Z')]
        public void TwoDeckStampHasRealDoorsAndCostsOnBothDecks(char key)
        {
            var draft=new OperationDraft(Tracked);
            var baseline=draft.Current.TacticalReview();
            var invoice=draft.Current.Part(key,2,2);
            var design=draft.SystemBlock(13,0,key,2,2);
            var sheet=design.TacticalReview();
            Assert.IsTrue(sheet.Valid);
            Box(design,13,0,2,2,key);
            Assert.AreEqual(baseline.MassKg-4*Tracked.Part('X').MassKg+invoice.MassKg,sheet.MassKg);
            Assert.AreEqual(baseline.Demand+invoice.Demand,sheet.Demand);
            Assert.AreEqual(baseline.Generation+invoice.Generation,sheet.Generation);
            Assert.AreEqual(baseline.Crew+invoice.Crew,sheet.Crew);
            Assert.AreEqual(baseline.FuelLimit+invoice.Fuel,sheet.FuelLimit);
            Assert.AreEqual(baseline.ShellLimit+invoice.Shells,sheet.ShellLimit);
            Assert.AreEqual(baseline.BeltLimit+invoice.Belts,sheet.BeltLimit);
            if(key=='W') Assert.AreEqual(baseline.KitLimit+4,sheet.KitLimit);

            var hull=design.BuildTactical();
            var rooms=hull.Rooms.Where(r=>r.X+hull.DesignLeft==13 && r.Y<2).OrderBy(r=>r.Y).ToArray();
            Assert.AreEqual(2,rooms.Length);
            Assert.That(rooms.All(r=>r.Width==2 && r.Height==1 && r.Key==key),Is.True);
            Assert.AreEqual(invoice.Berths,rooms.Where(r=>r.Role==OpRole.Quarters).Sum(r=>r.Beds));
            Assert.AreEqual(invoice.Crew,hull.Crew.Teams.Where(t=>rooms.Any(r=>r.Id==t.Home)).Sum(t=>t.Capacity));
            Assert.IsTrue(rooms.All(r=>hull.Neighbors(r.Id).Any(n=>n.Role==OpRole.Shaft && n.Y==r.Y)));
            var floor=hull.Walls.Single(w=>w.A==rooms[0].Id && w.B==rooms[1].Id);
            Assert.IsFalse(floor.Passage);
            Assert.Greater(floor.Hp,0);
            var saved=OperationDrawing.Write(design);
            Assert.IsTrue(OperationDrawing.Read(saved,out var copy));
            Assert.IsTrue(OperationDrawing.Same(design,copy));
            Assert.AreEqual(hull.Rooms.Count,copy.BuildTactical().Rooms.Count);
        }

        [TestCase('I',6)]
        [TestCase('E',4)]
        [TestCase('Z',3)]
        public void AdjacentLegacySpecialistsStayIndependentAndDoubleStationGetsOneTeam(char key,int staff)
        {
            var split=new OperationDraft(Tracked).Stroke(13,0,14,0,key);
            var data=OperationDrawing.Write(split);
            StringAssert.StartsWith("D3:",data);
            Assert.IsTrue(OperationDrawing.Read(data,out var original));
            Box(original,13,0,1,1,key);
            Box(original,14,0,1,1,key);
            var one=new OperationDraft(Tracked).SystemBlock(13,0,key,2,1);
            CollectionAssert.AreEqual(original.Rows,one.Rows);
            Assert.IsFalse(OperationDrawing.Same(original,one));
            Assert.AreEqual(original.TacticalReview().MassKg,one.TacticalReview().MassKg);
            Assert.AreEqual(original.TacticalReview().Crew-staff,one.TacticalReview().Crew);
            StringAssert.StartsWith("D5:",OperationDrawing.Write(one));
            Box(one,13,0,2,1,key);
            Assert.AreEqual(1,one.BuildTactical().Rooms.Count(r=>r.Key==key && r.Y==0));
            Assert.AreEqual(2,original.BuildTactical().Rooms.Count(r=>r.Key==key && r.Y==0));
        }

        [Test]
        public void AtomicMoveCopySwapAndUndoRespectLocalPointerOffsetAndAdjacentAnchors()
        {
            var d=Empty();
            d.Commit(d.SystemStroke(7,3,4,0,'I',2,2));
            d.Commit(d.SystemBlock(8,0,'M',2,2));
            var first=d.Current;
            for(int x=4;x<=6;x+=2)
            for(int y=0;y<=2;y+=2) Box(first,x,y,2,2,'I');
            Assert.AreSame(first,d.Transfer(5,1,6,1,false));
            Assert.AreSame(first,d.Transfer(5,1,9,1,true));
            Assert.IsTrue(d.Commit(d.Transfer(5,1,9,1,false)));
            Box(d.Current,4,0,2,2,'M');
            Box(d.Current,8,0,2,2,'I');
            Assert.IsTrue(d.Commit(d.Transfer(9,1,11,1,true)));
            Assert.IsTrue(d.Commit(d.Transfer(11,1,13,3,false)));
            Box(d.Current,12,2,2,2,'I');
            Box(d.Current,8,0,2,2,'I');
            Assert.IsTrue(d.Commit(d.Dismantle(9,1)));
            Assert.IsTrue(d.Current.Rows.Take(2).All(r=>r.Substring(8,4)=="XXXX"));
            Box(d.Current,6,0,2,2,'I');
            Box(d.Current,12,2,2,2,'I');
            Assert.IsTrue(d.Undo() && d.Redo());
            for(int i=0;i<4;i++) Assert.IsTrue(d.Undo());
            Assert.AreSame(first,d.Current);
        }

        [Test]
        public void AOneDeckSpecialistCanSwapWithAStandardRoomWithoutMovingItsSeams()
        {
            var d=Empty();
            d.Commit(d.SystemBlock(0,0,'I',2,1));
            d.Commit(d.SystemBlock(2,0,'F',2,1));
            d.Commit(d.SystemBlock(4,0,'I',2,1));
            Assert.IsTrue(d.Commit(d.Transfer(3,0,1,0,false)));
            Box(d.Current,0,0,2,1,'F');
            Box(d.Current,2,0,2,1,'I');
            Box(d.Current,4,0,2,1,'I');
            Assert.IsTrue(d.Commit(d.Dismantle(2,0)));
            Assert.IsTrue(d.Commit(d.Dismantle(5,0)));
            StringAssert.StartsWith("D3:",OperationDrawing.Write(d.Current));
        }

        [Test]
        public void NothingIsClippedReplacedOrPartiallyStamped()
        {
            var d=Empty();
            Assert.IsTrue(d.Commit(d.Paint(15,1,'A')));
            var before=d.Current;
            Assert.IsFalse(before.CanMount(14,0,'F',2,2));
            Assert.AreSame(before,d.SystemStroke(10,0,14,0,'F',2,2));
            Assert.AreSame(before,d.SystemBlock(31,2,'E',2,2));
            Assert.AreSame(before,d.SystemBlock(13,4,'G',2,2));
            Assert.AreSame(before,d.SystemBlock(4,-1,'Z',2,1));
            Assert.AreSame(before,d.SystemBlock(2,0,'I',3,1));
            Assert.AreSame(before,d.SystemBlock(2,0,'K',2,2));
            Assert.AreSame(before,d.SystemBlock(2,0,'D',2,1));
            Assert.AreSame(before,d.SystemBlock(2,0,'J',2,1));
            Assert.AreSame(before,d.SystemBlock(2,0,'T',2,1));
            Assert.AreSame(before,d.SystemBlock(2,0,'G',int.MaxValue,2));
            Assert.IsTrue(d.Commit(d.SystemBlock(30,3,'G',2,2)));
            Box(d.Current,30,3,2,2,'G');
        }

        [Test]
        public void D5CoexistsWithPaintAndTurretBearingsAndReturnsToD4WhenUnfitted()
        {
            var d=new OperationDraft(Tracked);
            d.Commit(d.SystemBlock(13,0,'I',2,2));
            d.Commit(d.Bearing(13,4,OpSector.Stern));
            d.Commit(d.Configure(44,RangeWeapon.Plasma));
            d.Commit(d.Current.WithLivery(1,"71-Б"));
            string data=OperationDrawing.Write(d.Current);
            StringAssert.StartsWith("D5:",data);
            Assert.Less(Encoding.UTF8.GetByteCount(data),OperationDrawing.MaxBytes);
            Assert.IsTrue(OperationDrawing.Read(data,out var copy));
            Box(copy,13,0,2,2,'I');
            Assert.AreEqual(OpSector.Stern,copy.BearingAt(12,4));
            Assert.AreEqual("71-Б",copy.Marking);
            Assert.IsTrue(d.Commit(d.Dismantle(14,1)));
            StringAssert.StartsWith("D4:",OperationDrawing.Write(d.Current));
            Assert.AreEqual(OpSector.Stern,d.Current.BearingAt(12,4));
        }

        [Test]
        public void BadAnchorsAreRejectedEvenWithUpdatedChecksum()
        {
            var d=Empty();
            d.Commit(d.SystemBlock(7,1,'I',2,2));
            d.Commit(d.SystemBlock(7,3,'I',2,1));
            string data=OperationDrawing.Write(d.Current);
            var fields=data.Split(':');
            foreach(int index in new[]{0,OpBlueprint.Width+8,2*OpBlueprint.Width+7,2*OpBlueprint.Width-1})
            {
                var saved=fields[9];
                fields[9]=saved.Remove(index,1).Insert(index,"2");
                string body=string.Join(":",fields.Take(10));
                uint check=0;
                foreach(char c in body) check=unchecked(check*31+c);
                Assert.IsFalse(OperationDrawing.Read(body+":"+check.ToString("X8"),out _));
                fields[9]=saved;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FieldSortieRestoresNewPlansAndRefitsWithTheOriginalTeamCount(bool refit)
        {
            var d=new OperationDraft(Tracked);
            var design=d.SystemBlock(13,0,'I',2,2);
            var run=OperationRun.FieldSortie(refit ? Tracked : design);
            if(refit) Assert.IsTrue(run.RefitTactical(design));
            Assert.IsTrue(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive());
            var cmd=run.Battle.InitialOrder;
            cmd.Phases=1;
            cmd.Course=1;
            Assert.IsTrue(run.Issue(run.Battle.Time,cmd));
            Assert.IsTrue(run.Step(run.Battle.Time));
            var save=run.Save();
            Assert.That(save,Does.StartWith("BM5,").And.Contains("D5:"));
            Assert.IsTrue(OperationRun.TryRestore(save,out var copy));
            Assert.AreEqual(save,copy.Save());
            Assert.AreEqual(run.Player.Crew.Teams.Count,copy.Player.Crew.Teams.Count);
            Assert.IsTrue(OperationDrawing.Same(design,copy.Player.Design));
            Box(copy.Player.Design,13,0,2,2,'I');
        }
    }
}
