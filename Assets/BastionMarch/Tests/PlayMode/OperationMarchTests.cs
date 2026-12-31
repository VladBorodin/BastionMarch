#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    // Deliberately drive the integrated operation. The convoy scene has its
    // own set of acceptance tests and cannot detect a missing connection here.
    public sealed class OperationMarchTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Part(string name) =>
            View.GetComponentsInChildren<Transform>().Single(t => t.name == name);
        private Transform Hull => Part("Operation hull");
        private Vector3 Centre(Transform hull) =>
            hull.TransformPoint((float)View.Hull.Width * .5f, 0, 0);

        private void March(OpFrame frame)
        {
            Press("frame" + (int)frame);
            Press("front");
            Press("point2");
            Press("depart");
            Assert.That(View.Run.Stage, Is.EqualTo(OpStage.March));
            Assert.That(View.Run.Route.Terrain, Is.EqualTo(ConvoyMobility.Limit(View.Hull.Chassis)));
        }

        private int[] Roster(string prefix) =>
            View.GetComponentsInChildren<SpriteRenderer>()
                .Where(r => r.enabled && r.name.StartsWith(prefix, System.StringComparison.Ordinal))
                .Select(r => int.Parse(r.name.Substring(prefix.Length))).OrderBy(x => x).ToArray();

        [UnityTest]
        public IEnumerator MarchWatchPartitionsNamedCrewAndDoesNotAdvanceTheBattle()
        {
            March(OpFrame.Tracked);
            int fuel = View.Hull.Fuel;
            Press("drive2");
            var living = Part("Operation habitation");
            var beds = living.GetComponentsInChildren<SpriteRenderer>()
                .Where(r => r.name == "Living Bunks").Select(r => r.transform.localPosition).ToArray();
            Assert.That(beds.Length, Is.Positive);
            foreach (var b in beds)
                Assert.That(View.Hull.RoomAt(new OpPoint(b.x, b.y)).Role, Is.EqualTo(OpRole.Quarters));
            foreach (var service in new[] { "Galley", "Washroom", "Lounge", "Utility" })
                Assert.That(living.GetComponentsInChildren<SpriteRenderer>().Any(r => r.name == "Living " + service),
                    Is.True, service);

            var resting = Roster("Resting ");
            Assert.That(resting.Length, Is.EqualTo(View.Hull.Crew.Alive / 2));
            Press("drive1");
            var watch = Roster("Crew ");
            Assert.That(watch.Concat(resting), Is.EquivalentTo(View.Hull.Crew.People.Select(m => m.Id)));
            Press("drive0");
            Press("drive2");
            Assert.That(Part("Operation habitation"), Is.SameAs(living));
            Assert.That(Roster("Resting "), Is.EqualTo(resting));
            Press("watch");
            Assert.That(Roster("Resting "), Is.EqualTo(watch));
            View.AdvancePlayback(60.01);
            Assert.That(Roster("Resting "), Is.EqualTo(resting));
            Assert.That(View.Hull.Fuel, Is.EqualTo(fuel));
            Assert.That(View.Hull.Tick, Is.Zero);

            Press("arrive");
            Press("frontView2");
            Assert.That(Roster("Resting "), Is.Empty);
            Press("frontView1");
            Assert.That(Roster("Crew ").Length, Is.EqualTo(View.Hull.Crew.Alive));
            yield return null;
        }

        [UnityTest]
        public IEnumerator WheelZoomAndPanRespectThePointerAcrossLayerChanges()
        {
            March(OpFrame.Wheeled);
            yield return null;
            Press("travelPause");
            Press("drive1");
            var room = View.Hull.Find(OpRole.Command);
            var centre = room.Center;
            Vector2 Point() => View.ViewCamera.WorldToScreenPoint(Hull.TransformPoint((float)centre.X, (float)centre.Y, 0));
            Vector2 before = Point();
            View.PointAt(before);
            Assert.That(View.Inspected, Is.EqualTo(room.Id));
            View.Navigate(before, 3, Vector2.zero);
            Assert.That(View.Magnification, Is.GreaterThan(1.5f));
            Assert.That(Vector2.Distance(Point(), before), Is.LessThan(.25f));
            var delta = new Vector2(32, -14);
            View.Navigate(before, 0, delta);
            Assert.That(Vector2.Distance(Point(), before + delta), Is.LessThan(.25f));
            Press("drive2");
            Assert.That(View.Domestic, Is.True);
            Assert.That(Vector2.Distance(Point(), before + delta), Is.LessThan(.25f));
            Press("drivehome");
            Assert.That(View.Magnification, Is.EqualTo(1));
            Assert.That(Vector2.Distance(Point(), before), Is.LessThan(.25f));
        }

        [UnityTest]
        public IEnumerator EachTrackFollowsItsOwnPatchAndStraightRoadHasNoPitch()
        {
            March(OpFrame.Tracked);
            var model = Hull;
            var rollers = model.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("March wheel ")).ToArray();
            Assert.That(rollers.Length, Is.GreaterThan(16));
            var road = new FirstMarchRoad(View.Hull.Chassis, View.Run.Route.Terrain);
            float max = 0, min = float.MaxValue;
            foreach (var wheel in rollers)
            {
                // In track coordinates the pin centre is one pitch radius
                // plus one shoe thickness above the contact surface.
                var contact = wheel.parent.TransformPoint(wheel.localPosition + Vector3.down * .83f);
                Assert.That(contact.y, Is.EqualTo((float)road.Ground((decimal)contact.x)).Within(.002f));
                max = Mathf.Max(max, contact.y);
                min = Mathf.Min(min, contact.y);
            }
            Assert.That(max - min, Is.GreaterThan(.16f));
            float pace = .45f * (float)ConvoyMobility.Speed(View.Hull.Chassis, View.Run.Route.Terrain);
            View.AdvancePlayback((148 - 68) / pace);
            Assert.That(Mathf.DeltaAngle(0, model.eulerAngles.z), Is.GreaterThan(1.4f));
            View.AdvancePlayback((478 - 148) / pace);
            for (int i = 0; i < 6; i++)
            {
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(0, model.eulerAngles.z)), Is.LessThan(.004f));
                Assert.That(Centre(model).y, Is.EqualTo(2).Within(.002f));
                View.AdvancePlayback(1);
            }
            // Cross the seam in the actual road mesh. Both industrial
            // horizons must keep moving left, slower than the foreground.
            var works = Part("The old conveyors");
            var skyline = Part("Overcast");
            float Offset(Transform part) => View.ViewCamera.transform.position.x - part.position.x;
            View.AdvancePlayback(575.8 / pace - View.Transit);
            Assert.That(Centre(model).x, Is.GreaterThan(643));
            float near = Offset(works), far = Offset(skyline);
            View.AdvancePlayback(.4 / pace);
            Assert.That(Centre(model).x, Is.LessThan(69));
            float drift = Offset(works) - near;
            Assert.That(drift, Is.InRange(.001f, .4f));
            Assert.That(Offset(skyline) - far, Is.InRange(.0001f, drift));
            yield return null;
        }

        [UnityTest]
        public IEnumerator WheelsRollForwardAndLowerOnlyAfterBraking()
        {
            March(OpFrame.Wheeled);
            var axle = Part("Convoy axle 0");
            var body = Hull;
            float angle = axle.eulerAngles.z;
            View.AdvancePlayback(.03);
            Assert.That(Mathf.DeltaAngle(angle, axle.eulerAngles.z), Is.LessThan(-2));
            View.AdvancePlayback(95);
            var moving = Centre(body);
            Press("park");
            View.AdvancePlayback(1.01);
            var stopped = Centre(body);
            Assert.That(stopped.x, Is.GreaterThan(moving.x));
            View.AdvancePlayback(1.3);
            var parked = Centre(body);
            Assert.That(parked.x, Is.EqualTo(stopped.x).Within(.001f));
            Assert.That(parked.y, Is.LessThan(stopped.y - .15f));
            Press("park");
            View.AdvancePlayback(.6);
            Assert.That(Centre(body).x, Is.EqualTo(stopped.x).Within(.001f));
            Assert.That(Centre(body).y, Is.GreaterThan(parked.y + .15f));
            View.AdvancePlayback(1.1);
            Assert.That(Centre(body).x, Is.GreaterThan(stopped.x));
            yield return null;
        }

        [UnityTest]
        public IEnumerator WalkingStanceAnchorsFeetWhileFreeLegsSwing()
        {
            March(OpFrame.Walker);
            var feet = Hull.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Convoy foot ")).ToArray();
            Assert.That(feet.Length, Is.GreaterThan(6));
            var previous = feet.Select(t => t.position).ToArray();
            View.AdvancePlayback(.12);
            var motion = feet.Select((t, i) => Mathf.Abs(t.position.x - previous[i].x)).ToArray();
            Assert.That(motion.Count(x => x < .002f), Is.GreaterThanOrEqualTo(feet.Length / 3));
            Assert.That(motion.Max(), Is.GreaterThan(.01f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReinforcedFieldKeepsTheVehicleMovingOverTheRift()
        {
            March(OpFrame.Gravity);
            float pace = .45f * (float)ConvoyMobility.Speed(View.Hull.Chassis, View.Run.Route.Terrain);
            View.AdvancePlayback((203 - 68) / pace);
            Assert.That(Part("Convoy boost 0"), Is.Not.Null);
            var initial = Centre(Hull);
            Press("park");
            View.AdvancePlayback(4);
            Assert.That(Centre(Hull).x, Is.EqualTo(initial.x + pace * 4).Within(.02f));
            Assert.That(Centre(Hull).y, Is.GreaterThan(1));
            Assert.That(View.Hull.Tick, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SmokeStaysOnTheFieldWhenTheVehicleMovesAndTheObserverChanges()
        {
            Press("front");
            Press("ai");
            Press("depart");
            Press("arrive");
            Press("deploy");
            Press("recce");
            Press("searchArea");
            Press("vehicle");
            Press("execute");
            View.AdvancePlayback(BastionOperation.PhaseSeconds * .72);
            var screen = Part("Smoke screen");
            Assert.That(screen.GetComponentsInChildren<SpriteRenderer>().Any(r => r.enabled), Is.True);
            var start = screen.position;
            var vehicle = Centre(Hull);
            View.AdvancePlayback(BastionOperation.PhaseSeconds);
            Assert.That(Centre(Hull).x, Is.GreaterThan(vehicle.x + 1));
            Assert.That(Vector3.Distance(screen.position, start), Is.LessThan(.002f));
            var remaining = View.Run.Battle.Intel.SmokeLeft;
            Press("frontViewfx");
            Assert.That(screen.gameObject.activeInHierarchy, Is.False);
            Assert.That(View.Run.Battle.Intel.SmokeLeft, Is.EqualTo(remaining));
            Press("frontViewfx");
            Assert.That(screen.gameObject.activeInHierarchy, Is.True);
            Press("recce");
            Assert.That(View.OnPatrol, Is.True);
            var scout = Part("Long gun scout");
            float left = View.ViewCamera.WorldToViewportPoint(scout.position).x;
            View.AdvancePlayback(BastionOperation.PhaseSeconds);
            Assert.That(View.ViewCamera.WorldToViewportPoint(scout.position).x, Is.EqualTo(left).Within(.0001f));
            Assert.That(scout.position.x - screen.position.x, Is.GreaterThan(40));
            Assert.That(View.GetComponentsInChildren<Transform>().Any(t => t.name == "Long gun enemy scout"),
                Is.False);
            Press("vehicle");
            Assert.That(View.OnPatrol, Is.False);
            Assert.That(Vector3.Distance(screen.position, start), Is.LessThan(.002f));

            // The scout travels through several 576 m landscape repeats.
            // Cover, bridge and scout must still use the same metre origin.
            Press("recce");
            View.AdvancePlayback(8 * BastionOperation.PhaseSeconds);
            Assert.That(screen.gameObject.activeInHierarchy, Is.False);
            for (int i = 0; i < 4 && View.Planning; i++)
            {
                Press("execute");
                View.AdvancePlayback(8 * BastionOperation.PhaseSeconds);
                if (View.Run.Battle.Intel.PatrolX >= OpField.GapWest - RangeIntel.PatrolSpeed) break;
            }
            Assert.That(View.Planning && View.OnPatrol, Is.True);
            Assert.That(View.ViewCamera.WorldToViewportPoint(scout.position).x, Is.EqualTo(left).Within(.0001f));
            float origin = scout.position.x - (float)View.Run.Battle.Intel.PatrolX.Value;
            Assert.That(Part("Quarry crossing").position.x, Is.EqualTo(origin + OpField.GapWest).Within(.002f));
            var parapets = View.GetComponentsInChildren<Transform>().Where(t => t.name == "Firing parapet")
                .OrderBy(t => t.position.x).ToArray();
            Assert.That(parapets.Length, Is.EqualTo(OpField.Cover.Count));
            for (int i = 0; i < parapets.Length; i++)
                Assert.That(parapets[i].position.x, Is.EqualTo(origin + OpField.Cover[i].Left).Within(.002));
            Press("vehicle");
            Assert.That(scout.gameObject.activeInHierarchy, Is.False);
            Assert.That(parapets[0].gameObject.activeInHierarchy, Is.False);
            yield return null;
        }
    }
}
#endif
