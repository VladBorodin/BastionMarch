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
    public sealed class OperationLivingVisualTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Deck => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation habitation");

        private SpriteRenderer[] CheckLayout()
        {
            var furniture = Deck.GetComponentsInChildren<SpriteRenderer>().Where(s =>
                s.name.StartsWith("Living ") || s.name == "Watch cabin").ToArray();
            Assert.That(furniture.Length, Is.EqualTo(View.Hull.Rooms.Count(r => r.Habitat.HasValue)));
            foreach (var room in View.Hull.Rooms.Where(r => r.Habitat.HasValue))
            {
                var image = furniture.Single(s =>
                    Mathf.Abs(s.transform.localPosition.x - (float)room.Center.X) < .001f &&
                    Mathf.Abs(s.transform.localPosition.y - (float)room.Center.Y) < .001f);
                Assert.That(image.name, Is.EqualTo(room.IsCabin ? "Watch cabin" : "Living " + room.Habitat));
                Assert.That(image.sprite.rect.width, Is.EqualTo(room.Width * 240));
                Assert.That(image.sprite.rect.height, Is.EqualTo(160));
                Assert.That(image.transform.localScale, Is.EqualTo(Vector3.one));
            }
            Assert.That(furniture.Count(s => s.name == "Living Utility"), Is.LessThanOrEqualTo(1));
            Assert.That(furniture.Single(s => s.name == "Living Galley").sprite.rect.width,
                Is.GreaterThanOrEqualTo(480));
            return furniture;
        }

        [UnityTest]
        public IEnumerator TheHangarGivesEveryStockRoomItsOwnElevation()
        {
            string path = Evidence("LivingDeck");
            foreach (var frame in new[] { OpFrame.Tracked, OpFrame.Walker, OpFrame.Wheeled, OpFrame.Gravity })
            {
                Press("frame" + (int)frame);
                Press("living");
                yield return null;
                var furniture = CheckLayout();
                Assert.That(Deck.GetComponentsInChildren<SpriteRenderer>().Any(s =>
                    s.enabled && s.name.StartsWith("Resting ")), Is.False);
                if (frame != OpFrame.Tracked) continue;
                Assert.That(furniture.Count(s => s.name == "Living Utility"), Is.EqualTo(1));
                yield return Detail(path, "01-hangar-cabins", View.Hull.Rooms.First(r => r.IsCabin && r.Width == 4));
                yield return Detail(path, "02-hangar-heads", View.Hull.Rooms.Single(r => r.Habitat == HabitationKind.Washroom));
            }
        }

        [UnityTest]
        public IEnumerator TheMessHasSeveralDinersAndAChangeOfWatchKeepsTheSameFurniture()
        {
            Assert.That(View.Launch(OpBlueprint.Template(OpFrame.Tracked)), Is.True);
            Press("depart");
            Press("drive2");
            View.AdvancePlayback(.84);
            var furnishings = CheckLayout();
            var images = furnishings.Select(f => f.sprite).ToArray();
            var diners = Deck.GetComponentsInChildren<SpriteRenderer>().Where(s => s.enabled &&
                s.name.StartsWith("Resting ") && s.sprite && s.sprite.name.StartsWith("Watch Eat ")).ToArray();
            var mess = View.Hull.Rooms.Single(r => r.Habitat == HabitationKind.Galley);
            Assert.That(diners.Length, Is.EqualTo(2 * (mess.Width - 1)));
            Assert.That(diners.Count(s => s.flipX), Is.EqualTo(diners.Length / 2));
            foreach (var diner in diners)
            {
                var p = diner.transform.localPosition;
                Assert.That(View.Hull.RoomAt(new OpPoint(p.x, p.y)), Is.SameAs(mess));
            }
            string path = Evidence("LivingDeck");
            yield return Detail(path, "03-march-mess", mess);
            yield return Detail(path, "04-march-quarters", View.Hull.Rooms.First(r => r.Role == OpRole.Quarters));
            Press("drive0");
            Press("watch");
            Press("drive2");
            CollectionAssert.AreEqual(furnishings, CheckLayout());
            CollectionAssert.AreEqual(images, furnishings.Select(f => f.sprite));
            Assert.That(View.Hull.Tick, Is.Zero);
        }

        private IEnumerator Detail(string path, string name, OpRoom room)
        {
            var c = View.ViewCamera;
            var canvas = View.GetComponentsInChildren<Canvas>().Where(v => v.enabled).ToArray();
            float speed = Time.timeScale, size = c.orthographicSize;
            var original = c.transform.position;
            try
            {
                Time.timeScale = 0;
                foreach (var panel in canvas) panel.enabled = false;
                var pivot = Deck.TransformPoint((float)room.Center.X, (float)room.Center.Y, 0);
                c.transform.position = new Vector3(pivot.x, pivot.y, original.z);
                // Include the hook and cable of the distant dock crane when
                // framing the aft bunks below the sloping shoulder.
                c.orthographicSize = room.Role == OpRole.Quarters ? 4.15f : .6f + room.Width * .91f;
                yield return ShowcaseRecording.Frame(c, path, name, 1600, 900);
            }
            finally
            {
                Time.timeScale = speed;
                c.transform.position = original;
                c.orthographicSize = size;
                foreach (var panel in canvas) if (panel) panel.enabled = true;
            }
        }
    }
}
#endif
