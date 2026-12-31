using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationCustomizationTests
    {
        private static OpBlueprint Hull => OpBlueprint.Template(OpFrame.Tracked);

        [Test]
        public void PlainDrawingsKeepTheirIdentityAndCoatedDrawingsCheckTheWholeLabel()
        {
            var plan=Hull;
            string first=OperationDrawing.Write(plan);
            Assert.That(first,Does.StartWith("D1:"));
            Assert.That(OperationDrawing.Read(first,out var copy),Is.True);
            Assert.That(OperationDrawing.Write(copy),Is.EqualTo(first));
            var text=plan.WithLivery(0,"  стальной Ёж  ");
            Assert.That(text.Marking,Is.EqualTo("СТАЛЬНОЙ ЁЖ"));
            string data=OperationDrawing.Write(text);
            Assert.That(data,Does.StartWith("D2:"));
            Assert.That(OperationDrawing.Read(data,out var painted),Is.True);
            Assert.That(OperationDrawing.Same(painted,text),Is.True);
            Assert.That(OperationDrawing.Read(data.Replace("ЁЖ","ЁЗ"),out _),Is.False);
            Assert.That(OperationDrawing.Read(data.Replace("ЁЖ","\nЖ"),out _),Is.False);
            Assert.That(OperationDrawing.Read(data.Replace(":0:СТ",":6:СТ"),out _),Is.False);
            Assert.That(OperationDrawing.Write(text.WithLivery(0,"")),Is.EqualTo(first));
            Assert.Throws<ArgumentException>(()=>plan.WithLivery(1,"1234567890123"));
            Assert.Throws<ArgumentException>(()=>plan.WithLivery(1,"<size=5>"));
            Assert.Throws<ArgumentOutOfRangeException>(()=>plan.WithLivery(-1,""));
            Assert.Throws<ArgumentOutOfRangeException>(()=>plan.WithLivery(OpBlueprint.Finishes,""));
        }

        [Test]
        public void ChangingFinishAndNameIsUndoableAndDoesNotChangeTheCrewOrPhysics()
        {
            var draft=new OperationDraft(Hull);
            var plain=draft.Current.Build();
            var name=draft.Current.WithLivery(5,"ЯНТАРЬ-07");
            Assert.That(draft.Commit(name),Is.True);
            Assert.That(draft.Undo() && draft.Current.Paint==0 && draft.Current.Marking=="",Is.True);
            Assert.That(draft.Redo(),Is.True);
            foreach(var next in new[]{draft.Paint(14,1,'L'),draft.Transfer(14,1,13,1,false),
                draft.Configure(32,RangeWeapon.MachineGun),draft.Blank()})
            {
                Assert.That(next.Paint,Is.EqualTo(5));
                Assert.That(next.Marking,Is.EqualTo("ЯНТАРЬ-07"));
            }
            var h=draft.Current.Build();
            Assert.That(h.MassKg,Is.EqualTo(plain.MassKg));
            Assert.That(h.Beds,Is.EqualTo(plain.Beds));
            Assert.That(h.Crew.People.Count,Is.EqualTo(plain.Crew.People.Count));
            Assert.That(h.Rooms.Select(r=>r.Habitat),Is.EqualTo(plain.Rooms.Select(r=>r.Habitat)));
            Assert.That(h.FuelRate,Is.EqualTo(plain.FuelRate));
        }

        [TestCase(OpFire.Stop,false)]
        [TestCase(OpFire.Hold,true)]
        [TestCase(OpFire.Ready,true)]
        public void PortableGunUsesItsOwnBeltAndAVisibleTarget(OpFire permission,bool fires)
        {
            var rows=Hull.Rows.ToArray();
            rows[4]=rows[4].Replace("UAAXSTTYYU","AATTSXXXXX");
            var plan=new OpBlueprint(OpFrame.Tracked,rows,Hull.Armor,Hull.BowWeapon);
            var run=OperationRun.Front(plan);
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,true) && run.Arrive(),Is.True);
            Assert.That(run.LiftOrder(0,OpFreight.Tripod),Is.True);
            var h=run.Player;
            int stock=h.Belts;
            bool seen=false;
            var order=run.Battle.InitialOrder;
            order.Fire=permission;
            // Keep driving beyond the staging line into the patrol's sector.
            order.Course=1;
            order.Scout=ScoutOrder.Keep;
            foreach(var post in h.Posts)
            {
                var q=order.GetPost(post.Id);
                q.Mode=OpMode.Hold;
                order.SetPost(post.Id,q);
            }
            int previous=-10;
            for(int i=0;i<14 && run.Stage==OpStage.Battle && !run.Battle.Stopped;i++)
            {
                var b=run.Battle;
                Assert.That(run.Issue(b.Time,order),Is.True);
                while(b.Active)
                {
                    bool contact=b.Intel.EnemyPatrolX.HasValue;
                    seen|=contact;
                    int fired=h.Tripod?.Fired ?? 0;
                    Assert.That(run.Step(b.Time),Is.True);
                    if((h.Tripod?.Fired ?? 0)>fired)
                    {
                        Assert.That(contact,Is.True);
                        Assert.That(h.Tick-previous,Is.GreaterThanOrEqualTo(2));
                        previous=h.Tick;
                    }
                }
                if((h.Tripod?.Fired ?? 0)>=2) break;
            }
            Assert.That(seen,Is.True);
            Assert.That(h.Tripod.Fired>0,Is.EqualTo(fires));
            Assert.That(h.Events.Any(e=>e.Code=="op.liftBurst"),Is.EqualTo(fires));
            Assert.That(h.Tripod.Loaded+h.Belts+h.Tripod.Fired*RangeArmament.Burst,Is.EqualTo(stock));
            Assert.That(h.Posts.All(p=>p.Fired==0),Is.True);
        }

        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        public void RepaintAndRecommissionSurviveRestoringCampaign(OpFrame frame)
        {
            var run=OperationRun.Front(OpBlueprint.Template(frame).WithLivery(1,"БАСТИОН-0012"));
            for(int i=0;i<OpBlueprint.Finishes;i++)
            {
                string mark=i==0 ? "" : "МАРШ "+i;
                var next=run.Player.Design.WithLivery(i,mark);
                Assert.That(run.Refit(next),Is.True);
                string save=run.Save();
                Assert.That(OperationRun.TryRestore(save,out var copy),Is.True);
                Assert.That(copy.Save(),Is.EqualTo(save));
                Assert.That(copy.Player.Design.Paint,Is.EqualTo(i));
                Assert.That(copy.Player.Design.Marking,Is.EqualTo(mark));
                Assert.That(copy.Player.Lifts.Count,Is.Positive);
            }
        }
    }
}
