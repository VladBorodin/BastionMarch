#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    // Use the commissioned machine. The inspection scenes alone cannot
    // detect a broken linkage after scaling the gear to a custom hull.
    public sealed class OperationGearArtTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;

        [UnityTest]
        public IEnumerator MovingPinsStayRoundAtTheSprocket() => Inspect(OpFrame.Tracked, "March sprocket");

        [UnityTest]
        public IEnumerator TyreShouldersAndFixedBrakeHub() => Inspect(OpFrame.Wheeled, "Convoy axle 0");

        [UnityTest]
        public IEnumerator WalkerGuideAndAnkleRemainCoupled() => Inspect(OpFrame.Walker, "Convoy knee 1");

        [UnityTest]
        public IEnumerator WindingAndFieldFollowTheSamePole() => Inspect(OpFrame.Gravity, "Convoy emitter 0");

        private IEnumerator Inspect(OpFrame frame, string part)
        {
            Assert.IsTrue(View.Launch(OpBlueprint.Template(frame)));
            Press("depart");
            Assert.AreEqual(OpStage.March, View.Run.Stage);
            var hull = View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
            var gear = hull.Find("Operation running gear");
            var node = gear.GetComponentsInChildren<MeshFilter>().First(m => m.name == part);
            var mesh = node.sharedMesh;
            Assert.Greater(mesh.bounds.size.z, .16f);
            Assert.IsTrue(mesh.normals.Any(n => Mathf.Abs(n.x) > .1f && Mathf.Abs(n.y) > .1f &&
                n.z < -.15f && n.z > -.96f), "A rounded shoulder must intercept light between its face and rim");
            int fuel = View.Hull.Fuel;
            bool flexible = frame == OpFrame.Walker || frame == OpFrame.Wheeled;
            var carrier = gear.Find("Operation carriers");
            var lines = flexible ? carrier.Find("Convoy hydraulics").GetComponent<MeshFilter>().sharedMesh : null;
            var initial = flexible ? lines.vertices : null;
            var folder = Evidence("GearDetail" + frame);
            float rate = Time.timeScale;
            var camera = View.ViewCamera;
            Vector3 position = camera.transform.position;
            float size = camera.orthographicSize;
            var hud = View.GetComponentsInChildren<Canvas>().Where(c => c.enabled).ToArray();
            float x = hull.InverseTransformPoint(node.transform.position).x;
            if (frame == OpFrame.Tracked) x += 1.65f;
            if (frame == OpFrame.Wheeled) x += 1.11f;
            if (frame == OpFrame.Walker)
                x = hull.InverseTransformPoint(gear.Find("Operation carriers/Convoy thigh 1").position).x - .14f;

            void Frame()
            {
                foreach (var panel in hud) panel.enabled = false;
                Vector3 p = hull.TransformPoint(x, -.917f, 0);
                camera.transform.position = new Vector3(p.x, p.y, position.z);
                camera.orthographicSize = 1.883f;
            }

            try
            {
                Time.timeScale = 0;
                for (int i = 0; i < 13; i++)
                {
                    View.AdvancePlayback(1d / (30 * View.Speed));
                    if (frame == OpFrame.Walker) CheckLegs(carrier);
                }
                Frame();
                yield return ShowcaseRecording.Frame(camera, folder, "01-rolling");
                bool film = System.Environment.GetEnvironmentVariable("BASTIONMARCH_CAPTURE_GEAR") == "1";
                if (film)
                {
                    yield return ShowcaseRecording.Record(camera, Path.Combine(folder, frame + ".mp4"), 6,
                        Frame, i =>
                        {
                            if (i == 90) Press("park");
                            View.AdvancePlayback(1d / (30 * View.Speed));
                            Frame();
                        });
                }
                else
                {
                    View.AdvancePlayback(3d / View.Speed);
                    Press("park");
                    View.AdvancePlayback(3d / View.Speed);
                }
                Frame();
                yield return ShowcaseRecording.Frame(camera, folder, "02-parked");
                Assert.AreSame(mesh, node.sharedMesh);
                if (flexible)
                {
                    Assert.AreSame(lines, carrier.Find("Convoy hydraulics").GetComponent<MeshFilter>().sharedMesh);
                    var final = lines.vertices;
                    Assert.AreEqual(initial.Length, final.Length);
                    Assert.IsTrue(final.Where((p, i) => Vector3.Distance(p, initial[i]) > .05f).Any(),
                        "The lines should follow the suspension as it retracts");
                    Assert.IsTrue(final.All(p => float.IsFinite(p.sqrMagnitude)));
                    // Service loops must pick up the slack when the vehicle
                    // settles instead of stretching with the piston.
                    var rest = new List<Vector3>();
                    lines.GetUVs(2, rest);
                    float extended = HoseLength(rest, initial);
                    Assert.Greater(extended, 1);
                    Assert.That(HoseLength(rest, final), Is.EqualTo(extended).Within(.06f));
                }
                Assert.AreEqual(fuel, View.Hull.Fuel);
                Assert.Zero(View.Hull.Tick);
                if (frame == OpFrame.Walker) CheckLegs(carrier);
                if (frame == OpFrame.Tracked)
                {
                    var path = gear.GetComponentsInChildren<MeshFilter>().First(f => f.name == "March links");
                    var rim = path.sharedMesh.vertices.Where(v => v.z < -1.736f).ToArray();
                    Assert.Greater(rim.Length, 8);
                    for (int i = 0; i < rim.Length; i += 8)
                        Assert.That(Vector3.Distance(rim[i], rim[i + 4]), Is.EqualTo(.082f).Within(.0001f));
                }
                if (frame == OpFrame.Wheeled)
                {
                    var tyre = node.transform;
                    var hub = tyre.parent.Find("Convoy hub 0");
                    Assert.AreEqual(hub.position, tyre.position);
                    Assert.AreEqual(Quaternion.identity, hub.localRotation);
                    Assert.That(mesh.vertices.Max(p => ((Vector2)p).magnitude), Is.EqualTo(1.064f).Within(.001f));
                }
                if (frame == OpFrame.Gravity)
                {
                    var poles = node.transform.parent.Find("Convoy poles 0");
                    Assert.IsTrue(poles.gameObject.activeInHierarchy);
                    Assert.That(node.transform.localPosition.y - poles.localPosition.y, Is.EqualTo(1.087f).Within(.001f));
                }
            }
            finally
            {
                Time.timeScale = rate;
                camera.transform.position = position;
                camera.orthographicSize = size;
                foreach (var panel in hud) if (panel) panel.enabled = true;
            }
        }

        // Consecutive rings share the first component of their material
        // coordinate. It resets at the beginning of the next hose.
        private static float HoseLength(List<Vector3> rest, Vector3[] points)
        {
            float length = 0;
            var previous = Vector3.zero;
            int first = 0;
            while (first < points.Length)
            {
                float u = rest[first].x;
                if (first > 0 && u == 0) break;
                int next = first;
                var centre = Vector3.zero;
                while (next < points.Length && rest[next].x == u) centre += points[next++];
                centre /= next - first;
                if (first != 0) length += Vector3.Distance(previous, centre);
                previous = centre;
                first = next;
            }
            return length;
        }

        private static void CheckLegs(Transform carrier)
        {
            var pistons = carrier.GetComponentsInChildren<Transform>().Where(p => p.name == "Convoy piston")
                .Select(p => p.TransformPoint(Vector3.right)).ToArray();
            for (int i = 0; i < 2; i++)
            {
                var thigh = carrier.Find("Convoy thigh " + i);
                var knee = carrier.Find("Convoy knee " + i);
                var shin = carrier.Find("Convoy shank " + i);
                var foot = carrier.Find("Convoy foot " + i);
                var sleeve = carrier.Find("Convoy sleeve " + i);
                var eye = sleeve.TransformPoint(1.035f, i == 0 ? .221f : -.221f, 0);
                Assert.Less(pistons.Min(p => Vector3.Distance(p, eye)), .001f);
                Assert.Less(Vector3.Distance(knee.position, thigh.TransformPoint(1.53f, 0, 0)), .001f);
                Assert.Less(Vector3.Distance(foot.TransformPoint(0, .347f, 0),
                    shin.TransformPoint(1.96f, 0, 0)), .001f);
            }
        }
    }
}
#endif
