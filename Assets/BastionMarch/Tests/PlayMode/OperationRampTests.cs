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
    public sealed class OperationRampTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Hull => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");

        [UnityTest]
        public IEnumerator TrackedHatch() => Deploy(OpFrame.Tracked);

        [UnityTest]
        public IEnumerator WheeledHatch() => Deploy(OpFrame.Wheeled);

        [UnityTest]
        public IEnumerator WalkingHatch() => Deploy(OpFrame.Walker);

        [UnityTest]
        public IEnumerator GravityHatch() => Deploy(OpFrame.Gravity);

        [UnityTest]
        public IEnumerator LegacySingleDeckFeedHasNoRamp()
        {
            Press("front");
            Press("depart");
            Press("park");
            View.AdvancePlayback(3 / View.Speed);
            Assert.That(View.Hull.Lifts, Is.Empty);
            Assert.That(Command("hatch").isActiveAndEnabled, Is.False);
            Assert.That(View.CanDeploy || View.ToggleHatch(), Is.False);
            Assert.That(Hull.Find("Convoy hatch"), Is.Null);
            yield return null;
        }

        private IEnumerator Deploy(OpFrame frame)
        {
            Assert.That(View.Launch(OpBlueprint.Template(frame)), Is.True);
            float previous = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("depart");
                var hull = View.Hull;
                var lift = hull.Lifts.Single();
                var survey = new FirstMarchRoad(hull.Chassis, View.Run.Route.Terrain);
                int fuel = hull.Fuel;
                var ramp = Hull.Find("Convoy hatch");
                Assert.That(ramp, Is.Not.Null);
                Assert.That(ramp.localPosition.x, Is.EqualTo((float)hull.Rooms[lift.Stops[0]].Center.X));
                Assert.That(ramp.GetComponentsInChildren<Transform>().Count(t => t.name == "Hatch shutter"),
                    Is.EqualTo(2));
                Assert.That(Hull.GetComponentsInChildren<Transform>().Any(t => t.name == "Keel hatch"), Is.False);
                Assert.That(View.ToggleHatch(), Is.False);

                void Travel(double seconds) => View.AdvancePlayback(seconds / View.Speed);
                Travel(19);
                Press("park");
                Travel(1.3);
                Assert.That(View.CanDeploy || View.ToggleHatch(), Is.False, "Suspension still lowering");
                Travel(1.3);
                Assert.That(View.CanDeploy, Is.True);
                var hold = Hull.position;
                Press("hatch");
                Assert.That(View.HatchLocked, Is.True);
                Assert.That(Command("arrive").IsInteractable() || Command("park").IsInteractable(), Is.False);
                Travel(.72);
                Assert.That(View.HatchExtension, Is.EqualTo(.5f).Within(.001f));
                Press("drive1");
                Press("liftView");
                Assert.That(View.HatchExtension, Is.EqualTo(.5f).Within(.001f));
                Press("drive0");
                Travel(.8);
                Assert.That(View.HatchExtension, Is.EqualTo(1));
                // The cassette sits outboard of the actual articulated geometry.
                float nearest = Hull.Find("Operation running gear").GetComponentsInChildren<MeshRenderer>()
                    .Min(r => r.bounds.min.z);
                Assert.That(ramp.GetComponentsInChildren<MeshRenderer>().Max(r => r.bounds.max.z),
                    Is.LessThan(nearest), "Ramp intersects running gear");
                foreach (string pad in new[] { "Hatch heel", "Hatch foot" })
                {
                    var p = ramp.Find(pad).position;
                    Assert.That(p.y, Is.EqualTo((float)survey.Ground((decimal)p.x)).Within(.016f), pad);
                }
                yield return ShowcaseRecording.Frame(View.ViewCamera, Evidence("Ramp" + frame), "01-landing", 1600, 900);

                Press("hatch");
                Travel(.81);
                Assert.That(View.HatchLocked, Is.True);
                Assert.That(Command("arrive").IsInteractable() || Command("park").IsInteractable(), Is.False);
                Assert.That(View.ToggleHatch(), Is.False);
                Travel(.7);
                Assert.That(View.HatchLocked, Is.False);
                Assert.That(Hull.position, Is.EqualTo(hold));
                Assert.That(hull.Fuel, Is.EqualTo(fuel));
                Assert.That(hull.Tick, Is.Zero);
                Assert.That(lift.Stage, Is.EqualTo(OpLiftStage.Idle));
                Press("park");
                Assert.That(View.ToggleHatch(), Is.False);
                Travel(2);
                Assert.That(Hull.position.x, Is.GreaterThan(hold.x));
                Press("arrive");
                Assert.That(View.Planning, Is.True);
                Assert.That(Hull.GetComponentsInChildren<Transform>().Any(t => t.name == "Convoy hatch"), Is.False);
                Assert.That(Hull.GetComponentsInChildren<Transform>().Count(t => t.name == "Keel hatch"),
                    Is.EqualTo(2));
            }
            finally { Time.timeScale = previous; }
        }
    }
}
#endif
