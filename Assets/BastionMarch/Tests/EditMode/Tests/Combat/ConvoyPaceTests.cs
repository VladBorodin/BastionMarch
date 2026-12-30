using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    public sealed class ConvoyPaceTests
    {
        [Test]
        public void WalkerKeepsItsPayloadTerrainAndRoadRadiusBetweenTrackedAndWheeledCruise()
        {
            var b = FirstMarchBattery.Create(MarchChassis.Walking, convoy: true);
            _ = new FirstMarchCrew(b);
            var road = new ConvoySurvey(b, ConvoyRoute.Road);
            var quarry = new ConvoySurvey(b, ConvoyRoute.Quarry);
            var scree = new ConvoySurvey(b, ConvoyRoute.Scree);
            Assert.That(road.Speed, Is.EqualTo(8.53m));
            Assert.That(road.Speed, Is.GreaterThan(ConvoyMobility.Cruise(MarchChassis.Tracked))
                .And.LessThan(ConvoyMobility.Cruise(MarchChassis.Wheeled)));
            Assert.That(quarry.Speed, Is.EqualTo(7.7623m));
            Assert.That(scree.Speed, Is.EqualTo(7.2505m));
            Assert.That(road.Allowed && quarry.Allowed && scree.Allowed, Is.True);
            Assert.That(new ConvoySurvey(b, ConvoyRoute.Rift).Denial, Is.EqualTo(RouteDenial.Gap));
            Assert.That((road.LoadLimitKg, road.RoadRange), Is.EqualTo((270000, 882)));
            Assert.That((b.FuelPerDrive, road.FuelRate, b.WithdrawalFuelPerTurn), Is.EqualTo((48, 174, 52)));
            Assert.That((road.RouteFuel, quarry.RouteFuel, scree.RouteFuel), Is.EqualTo((7834, 8608, 9216)));
            Assert.That(Math.Abs(road.FuelRate / road.Speed - 102m / 5m), Is.LessThan(.002m));
            var gears = b.Drives.Select(d => d.Definition.GetFeatures<PropulsionFeatureDefinition>()
                .Single().RunningGear);
            Assert.That(gears.All(g => g.RoadSpeed == RoadSpeedClass.Intermediate
                && g.Terrain == TerrainCapability.Enhanced), Is.True);
        }

        [Test]
        public void RealMarchAndDuelPayForTheSameWalkerDriveAndUseItsNewSpeed()
        {
            var march = new FirstMarchScenario(MarchChassis.Walking, new FirstMarchRoad(_ => 0));
            for (int tick = 1; tick <= 9; tick++)
                Assert.That(march.TryAdvance(tick, MarchOrder.Forward), Is.True);
            Assert.That(march.Speed, Is.EqualTo(8.53m));
            int fuel = march.Battery.FuelUnits;
            decimal position = march.Distance;
            var step = march.Preview(MarchOrder.Forward);
            Assert.That((step.FinalSpeed, step.Fuel), Is.EqualTo((8.53m, 174)));
            Assert.That(march.TryAdvance(10, MarchOrder.Forward), Is.True);
            Assert.That((march.Distance - position, fuel - march.Battery.FuelUnits), Is.EqualTo((8.53m, 174)));

            decimal Move(MarchChassis chassis)
            {
                var duel = new DuelRange(chassis);
                decimal x = duel.West.Position.X;
                Assert.That(duel.Issue(null, 1, MarchOrder.Forward, DuelAim.Hold), Is.True);
                Assert.That(duel.Advance(duel.Time), Is.True);
                if (chassis == MarchChassis.Walking)
                    Assert.That(duel.West.Fuel, Is.EqualTo(FirstMarchBattery.FuelCapacity - 174));
                return duel.West.Position.X - x;
            }
            decimal walker = Move(MarchChassis.Walking);
            Assert.That(walker, Is.EqualTo(8.53m * .32m));
            Assert.That(walker, Is.GreaterThan(Move(MarchChassis.Tracked)).And.LessThan(Move(MarchChassis.Wheeled)));
        }

        [Test]
        public void FootPartyTakesNinetyFivePhasesToReachTheBankFromTheBenchAndKeepsItsPaceOnDeck()
        {
            var r = new RangeIntel(0, 3600, 1500, 2100, crossing: true);
            for (int tick = 1; tick <= 113; tick++)
            {
                var order = tick == 1 ? ScoutOrder.Send : ScoutOrder.Keep;
                var ours = new RangeIntelInput(1500, false, order, 2100, mission: EngineerMission.Foot);
                var theirs = new RangeIntelInput(2100, false, order, 1500, mission: EngineerMission.Foot);
                Assert.That(r.Advance(tick, ours, theirs, turn: 1 + (tick - 1) / 12,
                    phase: 1 + (tick - 1) % 12), Is.True);
                decimal x = tick <= 95 ? Math.Min(1783m, 1500m + tick * 3m)
                    : 1783m + Math.Max(0, tick - 101) * 3m;
                Assert.That(r.West.PatrolX, Is.EqualTo(x));
                Assert.That(r.East.PatrolX, Is.EqualTo(3600m - x));
                Assert.That(r.West.BridgeKnown, Is.EqualTo(tick >= 101));
                Assert.That(r.East.BridgeKnown, Is.EqualTo(tick >= 101));
            }
        }
    }
}
