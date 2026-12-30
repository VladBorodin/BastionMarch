#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Presentation.Localization;
using BastionMarch.Simulation.Bastions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class ParkingTests : RangeSceneTest<BastionMarchDemo>
    {
        protected override string Name => "BastionConvoy";
        protected override bool Ready => View.Ready && View.InConvoy;

        [UnityTest]
        public IEnumerator PauseDoesNotParkAndAFullStopLowersEachChassisWithoutSpendingFuel()
        {
            foreach (MarchChassis kind in Enum.GetValues(typeof(MarchChassis)))
            {
                View.SelectChassis(kind);
                int fuel = View.Scenario.Battery.FuelUnits;
                View.AdvancePlayback(5);
                Press("cPause");
                View.AdvancePlayback(3);
                Assert.That(View.Stopped || View.Parked || View.CanDeploy, Is.False);
                Assert.That(View.LoweredBy, Is.Zero);
                Press("cPause");
                Press("cPark");
                View.AdvancePlayback(1);
                Assert.That(View.TransitSpeed, Is.Positive);
                View.AdvancePlayback(.8);
                float lowered = View.LoweredBy;
                Assert.That(View.Stopped && !View.Parked && !View.CanDeploy, Is.True);
                float at = View.Travel;
                View.AdvancePlayback(2);
                Assert.That(View.Parked && View.CanDeploy, Is.True, kind.ToString());
                Assert.That(View.Travel, Is.EqualTo(at));
                Assert.That(View.LoweredBy, Is.GreaterThan(lowered).And.LessThanOrEqualTo((float)MarchSuspension.Stroke(kind)));
                Press("cPark");
                // P and G can arrive in one frame, before the first nonzero speed.
                Assert.That(View.ToggleHatch() || View.HatchLocked, Is.False);
                Assert.That(Command("cHatch").IsInteractable(), Is.False);
                View.AdvancePlayback(2);
                Assert.That(View.LoweredBy, Is.Zero);
                Assert.That(View.Travel, Is.GreaterThan(at));
                Assert.That(View.Scenario.Battery.FuelUnits, Is.EqualTo(fuel));
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator AlarmStowsRampAndTravelRemainsLockedUntilTheLastPanelCloses()
        {
            Press("cPark");
            View.AdvancePlayback(4);
            Press("cHatch");
            View.AdvancePlayback(2);
            Assert.That(View.HatchExtension, Is.EqualTo(1));
            Assert.That(View.GetComponentsInChildren<Transform>().Any(t=>t.name=="Hatch landing"), Is.True);
            Assert.That(View.ToggleParking() || View.SelectRoute(View.Survey.Route), Is.False);
            float at = View.Travel;
            Press("cAlarm");
            View.AdvancePlayback(.6);
            Assert.That(View.HatchRequested || View.CanDeploy || View.ToggleParking(), Is.False);
            Assert.That(View.HatchExtension, Is.InRange(.1f,.95f));
            View.AdvancePlayback(1);
            Assert.That(View.HatchLocked || View.CanDeploy, Is.False);
            Assert.That(View.Travel, Is.EqualTo(at));
            Press("cPark");
            Press("cGravity");
            View.AdvancePlayback(53);
            Assert.That(View.Overdrive, Is.True);
            Assert.That(View.ToggleParking() || View.ToggleHatch(), Is.False);
            View.AdvancePlayback(500);
            Assert.That(View.Parked && View.CanDeploy, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RangeRefusesMovementDamageAndRefitWhileHatchIsOut()
        {
            Press("cRange");
            View.AdvancePlayback(2);
            Assert.That(View.ToggleHatch(), Is.True);
            View.AdvancePlayback(2);
            View.Issue(MarchOrder.Forward);
            View.Step();
            Assert.That(View.Playing || View.Refit() || View.DamageOrPrioritize(), Is.False);
            Assert.That(View.Travel, Is.Zero);
            Assert.That(View.ToggleHatch(), Is.True);
            View.AdvancePlayback(2);
            View.Issue(MarchOrder.Forward);
            View.AdvancePlayback(1);
            Assert.That(View.Travel, Is.Positive);
            Assert.That(View.LoweredBy, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InspectSuspensionRampAndWalkingPairs()
        {
            var output = Evidence("Parking");
            BastionTexts.TrySetLanguage("ru");
            yield return null;
            IEnumerator Frame(string label) => ShowcaseRecording.Frame(View.ViewCamera, output, label);
            Press("cWheeled");
            View.AdvancePlayback(5);
            View.SetCamera(new Vector2(9,-.9f), 3.1f);
            yield return Frame("01-wheels");
            Press("cWalking");
            View.AdvancePlayback(4);
            View.SetCamera(new Vector2(8,-1.7f), 2.8f);
            yield return Frame("02-legs");
            Press("cPark");
            View.AdvancePlayback(4);
            yield return Frame("03-kneel");
            Press("cHatch");
            View.AdvancePlayback(2);
            yield return Frame("04-walking-ramp");
            Press("cHatch");
            View.AdvancePlayback(2);
            Press("cGravity");
            Press("cPark");
            View.AdvancePlayback(4);
            Press("cHatch");
            View.AdvancePlayback(2);
            yield return Frame("05-gravity-ramp");
            Press("cTracked");
            Press("cPark");
            View.AdvancePlayback(4);
            Press("cHatch");
            View.AdvancePlayback(2);
            yield return Frame("06-ramp");
            Press("cPosts");
            View.SetCamera(new Vector2(22,1),2.6f);
            yield return Frame("07-lift");
            if (!Recording) yield break;

            yield return ShowcaseRecording.Record(View.ViewCamera, Path.Combine(output,"Parking.mp4"), 32, () =>
            {
                View.SelectChassis(MarchChassis.Wheeled);
                View.Replay();
                View.SetCamera(new Vector2(9,-1), 3);
            }, frame =>
            {
                switch (frame)
                {
                    case 135: View.ToggleParking(); break;
                    case 240: View.ToggleParking(); break;
                    case 316:
                        View.SelectChassis(MarchChassis.Walking);
                        View.Replay();
                        View.SetCamera(new Vector2(8,-1.6f), 2.7f);
                        break;
                    case 500: View.ToggleParking(); break;
                    case 604: View.ToggleHatch(); break;
                    case 720:
                        View.SetCamera(new Vector2(22,1), 2.4f);
                        View.SetView(MarchView.Posts);
                        break;
                    case 795: View.SetView(MarchView.Exterior); View.ToggleHatch(); break;
                    case 857: View.ToggleParking(); break;
                }
            });
        }
    }
}
#endif
