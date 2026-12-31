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
    public sealed class OperationSectionTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Hull => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
        private Transform Interior => Hull.Find("Operation cutaway");

        private void EnterSection()
        {
            Press("frame0");
            Press("front");
            Press("ai");
            Press("depart");
            Press("arrive");
            Press("frontView1");
            Assert.That(View.Planning && View.Cutaway && !View.Domestic, Is.True);
        }

        [UnityTest]
        public IEnumerator PortalsFollowRealDeckHatchesAndWorkersKeepTheirCastShadows()
        {
            EnterSection();
            var frames = Interior.Find("Deck girders and portals").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(frames.bounds.size.z, Is.GreaterThan(2));
            var vertices = frames.vertices;
            var holes = View.Hull.Walls.Where(w => w.Passage && w.Start.Y == w.End.Y).ToArray();
            Assert.That(holes.Length, Is.Positive);
            foreach (var wall in holes)
            {
                float axis = (float)(wall.Start.X + wall.End.X) * .5f;
                float floor = (float)wall.Start.Y;
                foreach (float side in new[] { -1f, 1f })
                    Assert.That(vertices.Any(p => Mathf.Abs(p.x - axis - side * .372f) < .07f &&
                        Mathf.Abs(p.y - floor) < .14f && p.z < -.94f), Is.True, "Missing hatch coaming");
                Assert.That(vertices.Any(p => Mathf.Abs(p.x - axis) < .17f &&
                    Mathf.Abs(p.y - floor) < .088f && p.z < -.78f), Is.False, "A flange spans the opening");
            }
            var engine = View.Hull.Find(OpRole.Engine);
            var generator = View.Hull.Find(OpRole.Generator);
            var panel = Interior.Find("Operation Hull/Station");
            Assert.That(panel.GetComponent<SpriteRenderer>().sprite.name, Does.EndWith("operation.isolator"));
            Assert.That(panel.parent.localPosition.x, Is.EqualTo((float)engine.Max.X));
            Assert.That(panel.parent.localPosition.x + 3, Is.EqualTo((float)generator.Min.X));
            foreach (var member in View.Hull.Crew.People)
            {
                var person = Interior.Find("Crew " + member.Id).GetComponent<SpriteRenderer>();
                var shadow = Interior.Find("Cast shadow " + member.Id).GetComponent<SpriteRenderer>();
                Assert.That(shadow.sprite, Is.SameAs(person.sprite));
                Assert.That(shadow.transform.localPosition.z, Is.GreaterThan(person.transform.localPosition.z));
                Assert.That(shadow.sortingOrder, Is.LessThan(person.sortingOrder));
            }
            Press("frontView0");
            Assert.That(Interior.gameObject.activeInHierarchy, Is.False);
            Press("frontView1");
            Assert.That(Interior.Find("Deck girders and portals").GetComponent<MeshFilter>().sharedMesh,
                Is.SameAs(frames));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GeneratorFireChangesTheDeckAndCrewButDoesNotBurnThroughIntactCladding()
        {
            string path = Evidence("Section");
            float oldRate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                EnterSection();
                var generator = View.Hull.Find(OpRole.Generator);
                var member = View.Hull.Crew.People.First(p => p.Room == generator.Id);
                var person = Interior.Find("Crew " + member.Id).GetComponent<SpriteRenderer>();
                var lamp = Interior.Find("Deck lamp " + generator.Id + "-0").GetComponent<SpriteRenderer>();
                var engineLamp = Interior.Find("Deck lamp " + View.Hull.Find(OpRole.Engine).Id + "-0")
                    .GetComponent<SpriteRenderer>();
                var warm = lamp.sprite;
                var other = engineLamp.sprite;
                var uniform = person.color;
                var wheel = Interior.Find("Operation Generator/Live/Generator flywheel");
                Assert.That(wheel.gameObject.activeInHierarchy, Is.True);
                yield return Frame(path, "01-plant", 12, 3.84f);
                yield return Frame(path, "02-watchkeepers", 15, 1.83f);

                // Reproducible local fire fixture. No hidden target, script
                // clock or ammunition is required to exercise the actual view.
                int tick = View.Hull.Tick;
                View.Hull.Damage(generator, 0, fire: 4);
                View.AdvancePlayback(.28);
                Assert.That(lamp.sprite, Is.Not.SameAs(warm));
                Assert.That(engineLamp.sprite, Is.Not.SameAs(other));
                Assert.That(person.color, Is.Not.EqualTo(uniform));
                Assert.That(wheel.gameObject.activeInHierarchy, Is.False);
                var fire = Hull.Find("Operation effects/Operation combustion " + generator.Id);
                var sprites = fire.GetComponentsInChildren<SpriteRenderer>().Where(r => r.enabled).ToArray();
                Assert.That(sprites.Any(r => r.name == "Long gun Flame"), Is.True);
                Assert.That(sprites.Any(r => r.name == "Long gun Smoke"), Is.True);
                foreach (var sprite in sprites)
                {
                    var p = sprite.transform.localPosition;
                    Assert.That(p.x, Is.InRange((float)generator.Min.X, (float)generator.Max.X));
                    Assert.That(p.y, Is.InRange((float)generator.Min.Y, (float)generator.Max.Y));
                }
                yield return Frame(path, "03-emergency", 12, 3.84f);
                View.AdvancePlayback(.56);
                yield return Frame(path, "04-fire", 15, 1.83f);
                Press("frontViewfx");
                Assert.That(fire.gameObject.activeInHierarchy, Is.False);
                Assert.That(lamp.sprite, Is.Not.SameAs(warm));
                Press("frontViewfx");
                Assert.That(fire.gameObject.activeInHierarchy, Is.True);
                Press("frontView0");
                Assert.That(fire.gameObject.activeInHierarchy, Is.False);
                Assert.That(generator.Fire, Is.EqualTo(4));
                Assert.That(View.Hull.Tick, Is.EqualTo(tick));
            }
            finally { Time.timeScale = oldRate; }
        }

        private IEnumerator Frame(string path, string name, float x, float radius)
        {
            var c = View.ViewCamera;
            var canvas = View.GetComponentsInChildren<Canvas>().Where(v => v.enabled).ToArray();
            var previous = c.transform.position;
            float size = c.orthographicSize;
            try
            {
                foreach (var v in canvas) v.enabled = false;
                var at = Hull.TransformPoint(x, 1, 0);
                c.transform.position = new Vector3(at.x, at.y, previous.z);
                c.orthographicSize = radius;
                yield return ShowcaseRecording.Frame(c, path, name, 1600, 900);
            }
            finally
            {
                c.transform.position = previous;
                c.orthographicSize = size;
                foreach (var v in canvas) if (v) v.enabled = true;
            }
        }
    }
}
#endif
