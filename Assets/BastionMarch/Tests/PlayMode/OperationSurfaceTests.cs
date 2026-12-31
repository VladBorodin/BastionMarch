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
    public sealed partial class OperationSurfaceTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Body => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
        private SpriteRenderer Wound => Body.Find("Operation scars/Operation wound 0").GetComponent<SpriteRenderer>();

        private void Burn(int station)
        {
            var h = View.Hull;
            var post = h.Posts[station];
            var target = new OpPose(h, 1700, true);
            var point = target.World(post.Pivot + new OpPoint(post.Length * .78, 0).Rotated(post.Angle));
            var gun = OperationHull.Front(OpFrame.Gravity);
            var source = new OpPose(gun, 1500, false, point.Y - gun.Bow.Pivot.Y);
            var path = OperationBallistics.Aim(source, point, RangeWeapon.Laser, field: true, station: gun.Bow);
            Assert.That(path.Valid, Is.True, path.Error);
            var hit = OperationBallistics.Trace(path, 0, target, true);
            Assert.That(hit.Surface, Is.EqualTo(OpSurface.Barrel));
            Assert.That(hit.StationId, Is.EqualTo(station));
            OperationBallistics.Apply(h, hit, path.Weapon);
            View.AdvancePlayback(.02);
        }

        private static Vector2 Position(Transform part, Transform view) => part.InverseTransformPoint(view.position);

        [UnityTest]
        public IEnumerator LaserLipFollowsElevationAndRecoilThenCoolsOnTheSameSteel()
        {
            Press("front");
            Press("ai");
            Press("depart");
            yield return null;
            Burn(0);
            const string barrel = "Operation turret/Operation barrel";
            var mark = Wound;
            Assert.That(mark.sprite, Is.Not.Null);
            var anchor = Position(Body.Find(barrel), mark.transform);
            Assert.That(anchor.x, Is.InRange(7f, 9.5f));
            var hot = Body.Find("Operation effects/Operation hot metal 0");
            var lip = hot.GetComponentsInChildren<SpriteRenderer>().Single(r => r.sortingOrder == 8);
            Assert.That(lip.enabled, Is.True);
            CollectionAssert.AreEqual(mark.sprite.vertices, lip.sprite.vertices);
            Assert.That(Vector2.Distance(Position(Body.Find(barrel), hot), anchor), Is.LessThan(.002f));
            // Arrival rebuilds the entire model from the same combat state.
            Press("arrive");
            Assert.That(Wound, Is.Not.SameAs(mark));
            var tube = Body.Find(barrel);
            Assert.That(Vector2.Distance(Position(tube, Wound.transform), anchor), Is.LessThan(.002f));
            LayGun();
            Assert.That(View.Order.GetPost(0).Angle, Is.EqualTo(50));
            Assert.That(View.Order.GetPost(0).Mode, Is.EqualTo(OpMode.Player));
            Press("execute");
            bool kicked = false;
            for (int j = 0; j < 32; j++)
            {
                View.AdvancePlayback(.25 * BastionOperation.PhaseSeconds);
                kicked |= tube.localPosition.sqrMagnitude > .025f;
                Assert.That(Vector2.Distance(Position(tube, Wound.transform), anchor), Is.LessThan(.002f));
            }
            Assert.That(kicked, Is.True, View.Hull.Roof.Status);
            Assert.That(tube.localEulerAngles.z, Is.EqualTo(50).Within(.3));
            View.AdvancePlayback(1);
            Assert.That(View.Hull.Scars[0].Heat, Is.Zero);
            Assert.That(Body.Find("Operation effects/Operation hot metal 0").gameObject.activeSelf, Is.False);
            Assert.That(Wound.enabled && Wound.gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator AuxiliaryBarrelClipsTheSameRimInBothLayers()
        {
            Press("front");
            Press("depart");
            yield return null;
            Burn(4);
            var tube = Body.Find("Operation station 4/Operation barrel");
            var mark = Wound;
            Assert.That(mark.sprite, Is.Not.Null);
            foreach (var vertex in mark.sprite.vertices)
            {
                var p = tube.InverseTransformPoint(mark.transform.TransformPoint(vertex));
                Assert.That(p.x, Is.InRange(6f, 10.51f));
                Assert.That(Mathf.Abs(p.y), Is.LessThan(.53f), "Scorch must remain inside the sleeve");
            }
            Press("drive1");
            Assert.That(mark.gameObject.activeInHierarchy, Is.False);
            Press("drive0");
            Assert.That(mark.gameObject.activeInHierarchy, Is.True);
            Assert.That(Wound, Is.SameAs(mark));
            tube.gameObject.SetActive(false);
            View.AdvancePlayback(.04);
            Assert.That(mark.enabled, Is.False);
            Assert.That(Body.Find("Operation effects/Operation hot metal 0").gameObject.activeSelf, Is.False);
            tube.gameObject.SetActive(true);
            View.AdvancePlayback(.04);
            Assert.That(mark.enabled, Is.True);
        }
    }
}
#endif
