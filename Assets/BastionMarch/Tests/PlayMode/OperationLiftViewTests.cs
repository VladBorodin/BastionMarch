#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationLiftViewTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Hull => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
        private Transform Hoist => Hull.Find("Freight shaft");
        private Transform Doors => Hoist.Find("Freight corridor");
        private Transform Shaft => Hoist.Find("Freight cutaway");
        private Transform Car => Hoist.Find("Freight car");

        private void AssertSection(bool open)
        {
            Assert.That(View.ShaftCutaway, Is.EqualTo(open));
            Assert.That(Doors.gameObject.activeInHierarchy, Is.EqualTo(!open));
            Assert.That(Shaft.gameObject.activeInHierarchy, Is.EqualTo(open));
            Assert.That(Car.Find("Freight cage").gameObject.activeInHierarchy, Is.EqualTo(open));
        }

        [UnityTest]
        public IEnumerator YardShowsOneCarAndRealDeckLevelsAcrossBothCutaways()
        {
            View.UseTestSlot();
            var path = Evidence("LiftInspection");
            float previous = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("shipyard");
                Press("inspectHull");
                Press("sample1");
                AssertSection(false);
                var hull = View.Hull;
                var lift = hull.Lifts.Single();
                var doors = Doors.Find("Landing gates and fire doors").GetComponent<MeshFilter>().sharedMesh;
                var floors = Doors.Find("Corridor floors").GetComponent<MeshFilter>().sharedMesh.vertices;
                foreach (int id in lift.Stops)
                {
                    float y = (float)hull.Rooms[id].Min.Y;
                    Assert.That(floors.Any(v => v.y > y && v.y < y + .14f && v.x < -1.4f), Is.True);
                    Assert.That(floors.Any(v => v.y > y && v.y < y + .14f && v.x > 1.4f), Is.True);
                    foreach (float x in new[] { -1.1f, 0, 1.1f })
                        Assert.That(doors.vertices.Any(v => v.y > y + .2f && v.y < y + 1.7f &&
                            Mathf.Abs(v.x - x) < .1f), Is.True, "Missing gate or fire door");
                }
                yield return ShowcaseRecording.Frame(View.ViewCamera, path, "01-yard", 1600, 900);
                yield return Detail(path, "02-corridor", 2, 2.45f);
                Press("liftTest");
                AssertSection(true);
                var car = Car;
                var lids = Hoist.GetComponentsInChildren<Transform>().Where(t => t.name == "Roof hatch").ToArray();
                Assert.That(lids.Length, Is.EqualTo(2));
                View.AdvancePlayback(2);
                float yCar = car.localPosition.y;
                float top = (float)hull.Height - 2;
                Assert.That(yCar, Is.InRange(.1f, top * .48f));
                Assert.That(Shaft.Find("Balance weight").localPosition.y, Is.EqualTo(top - yCar).Within(.001f));
                Assert.That(Shaft.Find("Escape ladders").GetComponent<MeshFilter>().sharedMesh.bounds.size.y,
                    Is.GreaterThan(top + 1.6f));
                yield return Detail(path, "03-shaft", top * .5f + 1, top * .5f + 1.32f);
                Press("yardLiftView");
                AssertSection(false);
                Press("sample2");
                AssertSection(false);
                Assert.That(Car, Is.SameAs(car));
                Assert.That(Car.localPosition.y, Is.EqualTo(yCar));
                Assert.That(Doors.Find("Landing gates and fire doors").GetComponent<MeshFilter>().sharedMesh,
                    Is.SameAs(doors));
                View.AdvancePlayback(3);
                Assert.That(Car.localPosition.y, Is.EqualTo(top).Within(.001f));
                Assert.That(Doors.Find("Car position").localPosition.y, Is.EqualTo(top));
                Assert.That(lids.All(t => Mathf.Abs(t.localPosition.x) > 1), Is.True);
                yield return Detail(path, "04-living", top, 2.68f);
                Press("yardLiftView");
                AssertSection(true);
                Assert.That(View.Domestic, Is.True);
                Assert.That(Car.localPosition.y, Is.EqualTo(top).Within(.001f));
                Press("liftTest");
                Assert.That(Car.localPosition.y, Is.Zero);
                Assert.That(hull.Tick, Is.Zero);
                Assert.That(lift.Stage, Is.EqualTo(OpLiftStage.Idle));
                Assert.That(lift.Deck, Is.Zero);
            }
            finally { Time.timeScale = previous; }
        }

        [UnityTest]
        public IEnumerator MarchAndBattleKeepTheSharedLiftAndRestoreThePassingCrew()
        {
            Press("commissionStock");
            Press("ai");
            Press("depart");
            Press("drive1");
            AssertSection(false);
            var shaft = Hoist;
            var lift = View.Hull.Lifts.Single();
            var people = Hull.Find("Operation cutaway").GetComponentsInChildren<SpriteRenderer>()
                .Where(r => r.enabled && r.name.StartsWith("Crew ", System.StringComparison.Ordinal)).ToArray();
            Assert.That(people.Count(r => (int)(r.transform.localPosition.x / 3) == lift.X), Is.Positive);
            Assert.That(people.All(r => r.color.a == 1), Is.True);
            Press("liftView");
            AssertSection(true);
            foreach (var actor in people)
                Assert.That(actor.color.a, Is.EqualTo((int)(actor.transform.localPosition.x / 3) == lift.X
                    ? .4f : 1f).Within(.001f), actor.name);
            Press("drive2");
            AssertSection(true);
            Assert.That(Hoist, Is.SameAs(shaft));
            Press("drive0");
            Assert.That(Doors.gameObject.activeInHierarchy || Shaft.gameObject.activeInHierarchy, Is.False);
            Assert.That(Command("liftView").isActiveAndEnabled, Is.False);
            Press("drive1");
            AssertSection(true);
            Press("arrive");
            Press("frontView1");
            AssertSection(true);
            Press("liftView");
            AssertSection(false);
            Assert.That(Hull.Find("Operation cutaway").GetComponentsInChildren<SpriteRenderer>()
                .Where(r => r.enabled && r.name.StartsWith("Crew ", System.StringComparison.Ordinal))
                .Count(r => r.color.a == 1), Is.EqualTo(View.Hull.Crew.Alive));
            Assert.That(View.Hull.Tick, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CrossingTracksEachBodyThenPassengersTravelWithTheDisclosedCar()
        {
            var path = Evidence("LiftBoarding");
            var draft = new OperationDraft(OpBlueprint.Template(OpFrame.Tracked));
            draft.Commit(draft.Stroke(20, 0, 21, 0, 'X'));
            Assert.That(View.Launch(draft.Paint(14, 1, 'I')), Is.True);
            Press("ai");
            Press("depart");
            Press("arrive");
            Press("frontView1");
            Press("safety");
            Press("openLift");
            Press("toKeel");
            var h = View.Hull;
            var lift = h.Lifts.Single();
            var inside = Hull.Find("Operation cutaway");
            var actors = h.Crew.Team(lift.Team).People.Select(p =>
                inside.Find("Crew " + p.Id).GetComponent<SpriteRenderer>()).ToArray();
            float previous = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("execute");
                double phase = BastionOperation.PhaseSeconds / View.Speed;
                View.AdvancePlayback(.63 * phase);
                Assert.That(lift.Stage, Is.EqualTo(OpLiftStage.Transit));
                Assert.That(actors.All(r => r.enabled && r.color.a == 1), Is.True);
                yield return Detail(path, "01-crossing", 2.32f, 2.43f);
                Press("liftView");
                AssertSection(true);
                var crossing = actors.Where(r => (int)(r.transform.localPosition.x / 3) == lift.X).ToArray();
                Assert.That(crossing.Length, Is.InRange(1, actors.Length - 1));
                Assert.That(crossing.All(r => Mathf.Abs(r.color.a - .4f) < .001f), Is.True);
                Assert.That(actors.Except(crossing).All(r => r.color.a == 1), Is.True);
                yield return Detail(path, "02-crossing", 2.32f, 2.43f);
                View.AdvancePlayback(.37 * phase);
                if (View.Planning) Press("execute");
                View.AdvancePlayback(.575 * phase);
                Assert.That(lift.Stage, Is.EqualTo(OpLiftStage.Opening));
                float y = Car.localPosition.y;
                Assert.That(y, Is.EqualTo(1).Within(.01f));
                foreach (var actor in actors)
                {
                    Assert.That(actor.enabled, Is.True);
                    Assert.That(actor.transform.localPosition.y - y, Is.InRange(.8f, 1.1f));
                    Assert.That(actor.color.a, Is.EqualTo(1));
                }
                yield return Detail(path, "03-passengers", 2, 2.43f);
                int tick = h.Tick;
                Press("liftView");
                Assert.That(actors.All(r => !r.enabled), Is.True, "Passengers drawn on the closed doors");
                Press("liftView");
                Assert.That(actors.All(r => r.enabled), Is.True);
                Assert.That(Car.localPosition.y, Is.EqualTo(y));
                Assert.That(h.Tick, Is.EqualTo(tick));
            }
            finally { Time.timeScale = previous; }
        }

        private IEnumerator Detail(string path, string name, float y, float radius)
        {
            var camera = View.ViewCamera;
            var panels = View.GetComponentsInChildren<Canvas>().Where(v => v.enabled).ToArray();
            var position = camera.transform.position;
            float size = camera.orthographicSize;
            try
            {
                foreach (var panel in panels) panel.enabled = false;
                var pivot = Hoist.TransformPoint(0, y, 0);
                camera.transform.position = new Vector3(pivot.x, pivot.y, position.z);
                camera.orthographicSize = radius;
                yield return ShowcaseRecording.Frame(camera, path, name, 1600, 900);
            }
            finally
            {
                camera.transform.position = position;
                camera.orthographicSize = size;
                foreach (var panel in panels) if (panel) panel.enabled = true;
            }
        }
    }
}
#endif
