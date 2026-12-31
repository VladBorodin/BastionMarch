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
    public sealed class OperationLiveryTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Body => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
        private Transform Shell => Body.Find("Operation side armour");
        private MeshFilter Skin => Shell.Find("Operation service doors").GetComponent<MeshFilter>();
        private MeshFilter Number => Shell.GetComponentsInChildren<MeshFilter>().Single(x => x.name == "Operation insignia");

        private IEnumerator Photograph(string path, string name, float x, float y, float radius)
        {
            var c = View.ViewCamera;
            var canvas = View.GetComponentsInChildren<Canvas>().Where(v => v.enabled).ToArray();
            float speed = Time.timeScale, size = c.orthographicSize;
            var position = c.transform.position;
            try
            {
                Time.timeScale = 0;
                foreach (var panel in canvas) panel.enabled = false;
                var pivot = Body.TransformPoint(x, y, 0);
                c.transform.position = new Vector3(pivot.x, pivot.y, position.z);
                c.orthographicSize = radius;
                yield return ShowcaseRecording.Frame(c, path, name, 1920, 800);
                Assert.That(c.orthographicSize, Is.EqualTo(radius).Within(.001f));
            }
            finally
            {
                Time.timeScale = speed;
                c.transform.position = position;
                c.orthographicSize = size;
                foreach (var panel in canvas) if (panel) panel.enabled = true;
            }
        }

        private IEnumerator Side(string path, string label) =>
            Photograph(path, label, (float)View.Hull.Width * .5f, (float)View.Hull.Height * .5f,
                (float)View.Hull.Width * .246f);

        private void CheckMetal(int paint)
        {
            var steel = Skin.GetComponent<Renderer>().sharedMaterial;
            Assert.That(steel.GetFloat("_Livery"), Is.EqualTo((float)paint));
            Assert.That(steel.GetTexture("_Relief"), Is.TypeOf<Texture2D>());
            Assert.That(Skin.sharedMesh.colors32.Any(c => c.a == 0), Is.True, "Unpainted hull");
            Assert.That(Skin.sharedMesh.colors32.Any(c => c.a == 255), Is.True, "Missing bare metal");
            var badge = Number;
            var center = badge.transform.parent.localPosition;
            var box = badge.sharedMesh.bounds;
            Assert.That(center.x + box.min.x, Is.GreaterThan(0));
            Assert.That(center.x + box.max.x, Is.LessThan((float)View.Hull.Width));
            Assert.That(center.y + box.min.y, Is.GreaterThan(0));
            Assert.That(center.y + box.max.y, Is.LessThan((float)View.Hull.Height));
            if (View.Hull.Frame == OpFrame.Tracked)
            {
                var beam = Body.Find("Operation running gear/Operation suspension rail")
                    .GetComponent<MeshFilter>().sharedMesh;
                Assert.That(beam.bounds.min.y, Is.LessThan(-.25f));
                Assert.That(beam.bounds.max.y, Is.GreaterThan(.25f));
                var vertices = beam.vertices;
                foreach (var lift in View.Hull.Lifts)
                    Assert.That(vertices.Any(p => p.x > lift.X * 3 && p.x < (lift.X + 1) * 3), Is.False,
                        "A suspension clamp overlaps the lower hatch");
            }
            var roof = Body.Find("Operation catwalks").GetComponent<MeshFilter>().sharedMesh.vertices;
            foreach (var lift in View.Hull.Lifts)
            {
                bool Obstructed(int cell) => roof.Any(p => p.y > View.Hull.Height + .01f &&
                    p.x > cell * 3 && p.x < (cell + 1) * 3);
                Assert.That(Obstructed(lift.X), Is.False, "Rail across the lift");
                if (lift.TripodCell >= 0)
                    Assert.That(Obstructed(lift.TripodCell), Is.False, "Stack across the tripod");
            }
        }

        [UnityTest]
        public IEnumerator RectangularHullCarriesContinuousPlateAndAnchoredCyrillicStencil()
        {
            var path = Evidence("YardLivery");
            var plan = OpBlueprint.Template(OpFrame.Tracked);
            var rows = plan.Rows.ToArray();
            // The broadest uninterrupted side in the fixture, without any
            // visual help from slopes. Keep real stations, shafts and posts.
            for (int i = 1; i < 5; i++)
                rows[i] = "...." + rows[i].Substring(4, 24).Replace('.', 'X') + "....";
            var full = new OpBlueprint(plan.Frame, rows, plan.Armor - 8, plan.BowWeapon);
            Assert.That(View.Launch(full), Is.True);
            CheckMetal(0);
            var original = Skin.sharedMesh.vertices;
            int digits = Number.sharedMesh.vertexCount;
            yield return Side(path, "01-broadside");
            Assert.That(View.Launch(full.WithLivery(4, "Чёрный гром")), Is.True);
            Assert.That(View.Hull.Design.Marking, Is.EqualTo("ЧЁРНЫЙ ГРОМ"));
            Assert.That(Skin.sharedMesh.vertices, Is.EqualTo(original), "Paint displaced machinery");
            Assert.That(Number.sharedMesh.vertexCount, Is.GreaterThan(digits));
            Press("depart");
            View.AdvancePlayback(.84);
            CheckMetal(4);
            var insignia = Number;
            var pivot = insignia.transform.parent.localPosition;
            yield return Side(path, "02-forest");
            View.AdvancePlayback(1.71);
            Assert.That(insignia.transform.parent.localPosition, Is.EqualTo(pivot));
            yield return Photograph(path, "03-identity", pivot.x, pivot.y, 4.21f);
            yield return Photograph(path, "04-running-gear", 12, 0, 3.19f);
            Press("drive1");
            Assert.That(insignia.gameObject.activeInHierarchy, Is.False);
            Press("drive0");
            Assert.That(Number, Is.SameAs(insignia));
        }

        [UnityTest]
        public IEnumerator RepaintingPreservesMountsAndUsesAllSixFinishes()
        {
            var path = Evidence("YardFinishes");
            var plan = OpBlueprint.Template(OpFrame.Tracked);
            var labels = new[] { "ЗАВОД", "ДЮНА", "NORTH-9", "МЕДЬ", "ТАЙГА", "МИРАЖ" };
            var mounts = plan.Build().Posts.Select(p => p.Pivot).ToArray();
            Vector3[] source = null;
            for (int i = 0; i < OpBlueprint.Finishes; i++)
            {
                Assert.That(View.Launch(plan.WithLivery(i, labels[i])), Is.True);
                CheckMetal(i);
                Assert.That(View.Hull.Posts.Select(p => p.Pivot), Is.EqualTo(mounts));
                source ??= Skin.sharedMesh.vertices;
                Assert.That(Skin.sharedMesh.vertices, Is.EqualTo(source));
                yield return Side(path, "0" + i + "-finish");
            }
        }

        [UnityTest]
        public IEnumerator ShortGravityHullFitsMaximumLengthInFieldColours()
        {
            var path = Evidence("YardShort");
            var plan = OpBlueprint.Template(OpFrame.Gravity).WithLivery(5, "ЩИТ БУРИ-508");
            Assert.That(plan.Marking.Length, Is.EqualTo(OpBlueprint.MarkingLimit));
            Assert.That(View.Launch(plan), Is.True);
            Press("depart");
            View.AdvancePlayback(1.12);
            CheckMetal(5);
            yield return Side(path, "01-splinter");
            var pivot = Number.transform.parent.localPosition;
            yield return Photograph(path, "02-type", pivot.x, pivot.y, 4.16f);
        }

        [UnityTest]
        public IEnumerator StockTrackedUsesSameFoundryWithoutUserText()
        {
            var path = Evidence("YardStock");
            Press("front");
            Press("depart");
            View.AdvancePlayback(.78);
            Assert.That(View.Hull.Design, Is.Null);
            CheckMetal(0);
            Assert.That(Number.transform.parent.name, Is.EqualTo("Operation hull number 71"));
            yield return Side(path, "01-issue");
        }
    }
}
#endif
