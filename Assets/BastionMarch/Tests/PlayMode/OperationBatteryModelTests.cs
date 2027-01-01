#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class OperationBatteryModelTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Body => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
        private Transform Socket(int id) => Body.Find("Operation station " + id);
        private Transform Tube(int id) => Socket(id).Find("Operation gun axis/Operation gun recoil");
        private Transform Wound => Body.Find("Operation scars/Operation wound 0");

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
            }
            finally
            {
                Time.timeScale = speed;
                c.transform.position = position;
                c.orthographicSize = size;
                foreach (var panel in canvas) if (panel) panel.enabled = true;
            }
        }

        private void Depart(OpBlueprint plan)
        {
            Assert.That(View.Launch(plan), Is.True);
            Press("depart");
            Assert.That(View.Run.Stage, Is.EqualTo(OpStage.March));
            View.AdvancePlayback(.84);
        }

        private static void Matches(Mesh mesh, IReadOnlyList<OpPoint> contour)
        {
            Assert.That(mesh.vertexCount, Is.GreaterThan(100), mesh.name);
            var vertices = mesh.vertices;
            foreach (var p in contour)
                Assert.That(vertices.Any(v => Mathf.Abs(v.x - (float)p.X) < .001f &&
                    Mathf.Abs(v.y - (float)p.Y) < .001f), Is.True, mesh.name + " missing a collision vertex");
        }

        private void VerifySockets()
        {
            var h = View.Hull;
            Assert.That(Body.Find("Operation turret"), Is.Null);
            Assert.That(Body.Find("Operation bow gun"), Is.Null);
            Assert.That(Body.Find("Operation mast"), Is.Null);
            var parts = Body.GetComponentsInChildren<Transform>();
            Assert.That(parts.Count(t => t.name.StartsWith("Operation station ")), Is.EqualTo(h.Posts.Count));
            Assert.That(parts.Count(t => t.name.StartsWith("Operation mast ")), Is.EqualTo(h.Aerials.Count));
            Assert.That(parts.Count(t => t.name.StartsWith("Operation track ")),
                Is.EqualTo(h.Rooms.Count(r => r.Role == OpRole.Engine)));
            foreach (var mast in h.Aerials)
            {
                var socket = Body.Find("Operation mast " + mast.Id);
                var pin = OperationBallistics.MastBase(h, mast.Id);
                Assert.That(socket.localPosition.x, Is.EqualTo(pin.X).Within(.001));
                Assert.That(socket.localPosition.y, Is.EqualTo(pin.Y).Within(.001));
                Matches(socket.Find("Operation receiver").GetComponent<MeshFilter>().sharedMesh,
                    OperationBallistics.MastProfile(h, mast.Id));
            }
            foreach (var post in h.Posts)
            {
                var socket = Socket(post.Id);
                var tube = Tube(post.Id);
                Assert.That(socket.localPosition.x, Is.EqualTo(post.Pivot.X).Within(.001));
                Assert.That(socket.localPosition.y, Is.EqualTo(post.Pivot.Y).Within(.001));
                Assert.That(Mathf.DeltaAngle(tube.parent.localEulerAngles.z, (float)post.Angle),
                    Is.EqualTo(0).Within(.001));
                Matches(socket.Find("Operation ring").GetComponent<MeshFilter>().sharedMesh, post.BaseProfile);
                if (post.Spec.Turret)
                {
                    Assert.IsNotNull(tube.parent.Find("Trunnion index"));
                    Assert.AreEqual(!post.Spec.Energy, tube.parent.Find("Return link") != null);
                }
                var barrel = tube.GetComponentsInChildren<MeshFilter>().Single(f => f.name != "Operation focusing lens");
                Matches(barrel.sharedMesh, post.BarrelProfile);
                Assert.That(barrel.sharedMesh.bounds.max.x, Is.EqualTo(post.Length).Within(.001));
                var axis = post.Pivot + new OpPoint(post.Length, 0).Rotated(post.Angle);
                var mouth = Body.InverseTransformPoint(tube.TransformPoint((float)post.Length, 0, 0));
                Assert.That(mouth.x, Is.EqualTo(axis.X).Within(.001));
                Assert.That(mouth.y, Is.EqualTo(axis.Y).Within(.001));
            }
        }

        private void Burn(OpPoint local, OpSurface surface, int room)
        {
            var h = View.Hull;
            var target = new OpPose(h, 1700, true);
            var point = target.World(local);
            var gun = OperationHull.Front(OpFrame.Gravity);
            var source = new OpPose(gun, 1500, false, point.Y - gun.Bow.Pivot.Y);
            var path = OperationBallistics.Aim(source, point, RangeWeapon.Laser, field: true, station: gun.Bow);
            Assert.That(path.Valid, Is.True, path.Error);
            var hit = OperationBallistics.Trace(path, 0, target, true);
            Assert.That(hit.Surface, Is.EqualTo(surface));
            Assert.That(hit.RoomId, Is.EqualTo(room));
            OperationBallistics.Apply(h, hit, path.Weapon);
            View.AdvancePlayback(.02);
            Assert.That(Wound.GetComponent<SpriteRenderer>().sprite, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator TerraceAnglesRecoilAndImpactFollowTheActualBattery()
        {
            Depart(OpBlueprint.Exhibition(OpFrame.Tracked));
            var h = View.Hull;
            VerifySockets();
            Assert.That(h.Posts.Count, Is.GreaterThan(5));
            Assert.That(h.Posts.Where(p => !p.InBow).Select(p => h.Rooms[p.RoomId].Y).Distinct().Count(),
                Is.GreaterThanOrEqualTo(3));
            var path = Evidence("TerracedBattery");
            yield return Photograph(path, "01-hull", (float)h.Width * .5f + 2, 5, (float)h.Width * .326f);
            yield return Photograph(path, "02-terraces", (float)h.Width - 17, 6, 13.2f);
            var gun = h.Roof;
            Burn(gun.Pivot + new OpPoint(gun.Length * .78, 0).Rotated(gun.Angle), OpSurface.Barrel, gun.RoomId);
            var anchor = Tube(gun.Id).InverseTransformPoint(Wound.position);
            Assert.That(anchor.x, Is.InRange((float)gun.Length * .6f, (float)gun.Length));
            Press("drive1");
            Assert.That(Wound.gameObject.activeInHierarchy, Is.False);
            Press("drive0");
            Press("arrive");
            VerifySockets();
            var tube = Tube(gun.Id);
            var bow = Tube(h.Bow.Id);
            Press("station0");
            Press("elevation");
            Press("elevation");
            Canvas.ForceUpdateCanvases();
            var line = View.GetComponentsInChildren<RectTransform>().Single(x => x.name == "Fire line");
            View.PointAt(RectTransformUtility.WorldToScreenPoint(View.ViewCamera,
                line.TransformPoint(Rect.NormalizedToPoint(line.rect, new Vector2(.37f, .8f)))));
            Assert.That(View.Order.GetPost(gun.Id).Angle, Is.EqualTo(50));
            Press("execute");
            bool recoiled = false;
            // Recoil lasts 284 ms in playback time, regardless of phase length.
            // At 2.4 s per phase the first quarter-phase sample lands 282 ms
            // after firing. Inspect the same eight phases in steps of at most 50 ms.
            int samples = (int)System.Math.Ceiling(View.PhaseDuration / .05);
            for (int j = 0; j < 8 * samples; j++)
            {
                View.AdvancePlayback(View.PhaseDuration / samples / View.Speed);
                Assert.That(Vector2.Distance(tube.InverseTransformPoint(Wound.position), anchor), Is.LessThan(.002f));
                if (tube.localPosition.x >= -.058f) continue;
                Assert.That(gun.Status, Is.EqualTo("fired"));
                Assert.That(bow.localPosition.x, Is.EqualTo(0).Within(.001f));
                Assert.That(tube.parent.localEulerAngles.z, Is.EqualTo(50).Within(.01f));
                var discharge = Body.GetComponentsInChildren<Transform>().Single(v => v.name == "Long gun firing");
                Assert.That(Vector2.Distance(discharge.position, tube.TransformPoint((float)gun.Length, 0, 0)),
                    Is.LessThan(.002f));
                foreach (var p in gun.BarrelProfile)
                {
                    var hullPoint = Body.InverseTransformPoint(tube.TransformPoint((float)p.X, (float)p.Y, 0));
                    Assert.That(hullPoint.y, Is.GreaterThanOrEqualTo((float)(gun.Pivot.Y - gun.Spec.Elevation) - .001f));
                }
                recoiled = true;
                break;
            }
            Assert.That(recoiled, Is.True, h.Roof.Status);
            yield return Photograph(path, "03-discharge", (float)gun.Pivot.X + 3, (float)gun.Pivot.Y + 3.2f, 8.3f);
        }

        [UnityTest]
        public IEnumerator TransportHasActualMastsAndNoPlaceholderGuns()
        {
            var plan = OpBlueprint.Exhibition(OpFrame.Tracked);
            var rows = plan.Rows.Select(r => new string(r.Select(c =>
                OpWeapons.For(c) != null || c == 'M' ? 'X' : c).ToArray()));
            Depart(new OpBlueprint(plan.Frame, rows, plan.Armor, plan.BowWeapon, modern: true));
            var h = View.Hull;
            Assert.That(h.Posts, Is.Empty);
            Assert.That(h.Aerials.Count, Is.GreaterThan(1));
            VerifySockets();
            var radar = h.Aerials.Single(m => m.Key == 'A');
            var mast = Body.Find("Operation mast " + radar.Id);
            var antenna = Body.Find("Operation mast " + h.Aerials.First(m => m.Key == 'a').Id);
            Burn(OperationBallistics.MastBase(h, radar.Id) + new OpPoint(0, 2.1), OpSurface.Mast, radar.Id);
            var anchor = mast.InverseTransformPoint(Wound.position);
            Assert.That(anchor.y, Is.InRange(1.86f, 2.45f));
            h.Damage(radar, radar.Hp);
            View.AdvancePlayback(.04);
            Assert.That(Mathf.DeltaAngle(mast.localEulerAngles.z, (float)OperationBallistics.MastAngle(h, radar.Id)),
                Is.EqualTo(0).Within(.001));
            Assert.That(mast.localEulerAngles.z, Is.GreaterThan(45));
            Assert.That(antenna.localEulerAngles.z, Is.EqualTo(0).Within(.001));
            Assert.That(Vector2.Distance(anchor, mast.InverseTransformPoint(Wound.position)), Is.LessThan(.002f));
            Press("arrive");
            Assert.That(View.Order.PostCount, Is.Zero);
            Assert.That(Socket(0), Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TwoSilosCrossThreeDecksButUseOneLauncher()
        {
            var plan = OpBlueprint.Exhibition(OpFrame.Tracked);
            var rows = plan.Rows.ToArray();
            for (int y = 2; y <= 4; y++) rows[y] = rows[y].Remove(16, 2).Insert(16, "ww");
            Depart(new OpBlueprint(plan.Frame, rows, plan.Armor, plan.BowWeapon, modern: true));
            VerifySockets();
            var launcher = View.Hull.Posts.Single(p => p.Spec.Key == 'w');
            Assert.That(Tube(launcher.Id).Find("Operation launch sleeve"), Is.Not.Null);
            Press("drive1");
            var inside = Body.Find("Operation cutaway");
            var sprites = inside.GetComponentsInChildren<SpriteRenderer>().Where(s => s.sprite &&
                s.sprite.name.Contains("yard.silo.")).ToArray();
            Assert.That(sprites.Length, Is.EqualTo(6));
            Assert.That(sprites.Select(s => s.sprite.name).Distinct().Count(), Is.EqualTo(3));
            var x = (float)launcher.Pivot.X;
            var y0 = (float)launcher.Pivot.Y - (float)launcher.Spec.Elevation;
            yield return Photograph(Evidence("TerracedSilo"), "01-silo", x, y0 - 2, 5.2f);
        }

        [UnityTest]
        public IEnumerator EnergyProjectorsAndRocketPodsKeepTheirIndividualProfiles()
        {
            var plan = OpBlueprint.Exhibition(OpFrame.Tracked);
            var rows = plan.Rows.Select(r => r.Replace("TT", "uu").Replace('h', 'j')
                .Replace("cc", "gg").Replace("kk", "ll"));
            Depart(new OpBlueprint(plan.Frame, rows, plan.Armor, plan.BowWeapon, modern: true));
            VerifySockets();
            var posts = View.Hull.Posts;
            var launcher = posts.Single(p => p.Spec.Key == 'u');
            var turret = posts.Single(p => p.Spec.Key == 'g');
            Assert.That(Tube(launcher.Id).Find("Operation rocket pack"), Is.Not.Null);
            Assert.That(Tube(turret.Id).Find("Operation plasma projector"), Is.Not.Null);
            foreach (var post in posts.Where(p => p.Spec.Energy))
            {
                var lens = Tube(post.Id).Find("Operation focusing lens");
                Assert.That(lens, Is.Not.Null);
                Assert.That(lens.GetComponent<MeshFilter>().sharedMesh.bounds.max.x,
                    Is.InRange((float)post.Length * .94f, (float)post.Length));
            }
            float centre = (float)(launcher.Pivot.X + turret.Pivot.X) * .5f;
            yield return Photograph(Evidence("TerracedEnergy"), "01-projectors", centre, 10.1f, 10.3f);
        }

        [UnityTest]
        public IEnumerator SiegeTurretKeepsItsOwnWellAndThreeFeedCompartments()
        {
            var plan = OpBlueprint.Exhibition(OpFrame.Tracked);
            var rows = plan.Rows.ToArray();
            rows[4] = rows[4].Remove(9, 6).Insert(9, "tttttt").Remove(16, 1).Insert(16, "A");
            rows[1] = rows[1].Remove(16, 1).Insert(16, "L");
            Depart(new OpBlueprint(plan.Frame, rows, plan.Armor, plan.BowWeapon, modern: true));
            VerifySockets();
            var gun = View.Hull.Posts.Single(p => p.Spec.Key == 't');
            Assert.That(gun.Id, Is.GreaterThan(1));
            Assert.That(Tube(gun.Id).Find("Operation siege gun"), Is.Not.Null);
            Press("drive1");
            var inside = Body.Find("Operation cutaway");
            var room = View.Hull.Rooms[gun.RoomId];
            var crew = inside.GetComponentsInChildren<SpriteRenderer>().Where(s =>
                s.sprite && s.name == "Station" &&
                View.Hull.RoomAt(new OpPoint(inside.InverseTransformPoint(s.transform.position).x,
                    inside.InverseTransformPoint(s.transform.position).y)) == room).ToArray();
            Assert.That(crew.Count(s => s.sprite.name.EndsWith("yard.feed")), Is.EqualTo(3));
            Assert.That(crew.Count(s => s.sprite.name.EndsWith(ModuleDefinitionIds.CrewedTurretStation)), Is.EqualTo(1));
            yield return Photograph(Evidence("TerracedSiege"), "01-siege", (float)gun.Pivot.X + 1,
                (float)gun.Pivot.Y + 2, 8.3f);
        }
    }
}
#endif
