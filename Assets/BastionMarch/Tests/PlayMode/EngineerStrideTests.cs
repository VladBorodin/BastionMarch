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
    public sealed class EngineerStrideTests : RangeSceneTest<BastionArtillery>
    {
        protected override string Name => "BastionManeuver";
        protected override bool Ready => View.Ready;

        [UnityTest]
        public IEnumerator FootPartyPlantsEveryBootAndTurnsInPlaceOnRedirection()
        {
            Assert.That(View.Restart(true, 24, true), Is.True);
            void Send(int x)
            {
                var order = new GunneryOrder(x, fire: false, scout: ScoutOrder.Send, mission: EngineerMission.Foot);
                Assert.That(View.Plan(order, 1) && View.Issue(), Is.True);
            }

            Send(2100);
            var scout = View.GetComponentsInChildren<Transform>().Single(t => t.name == "Long gun scout");
            var crew = scout.GetComponentsInChildren<Transform>()
                .Where(t => t.name.StartsWith("Bridge crew ")).ToArray();
            var boots = scout.GetComponentsInChildren<Transform>().Where(t => t.name == "Work boot").ToArray();
            Assert.That(crew, Has.Length.EqualTo(3));
            Assert.That(boots, Has.Length.EqualTo(6));
            var offsets = crew.Select(c => c.position.x - scout.position.x).ToArray();

            void CheckRun(int direction)
            {
                var previous = boots.Select(t => t.position).ToArray();
                var planted = new int[6];
                var high = new float[6];
                float start = scout.position.x;
                for (int frame = 0; frame < 60; frame++)
                {
                    View.AdvancePlayback(BastionArtillery.PhaseSeconds / (60 * View.Speed));
                    Assert.That(scout.localScale.x, Is.EqualTo(direction));
                    for (int i = 0; i < crew.Length; i++)
                        Assert.That(crew[i].position.x - scout.position.x, Is.EqualTo(offsets[i]).Within(.001f));
                    for (int i = 0; i < boots.Length; i++)
                    {
                        Vector3 current = boots[i].position;
                        high[i] = Mathf.Max(high[i], current.y);
                        Assert.That(current.y, Is.GreaterThanOrEqualTo(.06499f));
                        if (current.y <= .065001f && previous[i].y <= .065001f)
                        {
                            Assert.That(current.x, Is.EqualTo(previous[i].x).Within(.001f), "Sliding sole " + i);
                            planted[i]++;
                        }
                        previous[i] = current;
                    }
                }
                Assert.That(View.Playing, Is.False);
                Assert.That(scout.position.x - start, Is.EqualTo(direction * 3f).Within(.001f));
                Assert.That(planted.Min(), Is.GreaterThan(8));
                Assert.That(high.Min(), Is.GreaterThan(.20f));
            }

            CheckRun(1);
            View.ChangeSpeed();
            View.ChangeSpeed();
            Send(1500);
            CheckRun(-1);
            View.AdvancePlayback(.3);
            var atRest = boots.Select(t => t.position).ToArray();
            View.AdvancePlayback(1.7);
            Assert.That(boots.Select(t => t.position), Is.EqualTo(atRest));
            Assert.That(View.Battle.Tick, Is.EqualTo(2));
            yield return null;
        }
    }
}
#endif
