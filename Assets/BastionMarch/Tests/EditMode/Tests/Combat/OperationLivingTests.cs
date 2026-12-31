using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationLivingTests
    {
        [TestCase(OpFrame.Tracked)]
        [TestCase(OpFrame.Walker)]
        [TestCase(OpFrame.Wheeled)]
        [TestCase(OpFrame.Gravity)]
        [TestCase(OpFrame.Base)]
        public void SleepingSpaceOutweighsServicesInAllStockAndWorkshopHulls(OpFrame frame)
        {
            Check(OperationHull.Front(frame));
            Check(new OperationHull(frame));
            if(frame==OpFrame.Base) return;
            var drawing=OpBlueprint.Template(frame);
            var first=drawing.Build();
            Check(first);
            Assert.That(drawing.Review().Beds,Is.EqualTo(first.Beds));
            var rebuilt=drawing.Build();
            Assert.That(rebuilt.Rooms.Select(r=>r.Habitat),Is.EqualTo(first.Rooms.Select(r=>r.Habitat)));
            Assert.That(rebuilt.Rooms.Select(r=>r.Beds),Is.EqualTo(first.Rooms.Select(r=>r.Beds)));
        }

        private static void Check(OperationHull hull)
        {
            var rooms=hull.Rooms.Where(r=>r.Habitat.HasValue).ToArray();
            int Cells(HabitationKind kind)=>rooms.Where(r=>r.Habitat==kind).Sum(r=>r.Width);
            Assert.That(Cells(HabitationKind.Bunks)*2,Is.GreaterThan(rooms.Sum(r=>r.Width)));
            Assert.That(rooms.Single(r=>r.Habitat==HabitationKind.Galley).Width,Is.GreaterThanOrEqualTo(2));
            Assert.That(rooms.Count(r=>r.Habitat==HabitationKind.Washroom),Is.EqualTo(1));
            Assert.That(rooms.Count(r=>r.Habitat==HabitationKind.Lounge),Is.LessThanOrEqualTo(1));
            Assert.That(rooms.Count(r=>r.Habitat==HabitationKind.Utility),Is.LessThanOrEqualTo(1));
            Assert.That(rooms.Any(r=>r.IsCabin),Is.True);
            Assert.That(hull.Beds,Is.EqualTo(rooms.Sum(r=>r.Beds)));
            foreach(var room in hull.Rooms)
            {
                if(room.Role==OpRole.Quarters) Assert.That(room.Beds,Is.EqualTo(room.Width*32));
                else if(room.IsCabin) Assert.That(room.Beds,Is.EqualTo(room.Width*8));
                else Assert.That(room.Beds,Is.Zero);
                if(room.Role is OpRole.Engine or OpRole.Generator or OpRole.Fuel or OpRole.Magazine or
                    OpRole.Hangar or OpRole.Shaft or OpRole.Turret or OpRole.Gun)
                    Assert.That(room.Habitat,Is.Null);
            }
            foreach(var wall in hull.Walls)
            {
                var a=hull.Rooms[wall.A];
                var b=hull.Rooms[wall.B];
                static bool Hot(OpRoom r)=>r.Role is OpRole.Engine or OpRole.Generator or OpRole.Fuel or OpRole.Magazine;
                if(Hot(a) && b.Role!=OpRole.Quarters) Assert.That(b.Habitat,Is.Null);
                if(Hot(b) && a.Role!=OpRole.Quarters) Assert.That(a.Habitat,Is.Null);
            }
        }

        [TestCase('X')]
        [TestCase('B')]
        public void ACrampedPreexistingDrawingRetainsTheSameWatchPenalty(char replacement)
        {
            var sample=OpBlueprint.Template(OpFrame.Gravity);
            var compact=new OpBlueprint(sample.Frame,sample.Rows.Select(r=>r.Replace('Q',replacement)),
                sample.Armor,sample.BowWeapon);
            var run=OperationRun.Front(compact);
            var h=run.Player;
            Assert.That(h.Beds,Is.EqualTo(16));
            int watch=(h.Crew.Alive+1)/2;
            Assert.That(watch,Is.GreaterThan(h.Beds));
            Assert.That(run.Depart(OpPlace.Patrol,ConvoyRoute.Road,false) && run.Arrive(),Is.True);
            int morale=100-(20*(watch-16)+watch-1)/watch;
            Assert.That(OperationRun.TryRestore(run.Save(),out var copy),Is.True);
            Assert.That(copy.Player.Crew.Teams.All(t=>t.Morale==morale),Is.True);
            Assert.That(copy.Player.Rooms.Select(r=>r.Habitat),Is.EqualTo(h.Rooms.Select(r=>r.Habitat)));
        }
    }
}
