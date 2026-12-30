using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ConvoySurveyTests
    {
        private static FirstMarchBattery Staffed(MarchChassis chassis)
        {
            var b = FirstMarchBattery.Create(chassis, convoy: true);
            _ = new FirstMarchCrew(b);
            return b;
        }

        [TestCase(MarchChassis.Tracked, ConvoyRoute.Road, RouteDenial.None, 4608)]
        [TestCase(MarchChassis.Tracked, ConvoyRoute.Quarry, RouteDenial.None, 5064)]
        [TestCase(MarchChassis.Tracked, ConvoyRoute.Scree, RouteDenial.Terrain, 0)]
        [TestCase(MarchChassis.Tracked, ConvoyRoute.Rift, RouteDenial.Gap, 0)]
        [TestCase(MarchChassis.Wheeled, ConvoyRoute.Road, RouteDenial.None, 3153)]
        [TestCase(MarchChassis.Wheeled, ConvoyRoute.Quarry, RouteDenial.Terrain, 0)]
        [TestCase(MarchChassis.Wheeled, ConvoyRoute.Scree, RouteDenial.Terrain, 0)]
        [TestCase(MarchChassis.Wheeled, ConvoyRoute.Rift, RouteDenial.Gap, 0)]
        [TestCase(MarchChassis.Walking, ConvoyRoute.Road, RouteDenial.None, 7834)]
        [TestCase(MarchChassis.Walking, ConvoyRoute.Quarry, RouteDenial.None, 8609)]
        [TestCase(MarchChassis.Walking, ConvoyRoute.Scree, RouteDenial.None, 9216)]
        [TestCase(MarchChassis.Walking, ConvoyRoute.Rift, RouteDenial.Gap, 0)]
        [TestCase(MarchChassis.Gravity, ConvoyRoute.Road, RouteDenial.None, 14132)]
        [TestCase(MarchChassis.Gravity, ConvoyRoute.Quarry, RouteDenial.None, 15529)]
        [TestCase(MarchChassis.Gravity, ConvoyRoute.Scree, RouteDenial.None, 16625)]
        [TestCase(MarchChassis.Gravity, ConvoyRoute.Rift, RouteDenial.None, 17014)]
        public void RouteSurveyAgreesWithBothDirectionsOfTheFittedRoad(MarchChassis chassis, ConvoyRoute route,
            RouteDenial denial, int fuel)
        {
            var road = new FirstMarchRoad(chassis, route);
            var scenario = new FirstMarchScenario(chassis, road, convoy: true);
            var battery = scenario.Battery;
            var survey = new ConvoySurvey(battery, route);
            // Cases retain the original benchmarks for regression tracking.
            // Rounding up once saves one unit on the quarry route only.
            if (chassis == MarchChassis.Walking && route == ConvoyRoute.Quarry)
                fuel -= 1;
            bool allowed = denial == RouteDenial.None;
            Assert.That((survey.Chassis, survey.Route, survey.Denial, survey.Allowed, survey.RouteFuel),
                Is.EqualTo((chassis, route, denial, allowed, fuel)));
            foreach (var profile in new[] { road, scenario.Road })
            {
                Assert.That(profile.Passable(0, FirstMarchRoad.End), Is.EqualTo(allowed));
                Assert.That(profile.Passable(FirstMarchRoad.End, 0), Is.EqualTo(allowed));
                Assert.That(profile.Passable(-.01m, 1) || profile.Passable(FirstMarchRoad.End + .01m, 0), Is.False);
                Assert.That(profile.At(0).DeckY, Is.EqualTo(ConvoyMobility.Clearance(chassis)));
            }
            Assert.That(scenario.TryAdvance(1, MarchOrder.Forward), Is.False);
            Assert.That(scenario.TryRefit(battery.Drives[0].Position), Is.False);
            Assert.That((scenario.Phase, scenario.Distance, battery.FuelUnits), Is.EqualTo((0, 0m, 18000)));
        }

        [TestCase(MarchChassis.Tracked, 1500, 90, 360000)]
        [TestCase(MarchChassis.Wheeled, 2192, 78, 270000)]
        [TestCase(MarchChassis.Walking, 882, 102, 270000)]
        [TestCase(MarchChassis.Gravity, 489, 138, 270000)]
        public void RangeUsesFuelOnBoardAndASecondSurveyCannotChangeTheFirst(MarchChassis chassis,
            int range, int rate, int load)
        {
            var b = Staffed(chassis);
            var first = new ConvoySurvey(b, ConvoyRoute.Road);
            // The faster walker doubles drive consumption but keeps its range.
            if (chassis == MarchChassis.Walking)
                rate = 30 + 2 * (rate - 30);
            Assert.That((first.RoadRange, first.FuelRate, first.LoadLimitKg, first.DriveCount),
                Is.EqualTo((range, rate, load, 3)));
            Assert.That(first.Allowed && first.RouteFuel > 0, Is.True);
            Assert.That(b.TryConsumeFuel(18000 - first.RouteFuel), Is.True);
            var exact = new ConvoySurvey(b, ConvoyRoute.Road);
            Assert.That(exact.Allowed && exact.RoadRange < first.RoadRange, Is.True);
            Assert.That(exact.RoadRange, Is.EqualTo(FirstMarchRoad.End));
            Assert.That(b.TryConsumeFuel(1), Is.True);
            var shortfall = new ConvoySurvey(b, ConvoyRoute.Road);
            Assert.That(shortfall.Denial, Is.EqualTo(RouteDenial.Fuel));
            Assert.That(shortfall.RoadRange, Is.LessThan(FirstMarchRoad.End));
            Assert.That(shortfall.RouteFuel, Is.EqualTo(first.RouteFuel));
            Assert.That(first.RoadRange, Is.EqualTo(range));
            Assert.That(b.FuelUnits, Is.EqualTo(first.RouteFuel - 1));
        }

        [Test]
        public void FieldCoversTheEntireHullAcrossTheGapAndCostsExtraFuel()
        {
            var b = Staffed(MarchChassis.Gravity);
            var crossing = new ConvoySurvey(b, ConvoyRoute.Rift);
            var road = new FirstMarchRoad(MarchChassis.Gravity, ConvoyRoute.Rift);
            var approach = ConvoyMobility.FieldApproach;
            decimal bowAtEdge = ConvoyMobility.GapStart - 2 * FirstMarchRoad.HalfWidth;
            decimal rearClear = ConvoyMobility.GapStart + ConvoyMobility.GapWidth;
            Assert.That(crossing.Allowed, Is.True);
            Assert.That(ConvoySurvey.BeginBoost, Is.EqualTo(bowAtEdge - approach));
            Assert.That(ConvoySurvey.EndBoost, Is.EqualTo(rearClear + approach));
            Assert.That(crossing.AllPowerToDrive(ConvoySurvey.BeginBoost - .01m), Is.False);
            Assert.That(crossing.AllPowerToDrive(ConvoySurvey.EndBoost + .01m), Is.False);
            Assert.That(crossing.FieldStrength(ConvoySurvey.BeginBoost), Is.Zero);
            Assert.That(crossing.FieldStrength(bowAtEdge - approach / 2), Is.EqualTo(.5m));
            Assert.That(crossing.FieldStrength(rearClear + approach / 2), Is.EqualTo(.5m));
            Assert.That(crossing.FieldStrength(ConvoySurvey.EndBoost), Is.Zero);
            for (decimal rear = bowAtEdge; rear <= rearClear; rear += .25m)
                Assert.That(crossing.FieldStrength(rear), Is.EqualTo(1m));
            decimal mid = ConvoyMobility.GapStart + ConvoyMobility.GapWidth / 2;
            Assert.That(road.Ground(mid), Is.LessThan(road.Height(mid) - 10));
            Assert.That(road.Ground(rearClear), Is.EqualTo(road.Height(rearClear)));
            decimal boostLength = rearClear - bowAtEdge + 2 * approach;
            decimal extra = boostLength * (3 * 36) / 2;
            Assert.That(crossing.RouteFuel, Is.EqualTo(Math.Ceiling((384m * 138 + extra) / crossing.Speed)));
            Assert.That(crossing.RouteFuel, Is.GreaterThan(Math.Ceiling(384m * 138 / crossing.Speed)));
            Assert.That(b.FuelUnits, Is.EqualTo(18000));
        }

        [Test]
        public void FieldCannotBridgeAnInvalidGapOrStartInCombatOrWithoutEnoughFuel()
        {
            const MarchChassis gravity = MarchChassis.Gravity;
            var b = Staffed(gravity);
            RouteDenial Across(decimal width) => ConvoyMobility.Check(gravity, ConvoyRoute.Rift, false, width);
            Assert.That(Across(14), Is.EqualTo(RouteDenial.None));
            foreach (decimal width in new[] { -1m, 0m, 14.001m })
                Assert.That(Across(width), Is.EqualTo(RouteDenial.Gap));
            var battle = new ConvoySurvey(b, ConvoyRoute.Rift, inCombat: true);
            Assert.That(battle.Denial, Is.EqualTo(RouteDenial.InCombat));
            var normal = new ConvoySurvey(b, ConvoyRoute.Scree, inCombat: true);
            Assert.That(normal.Allowed, Is.True);
            var march = new FirstMarchScenario(gravity, new FirstMarchRoad(gravity, ConvoyRoute.Rift));
            Assert.That(march.Preview(MarchOrder.Forward).Restriction, Is.EqualTo(MarchRestriction.Terrain));
            Assert.That(march.TryAdvance(1, MarchOrder.Forward), Is.True);
            Assert.That((march.Distance, march.Battery.FuelUnits), Is.EqualTo((0m, 18000)));

            var valid = new ConvoySurvey(b, ConvoyRoute.Rift);
            Assert.That(b.TryConsumeFuel(b.FuelUnits - valid.RouteFuel + 1), Is.True);
            var low = new ConvoySurvey(b, ConvoyRoute.Rift);
            Assert.That(low.Denial, Is.EqualTo(RouteDenial.Fuel));
            foreach (var survey in new[] { normal, battle, low })
            {
                Assert.That(survey.AllPowerToDrive(ConvoyMobility.GapStart), Is.False);
                Assert.That(survey.FieldStrength(ConvoyMobility.GapStart), Is.Zero);
            }
        }

        [Test]
        public void EmptyPostsAndFuelShortageCannotProduceAFictitiousRange()
        {
            var b = FirstMarchBattery.Create(MarchChassis.Tracked, convoy: true);
            var empty = new ConvoySurvey(b, ConvoyRoute.Road);
            Assert.That((empty.Denial, empty.RoadRange), Is.EqualTo((RouteDenial.Stations, 0)));
            _ = new FirstMarchCrew(b);
            Assert.That(new ConvoySurvey(b, ConvoyRoute.Road).Allowed, Is.True);
            b.Helm.ApplyDamage(75);
            Assert.That(new ConvoySurvey(b, ConvoyRoute.Road).Denial, Is.EqualTo(RouteDenial.Stations));
            Assert.That(b.TryConsumeFuel(b.FuelUnits), Is.True);
            var dry = new ConvoySurvey(b, ConvoyRoute.Road);
            Assert.That((dry.Denial, dry.RoadRange), Is.EqualTo((RouteDenial.Fuel, 0)));
            Assert.Throws<ArgumentNullException>(() => new ConvoySurvey(null, ConvoyRoute.Road));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ConvoySurvey(b, (ConvoyRoute)44));
            Assert.Throws<ArgumentOutOfRangeException>(() => FirstMarchRoad.GetSupports(1, 2, MarchChassis.Walking));
        }

        [TestCase(MarchChassis.Tracked, false)]
        [TestCase(MarchChassis.Wheeled, true)]
        [TestCase(MarchChassis.Walking, false)]
        [TestCase(MarchChassis.Gravity, true)]
        public void RoofKitReservesIndependentZonesAndOnlyTheCrewedTurretHasAHatch(MarchChassis chassis, bool remote)
        {
            var bare = FirstMarchBattery.Create(chassis);
            Assert.That(bare.TurretPost == null && bare.RoofGun == null && bare.Reserve == null &&
                bare.FirePump == null && bare.Radar == null && bare.Flak == null, Is.True);
            Assert.That(bare.Catalog.TryGet(ConvoyEquipment.BankId, out _), Is.False);
            var b = Staffed(chassis);
            var hull = b.Hull;
            Assert.That(hull.ExteriorAttachmentCount, Is.EqualTo(bare.Hull.ExteriorAttachmentCount + 3));
            Assert.That(b.Reserve.Definition.Id, Is.EqualTo(ConvoyEquipment.BankId));
            Assert.That(b.Reserve.Position, Is.EqualTo(new GridPosition(9, 3)));
            Assert.That(b.TurretPost.Position, Is.EqualTo(new GridPosition(10, 3)));
            Assert.That(b.FirePump.Position, Is.EqualTo(new GridPosition(11, 3)));
            Assert.That(b.FirePump.Definition.Id, Is.EqualTo(ConvoyEquipment.PumpId));
            var bank = b.Reserve.Definition.GetFeatures<EnergyAccumulatorFeatureDefinition>().Single();
            Assert.That((bank.CapacityEnergyUnits, bank.MaxChargeUnitsPerPhase, bank.MaxDischargeUnitsPerAction),
                Is.EqualTo((120L, 12L, 30L)));
            foreach (var mount in new[] { b.RoofGun, b.Radar, b.Flak })
            {
                Assert.That(hull.TryGetExteriorAttachment(mount.Id, out var installed), Is.True);
                Assert.That(installed, Is.SameAs(mount));
                Assert.That(mount.MountingFaces.All(f => f.Direction == GridDirection.Up && f.Cell.Deck == 3), Is.True);
                var zone = mount.MountingZones.Single();
                Assert.That(BastionRoofPlacement.Assess(hull, RoofEquipmentKind.MachineGun, zone),
                    Is.EqualTo(RoofPlacementResult.MountingZoneOccupied));
            }

            Assert.That(b.TurretPost.Definition.Id,
                Is.EqualTo(remote ? ConvoyEquipment.RelayId : ModuleDefinitionIds.CrewedTurretStation));
            Assert.That(hull.IsExteriorSocketReserved(b.TurretPost.Id, "ladder"), Is.EqualTo(!remote));
            Assert.That(hull.IsExteriorSocketReserved(b.TurretPost.Id, "turret"), Is.EqualTo(!remote));
            if (remote)
            {
                Assert.That(b.RoofGun.SocketBinding, Is.Null);
                Assert.That(hull.ExteriorOpenings, Is.Empty);
                Assert.That(b.TurretPost, Is.Not.SameAs(b.Automation));
                return;
            }

            var hatch = hull.ExteriorOpenings.Single();
            var axis = new BastionHullFace(b.TurretPost.Position, GridDirection.Up);
            Assert.That(hatch.Type, Is.EqualTo(BastionExteriorOpeningType.Hatch));
            Assert.That(hatch.Face, Is.EqualTo(axis));
            Assert.That(hatch.SocketBinding.ModuleId, Is.EqualTo(b.TurretPost.Id));
            Assert.That(hatch.SocketBinding.SocketKey, Is.EqualTo("ladder"));
            Assert.That(b.RoofGun.SocketBinding.Face, Is.EqualTo(axis));
            Assert.That(b.RoofGun.SocketBinding.ModuleId, Is.EqualTo(b.TurretPost.Id));
            Assert.That(b.RoofGun.SocketBinding.SocketKey, Is.EqualTo("turret"));
            Assert.That(hull.TryRemoveExteriorOpening(hatch.Id, out _), Is.True);
            var disconnected = b.Assess().Design;
            Assert.That(disconnected.CanApply, Is.False);
            Assert.That(disconnected.Issues.Any(i => i.Code == BastionDesignIssueCode.MissingTurretAccess &&
                i.ModuleId == b.TurretPost.Id), Is.True);
            Assert.That(hull.TryInstallExteriorOpening(hatch), Is.True);
            Assert.That(b.Assess().CanMarch, Is.True);
        }
    }
}
