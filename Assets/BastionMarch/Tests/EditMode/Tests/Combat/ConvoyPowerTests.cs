using BastionMarch.Simulation.Bastions;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ConvoyPowerTests
    {
        [Test]
        public void GapExcludesStationPowerFromApproachUntilTheRearHasCleared()
        {
            var s = new FirstMarchScenario(MarchChassis.Gravity, convoy: true);
            var road = new ConvoySurvey(s.Battery, ConvoyRoute.Rift);
            Assert.That(road.Generation, Is.GreaterThan(0));
            foreach (var x in new[] { 0m, 139.99m, 140m, 160m, 222m, 222.01m, 384m })
            {
                bool full = x >= 140 && x <= 222;
                Assert.That(road.Services(x) == 0, Is.EqualTo(full));
                Assert.That(road.Traction(x) == road.Generation, Is.EqualTo(full));
                Assert.That(road.Reserve(x), Is.GreaterThanOrEqualTo(0));
                if (full) Assert.That(road.Reserve(x), Is.Zero);
                Assert.That(road.Traction(x) + road.Services(x) + road.Reserve(x), Is.EqualTo(road.Generation));
            }
            Assert.That(new ConvoySurvey(s.Battery, ConvoyRoute.Rift, true).Services(181), Is.GreaterThan(0));
            Assert.That(new ConvoySurvey(s.Battery, ConvoyRoute.Scree).Services(181), Is.GreaterThan(0));
            Assert.That(s.Phase, Is.Zero);
            Assert.That(s.Battery.FuelUnits, Is.EqualTo(FirstMarchBattery.FuelCapacity));
        }

        [TestCase(MarchChassis.Tracked)]
        [TestCase(MarchChassis.Wheeled)]
        [TestCase(MarchChassis.Walking)]
        [TestCase(MarchChassis.Gravity)]
        public void OrdinaryRangeStillTakesOrdersForEachChassisAndRejectsDuplicateTokens(MarchChassis chassis)
        {
            var s = new FirstMarchScenario(chassis);
            for (int i = 1; i <= 8; i++)
            {
                var old = s.Battery.FuelUnits;
                var step = s.Preview(MarchOrder.Forward);
                Assert.That(step.Restriction, Is.EqualTo(MarchRestriction.None));
                Assert.That(s.TryAdvance(i, MarchOrder.Forward), Is.True);
                Assert.That(s.TryAdvance(i, MarchOrder.Forward), Is.False);
                Assert.That(s.Battery.FuelUnits, Is.EqualTo(old-step.Fuel));
                Assert.That(s.Distance, Is.GreaterThan(step.Start));
            }
        }

        [Test]
        public void ACombatMoveAcrossTheGapIsDeniedBeforeSpendingFuel()
        {
            var s = new FirstMarchScenario(MarchChassis.Gravity,
                new FirstMarchRoad(MarchChassis.Gravity, ConvoyRoute.Rift));
            Assert.That(s.Preview(MarchOrder.Forward).Restriction, Is.EqualTo(MarchRestriction.Terrain));
            Assert.That(s.TryAdvance(1, MarchOrder.Forward), Is.True);
            Assert.That(s.Distance, Is.Zero);
            Assert.That(s.Battery.FuelUnits, Is.EqualTo(FirstMarchBattery.FuelCapacity));
        }
    }
}
