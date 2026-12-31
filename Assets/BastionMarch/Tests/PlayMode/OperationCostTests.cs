#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    // Relative CPU cost of an identical traversal. Excludes GPU, frame wait,
    // construction and capture. No absolute timing threshold on shared hosts.
    public sealed class OperationCostTests : RangeSceneTest<BastionOperation>
    {
        protected override string Name => "BastionOperation";
        protected override bool Ready => View.Ready;

        [UnityTest]
        public IEnumerator MarchCanReuseTheSamePartsAndMaterialsAcrossUpdates()
        {
            float oldRate = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                Press("front");
                Press("point2");
                Press("depart");
                yield return null;
                var body = View.GetComponentsInChildren<Transform>().Single(x => x.name == "Operation hull");
                int[] Parts() => body.GetComponentsInChildren<Renderer>(true)
                    .Select(r => r.sharedMaterial ? r.sharedMaterial.GetHashCode() : 0).ToArray();
                var watch = new Stopwatch();
                var elapsed = new double[9];
                foreach (string key in new[] { "drive0", "drive1" })
                {
                    Press(key);
                    for (int i = 0; i < 30; i++) View.AdvancePlayback(1d / 60);
                    var initial = Parts();
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    for (int j = 0; j < elapsed.Length; j++)
                    {
                        watch.Restart();
                        for (int i = 0; i < 30; i++) View.AdvancePlayback(1d / 60);
                        watch.Stop();
                        elapsed[j] = watch.Elapsed.TotalMilliseconds / 30;
                    }
                    long bytes = (GC.GetAllocatedBytesForCurrentThread() - allocated) / (30 * elapsed.Length);
                    Array.Sort(elapsed);
                    UnityEngine.Debug.Log(FormattableString.Invariant(
                        $"Operation CPU {key} | median {elapsed[4]:F3} ms | {bytes} B/update | {initial.Length} renderers incl. inactive"));
                    CollectionAssert.AreEqual(initial, Parts());
                    yield return null;
                }
            }
            finally { Time.timeScale = oldRate; }
        }
    }
}
#endif
