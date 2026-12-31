#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ShipyardVisualTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Body => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");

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
                yield return ShowcaseRecording.Frame(c, path, name, 1600, 900);
                Assert.That(c.orthographicSize, Is.EqualTo(radius).Within(.001f));
                Assert.That(c.transform.position.x, Is.EqualTo(pivot.x).Within(.001f));
            }
            finally
            {
                Time.timeScale = speed;
                c.transform.position = position;
                c.orthographicSize = size;
                foreach (var panel in canvas) if (panel) panel.enabled = true;
            }
        }

        private void Leave()
        {
            Press("depart");
            Assert.That(View.Run.Stage, Is.EqualTo(OpStage.March));
            View.AdvancePlayback(.84);
        }

        [UnityTest]
        public IEnumerator TrackedWorkshopHull() => Project(OpFrame.Tracked, "Operation track ");

        [UnityTest]
        public IEnumerator WalkingWorkshopHull() => Project(OpFrame.Walker, "Convoy foot ");

        [UnityTest]
        public IEnumerator WheeledWorkshopHull() => Project(OpFrame.Wheeled, "Convoy axle ");

        [UnityTest]
        public IEnumerator GravityWorkshopHull() => Project(OpFrame.Gravity, "Convoy emitter ");

        private IEnumerator Project(OpFrame frame, string part)
        {
            var plan = OpBlueprint.Template(frame);
            if (frame == OpFrame.Tracked)
            {
                Assert.That(View.Launch(Specialists()), Is.True);
                Assert.That(View.Launch(plan), Is.True);
                Assert.That(View.Hull.Crew.People.Any(p => p.InReserve), Is.True);
            }
            else Assert.That(View.Launch(plan), Is.True);
            Leave();
            var h = View.Hull;
            var body = Body;
            var gear = body.Find("Operation running gear").GetComponentsInChildren<Transform>()
                .Where(x => x.name.StartsWith(part, System.StringComparison.Ordinal)).ToArray();
            int drives = h.Rooms.Count(x => x.Role == OpRole.Engine);
            Assert.That(gear.Length, Is.GreaterThanOrEqualTo(drives));
            if (frame == OpFrame.Tracked) Assert.That(gear.Length, Is.EqualTo(drives));
            foreach (var post in h.Posts)
            {
                var socket = body.Find(post.Id == 0 ? "Operation turret" : post.Id == 1 ?
                    "Operation bow gun" : "Operation station " + post.Id);
                Assert.That(socket.localPosition.x, Is.EqualTo((float)post.Pivot.X).Within(.001f));
                Assert.That(socket.localPosition.y, Is.EqualTo((float)post.Pivot.Y).Within(.001f));
            }
            var cladding = body.Find("Operation side armour/Operation service doors")
                .GetComponent<MeshFilter>().sharedMesh;
            Assert.That(cladding.bounds.min.x, Is.GreaterThanOrEqualTo(-.01f));
            Assert.That(cladding.bounds.max.x, Is.LessThanOrEqualTo((float)h.Width + .01f));
            Assert.That(cladding.bounds.max.y, Is.LessThanOrEqualTo((float)h.Height + .01f));
            var path = Evidence("Yard" + frame);
            yield return Photograph(path, "01-side", (float)h.Width * .5f, 4, (float)h.Width * .34f);
            Press("drive1");
            var inside = Body.Find("Operation cutaway");
            Assert.That(inside.Find("Rupture"), Is.Null, "Shaft route mistaken for a broken wall");
            var girders = inside.Find("Deck girders and portals").GetComponent<MeshFilter>().sharedMesh.vertices;
            foreach (var shaft in h.Rooms.Where(r => r.Role == OpRole.Shaft && r.Y > 0))
            {
                float c = (float)shaft.Center.X;
                float y = (float)shaft.Min.Y;
                Assert.That(girders.Any(p => Mathf.Abs(p.x - c) < .225f && Mathf.Abs(p.y - y) < .13f),
                    Is.False, "Freight shaft interrupted");
            }
            foreach (var station in h.Rooms.Where(r => r.Role == OpRole.Turret))
            {
                var sprite = inside.GetComponentsInChildren<SpriteRenderer>().Single(r => r.sprite &&
                    r.sprite.name.EndsWith(ModuleDefinitionIds.CrewedTurretStation) &&
                    Mathf.Abs(inside.InverseTransformPoint(r.transform.position).x - (float)station.Center.X) < .01f);
                Assert.That(sprite.enabled, Is.True);
            }
            Press("drive2");
            var domestic = Body.Find("Operation habitation");
            foreach (var item in domestic.GetComponentsInChildren<SpriteRenderer>().Where(s => s.name.StartsWith("Living ")))
            {
                var p = item.transform.localPosition;
                var room = h.RoomAt(new OpPoint(p.x, p.y));
                Assert.That(room.Habitat.HasValue, Is.True);
                Assert.That(item.name, Is.EqualTo("Living " + room.Habitat.Value));
            }
            Press("drive0");
            Press("drive2");
            Assert.That(Body.Find("Operation habitation"), Is.SameAs(domestic));
            Press("arrive");
            Press("frontView1");
            var people = Body.Find("Operation cutaway").GetComponentsInChildren<SpriteRenderer>()
                .Where(r => r.enabled && r.name.StartsWith("Crew ")).Select(r => r.name).ToArray();
            Assert.That(people, Is.EquivalentTo(h.Crew.Teams.SelectMany(t => t.People).Select(p => "Crew " + p.Id)));
        }

        private static OpBlueprint Specialists()
        {
            var plan = OpBlueprint.Template(OpFrame.Tracked);
            var rows = plan.Rows.ToArray();
            int start = rows[1].IndexOf('X');
            rows[1] = rows[1].Remove(start, 4).Insert(start, "LEIZ");
            int drive = rows[0].IndexOf('D');
            rows[0] = rows[0].Remove(drive, 2).Insert(drive, "XD");
            // Extend only the bow of the third deck. Hull-local windows and
            // the new slope must both follow this asymmetric corner.
            var edge = rows[2].LastIndexOf('Q') + 1;
            rows[2] = rows[2].Remove(edge, 1).Insert(edge, "X");
            return new OpBlueprint(plan.Frame, rows, plan.Armor - 8, RangeWeapon.Plasma);
        }

        [UnityTest]
        public IEnumerator ServiceDeckFollowsNewChambersAndTheirActualSockets()
        {
            var draft = Specialists();
            Assert.That(draft.Review().Valid, Is.True,
                string.Join(", ", draft.Review().Issues.Select(i => i.Code)));
            Assert.That(View.Launch(draft), Is.True);
            Leave();
            var h = View.Hull;
            var path = Evidence("YardDetails");
            yield return Photograph(path, "01-slope", (float)h.Width - 9, 3.5f, 7.64f);
            Press("drive1");
            var inside = Body.Find("Operation cutaway");
            var roles = new[] { OpRole.Feed, OpRole.Engineers, OpRole.Assault, OpRole.Scouts };
            var stamps = new[] { "yard.feed", "yard.engineers", "yard.assault", "yard.scouts" };
            for (int i = 0; i < roles.Length; i++)
            {
                var room = h.Find(roles[i]);
                var image = inside.Find("Operation " + roles[i] + "/Station").GetComponent<SpriteRenderer>();
                Assert.That(image.sprite.name, Does.EndWith(stamps[i]));
                var position = inside.InverseTransformPoint(image.transform.position);
                Assert.That(position.x, Is.EqualTo((float)room.Center.X).Within(.001f));
                Assert.That(position.y, Is.EqualTo((float)room.Center.Y).Within(.001f));
            }
            Assert.That(h.Bow.Weapon, Is.EqualTo(RangeWeapon.Plasma));
            var feed = h.Find(OpRole.Feed).Center;
            yield return Photograph(path, "02-specialists", (float)feed.X + 4.5f, (float)feed.Y, 3.99f);
            var lift = h.Find(OpRole.Shaft).Center;
            yield return Photograph(path, "03-shaft", (float)lift.X, (float)h.Height * .5f, 6.11f);
            Press("drive2");
            yield return Photograph(path, "04-habitation", (float)lift.X, (float)h.Height * .5f, 6.11f);
        }
    }
}
#endif
