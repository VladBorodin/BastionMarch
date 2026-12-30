#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Bastions;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ConvoyGearTests
    {
        private const string ScenePath = "Assets/BastionMarch/Scenes/BastionConvoy.unity";
        private BastionMarchDemo _view;

        [UnitySetUp]
        public IEnumerator OpenRange()
        {
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return PresentationTestWait.Operation("Convoy running gear", () => load.isDone,
                () => SceneManager.GetActiveScene().path == ScenePath, () => SceneManager.GetActiveScene().path);
            yield return PresentationTestWait.Localization();
            _view = PresentationTestWait.FindUnique<BastionMarchDemo>();
            Assert.That(_view, Is.Not.Null);
            yield return PresentationTestWait.Operation("Convoy controller", () => _view.Ready,
                () => _view.InConvoy && _view.Status.CanMarch, () => _view.name);
            _view.ToggleMode();
            Assert.That(_view.InConvoy, Is.False);
        }

        [UnityTearDown]
        public IEnumerator CloseRange()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) yield break;
            SceneManager.SetActiveScene(SceneManager.CreateScene("ConvoyGearCleanup"));
            yield return SceneManager.UnloadSceneAsync(scene);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TyrePaintFollowsSignedRoadTravelWhileTheHubStaysUpright()
        {
            _view.SelectChassis(MarchChassis.Wheeled);
            var parts = _view.GetComponentsInChildren<Transform>();
            var tyre = parts.Single(t => t.name == "Convoy axle 0");
            var hub = parts.Single(t => t.name == "Convoy hub 0");
            var band = parts.Single(t => t.name == "Convoy tread 0");

            // Read the actual asymmetric paint stripe from the outer shoulder.
            var mesh = tyre.GetComponent<MeshFilter>().sharedMesh;
            var colors = mesh.colors32;
            var stripe = mesh.vertices.Where((p, i) => p.x > .75f && Mathf.Abs(p.y) < .1f &&
                colors[i].r > 200 && colors[i].g > 130).ToArray();
            Assert.That(stripe.Length, Is.GreaterThanOrEqualTo(4));
            var mark = stripe.Aggregate(Vector3.zero, (sum, p) => sum + p) / stripe.Length;
            Vector2 Bearing() => tyre.TransformPoint(mark) - hub.position;

            void CheckRolling(int direction)
            {
                foreach (int fps in new[] { 24, 30, 60, 120 })
                {
                    float start = _view.Travel;
                    var before = Bearing();
                    _view.AdvancePlayback(1d / fps);
                    float dx = _view.Travel - start;
                    Assert.That(dx * direction, Is.GreaterThan(.025f), $"Travel at {fps} fps");
                    float angle = Vector2.SignedAngle(before, Bearing());
                    Assert.That(angle, Is.EqualTo(-dx * Mathf.Rad2Deg / 1.064f).Within(.04f),
                        $"Paint displacement at {fps} fps");
                    Assert.That(Quaternion.Angle(hub.localRotation, Quaternion.identity), Is.LessThan(.01f));
                    if (Mathf.Abs(dx) > .15f)
                        Assert.That(band.localScale.x, Is.EqualTo(1).Within(.001f), "Fast tread must blend");
                }
            }

            _view.Issue(MarchOrder.Forward);
            _view.AdvancePlayback(7.5);
            CheckRolling(1);
            _view.Issue(MarchOrder.Hold);
            _view.AdvancePlayback(7);
            Assert.That(_view.Playing, Is.False);
            Assert.That(band.localScale.x, Is.LessThan(.8f), "Expose individual lugs at rest");
            _view.Issue(MarchOrder.Reverse);
            _view.AdvancePlayback(4.5);
            CheckRolling(-1);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OpposedLegsTradeGroundSupportWithoutCrossingOrSlidingInEitherDirection()
        {
            _view.SelectChassis(MarchChassis.Walking);
            Assert.That(_view.FootCount, Is.EqualTo(16));
            var parts = _view.GetComponentsInChildren<Transform>();
            Transform[] Find(string label) => Enumerable.Range(0, _view.FootCount)
                .Select(i => parts.Single(t => t.name == $"Convoy {label} {i}")).ToArray();
            var feet = Find("foot");
            var knees = Find("knee");

            void CheckStride(int direction)
            {
                float start = _view.Travel;
                var initial = knees.Select(t => t.localPosition).ToArray();
                var last = feet.Select(t => t.position).ToArray();
                var lift = new float[feet.Length];
                var fold = new float[feet.Length];
                float minFeet = float.MaxValue, minKnees = float.MaxValue;
                for (int frame = 0; frame < 72; frame++)
                {
                    _view.AdvancePlayback(1d / 60);
                    bool supported = false;
                    for (int i = 0; i < feet.Length; i++)
                    {
                        Vector3 current = feet[i].position;
                        float height = current.y - (float)_view.Scenario.Road.Height((decimal)current.x);
                        lift[i] = Mathf.Max(lift[i], height);
                        fold[i] = Mathf.Max(fold[i], Vector3.Distance(knees[i].localPosition, initial[i]));
                        // A rigid sole can bridge a small hollow under its centre.
                        supported |= Mathf.Abs(height) < .05f && Vector3.Distance(current, last[i]) < .001f;
                        last[i] = current;
                        if (i > 0)
                        {
                            minFeet = Mathf.Min(minFeet, feet[i].localPosition.x - feet[i - 1].localPosition.x);
                            minKnees = Mathf.Min(minKnees, knees[i].localPosition.x - knees[i - 1].localPosition.x);
                        }
                        if (i % 2 == 0) continue;
                        Assert.That(supported, Is.True, $"Pair {i / 2} lost contact at frame {frame}");
                        supported = false;
                    }
                }
                Assert.That((_view.Travel - start) * direction, Is.GreaterThan(8f / 3), "A full gait cycle");
                Assert.That(lift.Min(), Is.GreaterThan(.45f), "Every shoe must leave the road");
                Assert.That(fold.Min(), Is.GreaterThan(.12f), "Every knee must articulate");
                Assert.That(minFeet, Is.GreaterThan(1f), "Shoes crossed");
                Assert.That(minKnees, Is.GreaterThan(.67f), "Knee bearings crossed");
            }

            _view.Issue(MarchOrder.Forward);
            _view.AdvancePlayback(10);
            CheckStride(1);
            _view.Issue(MarchOrder.Hold);
            _view.AdvancePlayback(6.4);
            Assert.That(_view.Playing, Is.False);
            _view.Issue(MarchOrder.Reverse);
            _view.AdvancePlayback(4.2);
            CheckStride(-1);
            yield return null;
        }
    }
}
#endif
