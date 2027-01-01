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
    public sealed class OperationPlatingTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Body => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
        private Transform Cover => Body.Find("Operation side armour");

        // Shoulder vents and inclined flanges must stay inside the same
        // projected slopes as a round approaching from above. Checking just
        // the AABB would miss a casting floating beside an exposed shelf.
        private void CheckOutline(Mesh skin)
        {
            var roof = View.Hull.Panels.Where(p => p.Normal.Y > 0).ToArray();
            foreach (var v in skin.vertices)
            {
                bool inside = false;
                foreach (var panel in roof)
                {
                    float a = (float)panel.Start.X, b = (float)panel.End.X;
                    if (v.x < Mathf.Min(a, b) - .002f || v.x > Mathf.Max(a, b) + .002f) continue;
                    float cap = Mathf.Lerp((float)panel.Start.Y, (float)panel.End.Y,
                        Mathf.InverseLerp(a, b, v.x));
                    if (v.y < -.002f || v.y > cap + .002f) continue;
                    inside = true;
                    break;
                }
                if (!inside) Assert.Fail($"{View.Hull.Frame} | side casting outside hull at {v:F4}");
            }
        }

        [UnityTest] public IEnumerator TrackedFlangesAndCoating() => Fit(OpFrame.Tracked);
        [UnityTest] public IEnumerator WheeledFlangesAndCoating() => Fit(OpFrame.Wheeled);
        [UnityTest] public IEnumerator WalkerFlangesAndCoating() => Fit(OpFrame.Walker);
        [UnityTest] public IEnumerator GravityFlangesAndCoating() => Fit(OpFrame.Gravity);

        private IEnumerator Fit(OpFrame frame)
        {
            var design = OpBlueprint.Flagship(frame).WithLivery(4, "ГОРН-81");
            Assert.IsTrue(View.Launch(design));
            var skin = Cover.Find("Operation service doors").GetComponent<MeshFilter>();
            var sign = Cover.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Operation insignia");
            CheckOutline(skin.sharedMesh);
            Assert.That(sign.sharedMesh.colors32.All(c => c.a > 127 && c.a < 255), Is.True,
                "Old enamel must remain distinct from bare or sprayed metal");
            var steel = skin.GetComponent<Renderer>().sharedMaterial;
            Assert.AreSame(steel, sign.GetComponent<Renderer>().sharedMaterial);
            var relief = (Texture2D)steel.GetTexture("_Relief");
            Assert.AreEqual((int)View.Hull.Width * 32, relief.width);
            Assert.AreEqual((int)View.Hull.Height * 32, relief.height);
            Assert.IsFalse(relief.isReadable);
            Assert.That(relief.mipmapCount, Is.GreaterThanOrEqualTo(5), "Soft occlusion uses coarser levels");
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(steel.shader));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ServiceShaftAndNumberRemainRegisteredWhileTheBastionMoves()
        {
            float rate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("commissionStock");
                Press("depart");
                View.AdvancePlayback(5.5 / View.Speed);
                var path = Evidence("OperationPlating");
                var cover = Cover;
                var body = Body;
                var side = cover.Find("Operation service doors").GetComponent<MeshFilter>().sharedMesh;
                var plate = cover.Find("Operation hull number 71");
                var start = plate.localPosition;
                var paint = plate.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                var map = paint.GetTexture("_Relief");
                float shaft = (View.Hull.Lifts.Single().X + .5f) * 3;
                var casting = side.vertices.Where(v => Mathf.Abs(v.x - shaft) <= 1.4f &&
                    v.y > .45f && v.y < 1.76f).ToArray();
                Assert.That(casting.Any(v => v.z < -2.3f), Is.True, "Raised access fittings");
                Assert.That(casting.Any(v => v.z < -1.9f && v.z > -2), Is.True, "Recessed well");
                var garage = View.Hull.Rooms.Single(r => r.Role == OpRole.Hangar);
                var roller = body.Find("Motor pool doors/Roller shutter");
                Assert.That(roller.parent.localPosition.x, Is.EqualTo((float)garage.Center.X).Within(.001f));
                Assert.That(roller.localScale.y, Is.EqualTo(1));
                var panels = View.GetComponentsInChildren<Canvas>().Where(c => c.enabled).ToArray();
                IEnumerator Shot(string name, float x, float y, float halfHeight, int width = 1920)
                {
                    var camera = View.ViewCamera;
                    var centre = body.TransformPoint(x, y, 0);
                    var pos = camera.transform.position;
                    float size = camera.orthographicSize;
                    try
                    {
                        foreach (var panel in panels) panel.enabled = false;
                        camera.transform.position = new Vector3(centre.x, centre.y, pos.z);
                        camera.orthographicSize = halfHeight;
                        yield return ShowcaseRecording.Frame(camera, path, name, width, width * 9 / 16);
                    }
                    finally
                    {
                        camera.transform.position = pos;
                        camera.orthographicSize = size;
                        foreach (var panel in panels) if (panel) panel.enabled = true;
                    }
                }
                float length = (float)View.Hull.Width;
                yield return Shot("01-factory", length / 2, 4, length * .325f, 1600);
                yield return Shot("02-profile", length / 2, 4, length * .325f);
                yield return Shot("03-shaft", shaft, 5, 5.438f);
                yield return Shot("04-quarter", length * .245f, 4, 6.361f);
                yield return Shot("05-stencil", start.x, start.y, 6.083f);
                yield return Shot("06-gate", (float)garage.Center.X, 1, 2.163f);
                Press("drive1");
                Assert.IsFalse(cover.gameObject.activeInHierarchy);
                Assert.IsFalse(roller.gameObject.activeInHierarchy);
                Press("drive2");
                Assert.IsFalse(plate.gameObject.activeInHierarchy);
                Press("drive0");
                View.AdvancePlayback(1.37 / View.Speed);
                Assert.IsTrue(roller.gameObject.activeInHierarchy);
                Assert.AreSame(cover, Cover);
                Assert.AreEqual(start, plate.localPosition);
                Assert.AreSame(map, paint.GetTexture("_Relief"));
                Assert.AreSame(side, Cover.Find("Operation service doors").GetComponent<MeshFilter>().sharedMesh);
            }
            finally { Time.timeScale = rate; }
        }
    }
}
#endif
