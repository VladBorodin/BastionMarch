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
    // Same physical windows and exposure in each revision. Only the HUD is
    // hidden. The ship, crew, route lighting and effects are the live operation.
    public sealed class OperationArtTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;

        [UnityTest]
        public IEnumerator MarchElevationsAndWatchAtFixedScale()
        {
            var path = Evidence("Steel");
            var speed = Time.timeScale;
            var camera = View.ViewCamera;
            var canvas = View.GetComponentsInChildren<Canvas>().Where(c => c.enabled).ToArray();
            try
            {
                Time.timeScale = 0;
                Press("frame0");
                Press("front");
                Press("point2");
                Press("depart");
                View.AdvancePlayback(9 * BastionOperation.PhaseSeconds / View.Speed);
                Assert.That(View.Run.Stage, Is.EqualTo(OpStage.March));
                var hull = View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
                var pivot = View.Hull.TurretPivot;
                IEnumerator Elevation(string label, float x, float y, float radius)
                {
                    var p = hull.TransformPoint(x, y, 0);
                    var pos = camera.transform.position;
                    float before = camera.orthographicSize;
                    foreach (var c in canvas) c.enabled = false;
                    try
                    {
                        camera.transform.position = new Vector3(p.x, p.y, pos.z);
                        camera.orthographicSize = radius;
                        yield return ShowcaseRecording.Frame(camera, path, label, 1600, 900);
                        Assert.That(camera.orthographicSize, Is.EqualTo(radius).Within(.001f));
                    }
                    finally
                    {
                        camera.transform.position = pos;
                        camera.orthographicSize = before;
                        foreach (var c in canvas) if (c) c.enabled = true;
                    }
                }
                yield return Elevation("01-route", (float)View.Hull.Width / 2, 4, (float)View.Hull.Width * .36f);
                yield return Elevation("02-battery", (float)pivot.X + 2.45f, (float)pivot.Y - .3f, 4.25f);
                yield return Elevation("03-breech", (float)pivot.X, (float)pivot.Y - 1.1f, 2.04f);
                Press("drive1");
                yield return Elevation("04-deck", 12, 1, 3.95f);
                yield return Elevation("05-shift", 15, 1, 1.76f);
                Press("drive2");
                yield return Elevation("06-rest", 12, 1, 3.95f);
                Press("drive0");
                var renderers = hull.GetComponentsInChildren<Renderer>();
                int vertices = hull.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh ? f.sharedMesh.vertexCount : 0);
                Debug.Log($"Steel march | enabled renderers {renderers.Count(r => r.enabled)} | active mesh vertices {vertices}");
            }
            finally { Time.timeScale = speed; }
        }
    }
}
#endif
