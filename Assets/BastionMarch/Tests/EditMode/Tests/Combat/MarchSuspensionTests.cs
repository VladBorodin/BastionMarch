using System;
using BastionMarch.Simulation.Bastions;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    public sealed class MarchSuspensionTests
    {
        [TestCase(MarchChassis.Tracked)]
        [TestCase(MarchChassis.Wheeled)]
        [TestCase(MarchChassis.Walking)]
        [TestCase(MarchChassis.Gravity)]
        public void ParkingUsesOnlyAvailableTravel(MarchChassis type)
        {
            var route = ConvoyMobility.Limit(type);
            var road = new FirstMarchRoad(type, route);
            var high = MarchSuspension.Height(type, true);
            var low = MarchSuspension.Height(type, false);
            Assert.That(high, Is.EqualTo(ConvoyMobility.Clearance(type)));
            Assert.That(high-low, Is.EqualTo(MarchSuspension.Stroke(type)).And.Positive);
            Assert.That(low, Is.GreaterThanOrEqualTo(MarchSuspension.HatchClearance));
            int stops = 0;
            for (int x=0;x<=FirstMarchRoad.End;x++)
            {
                var pose = road.At(x);
                decimal stroke = MarchSuspension.Drop(type, pose, x, route);
                Assert.That(stroke, Is.InRange(0m, high-low));
                if (stroke <= 0) continue;
                Assert.That(high-stroke-pose.SuspensionTravel, Is.GreaterThanOrEqualTo(MarchSuspension.Minimum(type)));
                stops++;
            }
            Assert.That(stops, Is.Positive);
        }

        [Test]
        public void CrossingAGapNeverLowersTheEmitters()
        {
            var road = new FirstMarchRoad(MarchChassis.Gravity, ConvoyRoute.Rift);
            foreach (var x in new[] { ConvoySurvey.BeginBoost,
                         (ConvoySurvey.BeginBoost+ConvoySurvey.EndBoost)/2, ConvoySurvey.EndBoost })
                Assert.That(MarchSuspension.Drop(MarchChassis.Gravity, road.At(x), x, road.Route), Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(()=>MarchSuspension.Stroke((MarchChassis)77));
        }
    }
}
