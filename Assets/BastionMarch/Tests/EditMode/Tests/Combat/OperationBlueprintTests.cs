using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationBlueprintTests
    {
        private static OpBlueprint Edit(OpBlueprint source,int x,int y,string replacement)
        {
            var rows=source.Rows.ToArray();
            rows[y]=rows[y].Remove(x,replacement.Length).Insert(x,replacement);
            return new OpBlueprint(source.Frame,rows,source.Armor,source.BowWeapon);
        }

        private static void Reject(OpBlueprint plan,string code)
        {
            var result=plan.Review();
            Assert.That(result.Valid,Is.False);
            Assert.That(result.Issues.Any(i=>i.Code==code && i.Severity==2),Is.True,code);
            Assert.Throws<InvalidOperationException>(()=>plan.Build());
        }

        [TestCase(OpFrame.Tracked,5,4,5)]
        [TestCase(OpFrame.Walker,4,3,4)]
        [TestCase(OpFrame.Wheeled,4,3,3)]
        [TestCase(OpFrame.Gravity,4,3,3)]
        public void TemplateUsesTheSamePassagesAndLimitsAsTheDeployedHull(
            OpFrame frame,int decks,int drives,int posts)
        {
            var plan=OpBlueprint.Template(frame);
            var view=plan.Review();
            Assert.That(view.Valid,Is.True);
            Assert.That(view.DeckLimit,Is.EqualTo(decks));
            Assert.That(view.DriveCount,Is.EqualTo(drives));
            var h=plan.Build();
            Assert.That(h.Design,Is.SameAs(plan));
            Assert.That(h.CanLeave,Is.True);
            Assert.That(h.Crew.Alive,Is.EqualTo(view.Crew));
            Assert.That(h.Crew.Teams.Select(t=>t.Number).Distinct().Count(),Is.EqualTo(h.Crew.Teams.Count));
            Assert.That(h.Beds,Is.EqualTo(view.Beds));
            Assert.That(h.Posts.Count,Is.EqualTo(posts));
            Assert.That(h.AvailablePower,Is.EqualTo(view.Generation));
            Assert.That(h.Demand,Is.EqualTo(view.Demand));
            Assert.That(h.CapacityKg,Is.EqualTo(view.CapacityKg));
            Assert.That(h.MassKg,Is.EqualTo(view.MassKg));
            Assert.That(h.Fuel,Is.EqualTo(view.FuelLimit));
            Assert.That(h.FuelRate,Is.EqualTo(view.FuelRate));
            Assert.That(h.FeedRoute(h.Roof).Available,Is.True);
            Assert.That(h.Rooms.Sum(r=>h.ShellsAt(r.Id)),Is.EqualTo(view.ShellLimit));
            Assert.That(h.Rooms.Sum(r=>h.KitsAt(r.Id)),Is.EqualTo(view.KitLimit));
            Assert.That(h.Rooms.Sum(r=>h.BeltsAt(r.Id)),Is.EqualTo(view.BeltLimit));
            Assert.That(h.Rooms.Sum(r=>h.FuelAt(r.Id)),Is.EqualTo(view.FuelLimit));

            var shaft=h.Find(OpRole.Shaft);
            Assert.That(h.Crew.Teams.Count(t=>t.Role==OpRole.Shaft),Is.EqualTo(1));
            Assert.That(h.Rooms.Count(r=>r.X==shaft.X && r.Role==OpRole.Shaft),Is.EqualTo(decks));
            var reached=new HashSet<int>();
            var queue=new Queue<int>();
            queue.Enqueue(shaft.Id);
            while(queue.Count>0)
            {
                int id=queue.Dequeue();
                if(reached.Add(id)) foreach(var next in h.Neighbors(id)) queue.Enqueue(next.Id);
            }
            Assert.That(reached.Count,Is.EqualTo(h.Rooms.Count));
            foreach(var wall in h.Walls)
            {
                var a=h.Rooms[wall.A];
                var b=h.Rooms[wall.B];
                if(a.Y==b.Y) Assert.That(wall.Passage,Is.True);
                else if(wall.Passage)
                {
                    Assert.That(a.Key,Is.EqualTo('S'));
                    Assert.That(b.Key,Is.EqualTo('S'));
                    Assert.That(wall.MaxHp,Is.Zero);
                }
            }
        }

        [Test]
        public void ANewOutlineCanBeDrawnOffCentreWithoutChangingItsWeightOrWeaponCoordinates()
        {
            // Different shoulders at the second step. No dependency on a prefab or template ID.
            var rows=new[]{"KFFDXGGSXDMMXDNN",".BOOHRVSCWPPQXX","....UAXSTTXU"};
            var d=new OpBlueprint(OpFrame.Tracked,rows,50,RangeWeapon.Plasma);
            var moved=new OpBlueprint(d.Frame,rows.Select(r=>"....."+r),50,d.BowWeapon);
            rows[0]="";
            var a=d.Build();
            var b=moved.Build();
            Assert.That(a.DesignLeft,Is.Zero);
            Assert.That(b.DesignLeft,Is.EqualTo(5));
            Assert.That(b.MassKg,Is.EqualTo(a.MassKg));
            Assert.That(b.TurretPivot,Is.EqualTo(a.TurretPivot));
            Assert.That(b.Bow.Options,Is.EqualTo(new[]{RangeWeapon.Plasma}));
            Assert.That(b.GunPivot,Is.EqualTo(a.GunPivot));
            Assert.That(b.Posts.Count,Is.EqualTo(4));
            foreach(var p in b.Panels)
            {
                Assert.That((p.End-p.Start).Length,Is.GreaterThan(.01));
                Assert.That(b.Panels.Count(q=>(q.Start-p.End).Length<.001),Is.EqualTo(1));
            }
            Assert.That(b.Panels.Any(p=>p.Start.X==12 && p.End.X==3),Is.True);
            var heavier=new OpBlueprint(d.Frame,d.Rows,75,d.BowWeapon).Build();
            Assert.That(heavier.MassKg-a.MassKg,Is.EqualTo(heavier.ArmorKg-a.ArmorKg));
            Assert.That(heavier.MassKg,Is.GreaterThan(a.MassKg));
            Assert.That(heavier.Panels.Any(p=>p.Normal.X>.1 && p.Thickness==91),Is.True);
        }

        [Test]
        public void MalformedInputAndIncompleteDraftsNeverProducePartlyFittedVehicles()
        {
            Reject(new OpBlueprint(OpFrame.Tracked,Array.Empty<string>(),60,RangeWeapon.Laser),"empty");
            Reject(new OpBlueprint(OpFrame.Tracked,null,60,RangeWeapon.Laser),"invalid");
            var d=OpBlueprint.Template(OpFrame.Tracked);
            Reject(new OpBlueprint(OpFrame.Base,d.Rows,d.Armor,d.BowWeapon),"invalid");
            Reject(new OpBlueprint(d.Frame,d.Rows,int.MaxValue,d.BowWeapon),"armor");
            Reject(new OpBlueprint(d.Frame,d.Rows,d.Armor,RangeWeapon.Standard),"invalid");
            Reject(new OpBlueprint(d.Frame,d.Rows.Concat(new[]{"."}),64,d.BowWeapon),"invalid");
            Reject(new OpBlueprint(d.Frame,d.Rows.Select(r=>r+"."),64,d.BowWeapon),"invalid");
            Reject(Edit(d,0,1,"!"),"invalid");
            var partial=Edit(d,5,1,".");
            Assert.That(partial.Review().MassKg,Is.GreaterThan(0));
            Assert.That(partial.Review().Decks,Is.EqualTo(5));
        }

        [Test]
        public void GapsFloatingDecksAndOffsetHalfShaftsBlockDeploymentAtTheDrawingCoordinates()
        {
            var d=OpBlueprint.Template(OpFrame.Tracked);
            var split=Edit(d,14,1,"SX");
            Reject(split,"shaft");
            Reject(split,"access");
            Assert.That(split.Review().Issues.Any(i=>i.Code=="shaft" && i.Y==1 && i.X==14),Is.True);
            Reject(Edit(d,7,1,"."),"gap");
            Reject(Edit(d,4,2,"XXX"),"support");
            Reject(Edit(d,15,5,"S"),"decks");
            Reject(Edit(d,7,1,"D"),"drive");
            var walker=OpBlueprint.Template(OpFrame.Walker);
            Reject(Edit(walker,9,0,"X"),"drive");
        }

        [Test]
        public void MountFootprintsFollowTheRoofAndSelectTheActualPrimaryStation()
        {
            var d=OpBlueprint.Template(OpFrame.Tracked);
            Reject(Edit(d,5,1,"K"),"garage");
            Reject(Edit(d,5,1,"A"),"roof");
            Reject(Edit(d,11,4,"UAUXSTTYYU"),"mounts");
            Reject(Edit(d,11,4,"TAAXSXXYYU"),"clearance");
            Reject(Edit(d,26,0,"NX"),"bow");
            var h=Edit(d,11,4,"YYAXSXTTXU").Build();
            Assert.That(h.Rooms[h.Roof.RoomId].Key,Is.EqualTo('T'));
            Assert.That(h.Rooms[h.Bow.RoomId].Key,Is.EqualTo('N'));
            Assert.That(h.Rooms[h.Posts.Last().RoomId].Key,Is.EqualTo('Y'));
            Assert.That(h.TurretPivot.X,Is.EqualTo(h.Find(OpRole.Turret).Center.X));
        }

        [Test]
        public void FittingAdditionalEnginesTradesRangeForCapacityAndNeedsTwoSidedSupport()
        {
            var d=OpBlueprint.Template(OpFrame.Tracked);
            var more=Edit(d,10,0,"D").Review();
            Assert.That(more.Valid,Is.True);
            Assert.That(more.CapacityKg,Is.EqualTo(d.Review().CapacityKg+120000));
            Assert.That(more.FuelRate,Is.GreaterThan(d.Review().FuelRate));
            Assert.That(more.RangeUnits,Is.LessThan(d.Review().RangeUnits));
            var lighter=Edit(d,6,0,"X");
            Reject(lighter,"mass");
            Reject(Edit(Edit(d,19,0,"X"),25,0,"X"),"balance");
            Reject(Edit(d,8,0,"X"),"power");
            Reject(Edit(d,8,0,"XX"),"missing");
        }

        [Test]
        public void SharedCabinsAreOptionalDeterministicAndNeverCoverTheMagazine()
        {
            var d=OpBlueprint.Template(OpFrame.Gravity);
            var plan=new OpBlueprint(d.Frame,d.Rows.Select(r=>r.Replace('Q','X')),d.Armor,d.BowWeapon);
            var h=plan.Build();
            Assert.That(h.Beds,Is.GreaterThan(0));
            Assert.That(h.Beds,Is.LessThan(d.Review().Beds));
            Assert.That(plan.Review().Issues.Any(i=>i.Code=="berths" && i.Severity==0),Is.True);
            Assert.That(h.Rooms.Select(r=>r.Habitat),Is.EqualTo(plan.Build().Rooms.Select(r=>r.Habitat)));
            Assert.That(h.Find(OpRole.Magazine).Habitat,Is.Null);
            Assert.That(h.Find(OpRole.Engine).Habitat,Is.Null);
            Assert.That(d.Build().Find(OpRole.Quarters).Habitat,Is.EqualTo(HabitationKind.Bunks));
            var tracked=OpBlueprint.Template(OpFrame.Tracked);
            Reject(Edit(tracked,23,1,"Q"),"housing");
            var warning=Edit(tracked,5,1,"M").Review();
            Assert.That(warning.Valid,Is.True);
            Assert.That(warning.Issues.Any(i=>i.Code=="danger" && i.Severity==1),Is.True);
        }

        [Test]
        public void DedicatedSquadsHaveRealStationsAndDeploymentsShareNoLiveState()
        {
            var d=Edit(OpBlueprint.Template(OpFrame.Tracked),5,1,"LEIZ");
            var a=d.Build();
            var b=d.Build();
            foreach(char key in "LEIZ")
            {
                var r=a.Rooms.Single(room=>room.Key==key);
                var crew=a.Crew.Teams.Single(t=>t.Home==r.Id);
                Assert.That(crew.Capacity,Is.EqualTo(OpBlueprint.Part(key,d.Frame).Crew));
                Assert.That(crew.Ready,Is.GreaterThanOrEqualTo(2));
            }
            var room=a.Find(OpRole.Generator);
            a.Damage(room,room.MaxHp,5);
            Assert.That(b.Rooms[room.Id].Active,Is.True);
            Assert.That(d.Review().Generation,Is.EqualTo(b.AvailablePower));
            Assert.That(b.Crew.Alive,Is.EqualTo(d.Review().Crew));
            Assert.That(b.Tick,Is.Zero);
            Assert.That(b.Scars,Is.Empty);
        }
    }
}
