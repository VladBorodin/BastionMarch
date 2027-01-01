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
    public sealed class OperationStationTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;
        private Transform Body => View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
        private Transform Inside => Body.Find("Operation cutaway");

        [UnityTest]
        public IEnumerator SeparateTankAndFilterFloor() => Levels('F', "Cistern");

        [UnityTest]
        public IEnumerator LatheAndAssemblyFloor() => Levels('W', "Foundry");

        [UnityTest]
        public IEnumerator TwoReadyRoomsHaveTheirOwnPosts() => Levels('I', "Arsenal");

        [UnityTest]
        public IEnumerator SurgicalAndRecoveryDecks() => Levels('H', "Clinic");

        [UnityTest]
        public IEnumerator BothStoreysCanSpinDown() => Levels('G', "Dynamo");

        [UnityTest]
        public IEnumerator SeparateRacksOnBothDecks() => Levels('M', "Magazine");

        [UnityTest]
        public IEnumerator DifferentSurveyStations() => Levels('Z', "Survey");

        [UnityTest]
        public IEnumerator DesignOfficeAboveTheBridgeKit() => Levels('E', "Engineers");

        [UnityTest]
        public IEnumerator QuartersHaveTheirOwnWardrobes() => Levels('Q', "Barracks");

        private IEnumerator Levels(char key, string name)
        {
            var draft = new OperationDraft(OpBlueprint.Flagship(OpFrame.Tracked));
            var design = draft.SystemBlock(13, 0, key, 2, 2);
            Assert.AreEqual((13, 0, 2, 2), design.Footprint(14, 1));
            Assert.IsTrue(View.Launch(design));
            Press("depart");
            Press("drive1");
            var hull = View.Hull;
            var lower = hull.Rooms.Single(r => r.X + hull.DesignLeft == 13 && r.Y == 0);
            var upper = hull.Rooms.Single(r => r.X + hull.DesignLeft == 13 && r.Y == 1);
            var root = Inside;
            var stations = root.GetComponentsInChildren<SpriteRenderer>().Where(s =>
                s.name == "Station" && s.transform.parent.name == "Operation " + lower.Role &&
                Mathf.Abs(root.InverseTransformPoint(s.transform.position).x - (float)lower.Center.X) < .001f)
                .OrderBy(s => s.transform.position.y).ToArray();
            Assert.AreEqual(2, stations.Length);
            foreach (var renderer in stations)
            {
                Assert.AreEqual(Vector3.one, renderer.transform.parent.localScale);
                Assert.AreEqual(6, renderer.sprite.bounds.size.x, .001f);
                Assert.AreEqual(2, renderer.sprite.bounds.size.y, .001f);
                Assert.AreEqual("BastionMarch/Operation/Enamel", renderer.sharedMaterial.shader.name);
                Assert.IsTrue(renderer.sharedMaterial.shader.isSupported);
                Assert.IsFalse(renderer.sprite.texture.isReadable);
            }
            Assert.AreSame(stations[0].sharedMaterial, stations[1].sharedMaterial);
            Assert.AreNotSame(stations[0].sprite, stations[1].sprite);
            Assert.IsTrue(stations[0].sprite.texture != stations[1].sprite.texture ||
                stations[0].sprite.rect != stations[1].sprite.rect);
            if (key == 'G')
            {
                var shafts = stations.Select(s => s.transform.parent.Find("Live/Generator flywheel")).ToArray();
                var guards = stations.Select(s => s.transform.parent.Find("Live/Generator guard")).ToArray();
                var fixedAngles = guards.Select(g => g.localRotation).ToArray();
                var start = shafts.Select(s => s.localRotation).ToArray();
                View.AdvancePlayback(.27);
                for (int j = 0; j < shafts.Length; j++)
                {
                    Assert.AreNotEqual(start[j], shafts[j].localRotation);
                    Assert.IsTrue(shafts[j].gameObject.activeInHierarchy);
                    Assert.AreEqual(fixedAngles[j], guards[j].localRotation);
                    Assert.AreEqual(shafts[j].localPosition, guards[j].localPosition);
                    Assert.Greater(shafts[j].GetComponent<MeshFilter>().sharedMesh.bounds.size.z, 0);
                    Assert.Greater(guards[j].GetComponent<MeshFilter>().sharedMesh.bounds.size.z, 0);
                }
            }
            var saved = stations.Select(s => s.sprite).ToArray();
            int tick = hull.Tick;
            Press("drive0");
            Press("drive1");
            Assert.AreSame(root, Inside);
            Assert.AreEqual(tick, hull.Tick);
            CollectionAssert.AreEqual(saved, stations.Select(s => s.sprite));
            yield return CloseUp(name, (float)lower.Center.X, (float)upper.Min.Y);
        }

        [UnityTest]
        public IEnumerator FullWatchCanStandAtSixDifferentPostsPerDeck()
        {
            var plan = new OperationDraft(OpBlueprint.Flagship(OpFrame.Tracked)).SystemBlock(13, 0, 'I', 2, 2);
            Assert.IsTrue(View.Launch(plan));
            Press("ai");
            Press("depart");
            Press("arrive");
            Press("frontView1");
            var h = View.Hull;
            var sections = h.Rooms.Where(r => r.Role == OpRole.Assault && r.X + h.DesignLeft == 13).ToArray();
            Assert.AreEqual(2, sections.Length);
            var inside = Inside;
            foreach (var room in sections)
            {
                var group = h.Crew.People.Where(p => p.Room == room.Id && p.Alive).ToArray();
                Assert.AreEqual(6, group.Length);
                var posts = group.Select(p => inside.Find("Crew " + p.Id).localPosition.x).OrderBy(x => x).ToArray();
                Assert.Greater(posts[0], room.Min.X);
                Assert.Less(posts[5], room.Max.X);
                for (int j = 1; j < posts.Length; j++) Assert.Greater(posts[j] - posts[j - 1], .75f);
            }
            yield return CloseUp("Alert", (float)sections[0].Center.X, 2);
        }

        [UnityTest]
        public IEnumerator CompactArmouryKeepsAFreeAisleAndRaisedRack()
        {
            var plan = new OperationDraft(OpBlueprint.Flagship(OpFrame.Tracked)).SystemBlock(13, 0, 'I', 1, 1);
            Assert.IsTrue(View.Launch(plan));
            Press("ai");
            Press("depart");
            Press("arrive");
            Press("frontView1");
            var h = View.Hull;
            var room = h.Rooms.Single(r => r.Role == OpRole.Assault && r.X + h.DesignLeft == 13 && r.Y == 0);
            var positions = h.Crew.People.Where(p => p.Room == room.Id && p.Alive)
                .Select(p => Inside.Find("Crew " + p.Id).localPosition).OrderBy(p => p.x).ToArray();
            Assert.AreEqual(6, positions.Length);
            for (int i = 1; i < positions.Length; i++)
            {
                Assert.Greater(positions[i].x - positions[i-1].x, .4f);
                Assert.Greater(Mathf.Abs(positions[i].y - positions[i-1].y), .2f);
                Assert.Less(positions[i].y, room.Max.Y);
            }
            yield return CloseUp("Compact", (float)room.Center.X, 1);
        }

        private IEnumerator CloseUp(string label, float x, float y)
        {
            var camera = View.ViewCamera;
            var panels = View.GetComponentsInChildren<Canvas>().Where(c => c.enabled).ToArray();
            float speed = Time.timeScale, size = camera.orthographicSize;
            var old = camera.transform.position;
            try
            {
                Time.timeScale = 0;
                foreach (var c in panels) c.enabled = false;
                var point = Body.TransformPoint(x, y, 0);
                camera.transform.position = new Vector3(point.x, point.y, old.z);
                camera.orthographicSize = 2.67f;
                yield return ShowcaseRecording.Frame(camera, Evidence("Deck" + label), "01-" + label, 1600, 900);
            }
            finally
            {
                foreach (var c in panels) if (c) c.enabled = true;
                Time.timeScale = speed;
                camera.orthographicSize = size;
                camera.transform.position = old;
            }
        }
    }
}
#endif
