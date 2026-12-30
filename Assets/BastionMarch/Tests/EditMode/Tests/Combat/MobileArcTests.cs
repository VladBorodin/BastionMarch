using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class MobileArcTests
    {
        [TestCase(RangeWeather.Calm, 0, 100, 130)]
        [TestCase(RangeWeather.EastWind, 35, 125, 130)]
        [TestCase(RangeWeather.WestWind, -35, 125, 130)]
        [TestCase(RangeWeather.Rain, 0, 175, 95)]
        public void WeatherDefinesIndependentDriftSpreadAndVision(RangeWeather weather,
            int acceleration, int spread, int sight)
        {
            Assert.That(GunneryWeather.Acceleration(weather), Is.EqualTo(acceleration/100m));
            Assert.That(GunneryWeather.Dispersion(weather), Is.EqualTo(spread/100m));
            Assert.That(GunneryWeather.Sight(weather), Is.EqualTo(sight));
        }

        [Test]
        public void BadWeatherGeometryAndUnsupportedElevationsAreRejected()
        {
            const RangeWeather invalid = (RangeWeather)77;
            Assert.Throws<ArgumentOutOfRangeException>(() => GunneryWeather.Acceleration(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => GunneryWeather.Dispersion(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => GunneryWeather.Sight(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GunneryArc(360, false, 3000, 50, invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GunneryArc(360, false, 3000, 45));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GunneryArc(23, false, 3000, 50));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GunneryArc(3577, true, 0, 50));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GunneryArc(360, false, 3601, 50));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GunneryArc(360, true, -1, 50));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GunneryArc(360, true, 365, 50));

            var arc = new GunneryArc(360, false, 3000, 50);
            var mask = new BastionHullMask(16, 4);
            Assert.Throws<ArgumentNullException>(() => arc.TryHullContact(null, 0, 2700, 2700, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => arc.TryHullContact(mask,-1, 2700, 2700, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => arc.TryHullContact(mask, 2, 3576, 3577, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => arc.TryHullContact(mask, 2, 20, 25, out _, out _));
        }

        [TestCase(38, false)]
        [TestCase(50, true)]
        [TestCase(65, false)]
        public void WindRespectsBarrelElevationAndActsInWorldCoordinates(int elevation, bool east)
        {
            decimal center = east ? 3240 : 360, aim = east ? 100 : 3500;
            var calm = new GunneryArc(center, east, aim, elevation);
            var rain = new GunneryArc(center, east, aim, elevation, RangeWeather.Rain);
            var right = new GunneryArc(center, east, aim, elevation, RangeWeather.EastWind);
            var left = new GunneryArc(center, east, aim, elevation, RangeWeather.WestWind);
            decimal t = (aim-calm.Muzzle.X)/calm.SpeedX;
            Assert.That(calm.At(t).Y, Is.EqualTo(GunneryArc.AimHeight).Within(.00001m));
            Assert.That(right.Charge, Is.EqualTo(calm.Charge));
            Assert.That(right.SpeedY, Is.EqualTo(calm.SpeedY));
            Assert.That(right.VelocityXAt(0), Is.EqualTo(calm.SpeedX));
            double angle = Math.Atan2((double)right.SpeedY, Math.Abs((double)right.SpeedX))*180/Math.PI;
            Assert.That(angle, Is.EqualTo(elevation).Within(.00001));
            decimal pivot = center+(east ? -1 : 1)*(GunneryArc.AxisX-24);
            decimal slope = (right.Muzzle.Y-GunneryArc.Deck-GunneryArc.AxisY)/(right.Muzzle.X-pivot);
            Assert.That(right.SpeedY/right.SpeedX, Is.EqualTo(slope).Within(.00001m));
            Assert.That(rain.At(t), Is.EqualTo(calm.At(t)));
            Assert.That(right.At(t).X, Is.EqualTo(aim+.35m*t*t/2).Within(.00001m));
            Assert.That(left.At(t).X, Is.EqualTo(aim-.35m*t*t/2).Within(.00001m));
            Assert.That(left.At(t).Y, Is.EqualTo(right.At(t).Y));
            Assert.That(right.VelocityXAt(t), Is.EqualTo(calm.SpeedX+.35m*t));
            Assert.That(left.VelocityXAt(t), Is.EqualTo(calm.SpeedX-.35m*t));
            Assert.That(left.Duration, Is.EqualTo(right.Duration));
        }

        [Test]
        public void MapBoundariesDoNotTeleportTheImpactAndTheGapHasGroundLevel()
        {
            var right = new GunneryArc(24, false, 3600, 65, RangeWeather.EastWind);
            var left = new GunneryArc(3576, true, 0, 65, RangeWeather.WestWind);
            Assert.That(right.Endpoint, Is.GreaterThan(3600));
            Assert.That(left.Endpoint, Is.LessThan(0));
            Assert.That(right.Endpoint+left.Endpoint, Is.EqualTo(3600).Within(.00001m));
            Assert.That(left.At(left.Duration+1).Y, Is.Zero);
            Assert.That(left.VelocityXAt(left.Duration+1), Is.EqualTo(left.VelocityXAt(left.Duration)));
            var gap = new GunneryArc(360, false, 1790, 50);
            Assert.That(gap.Endpoint, Is.InRange(1786m,1814m));
            Assert.That(gap.At(gap.Duration).Y, Is.Zero);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void OneCellCanCrossTheShotEvenWhenNeitherFrozenEndpointWouldBeHit(bool east, bool reverse)
        {
            decimal X(decimal x) => east ? 3600-x : x;
            var arc = new GunneryArc(X(360), east, X(3050), 50,
                east ? RangeWeather.WestWind : RangeWeather.EastWind);
            var mask = new BastionHullMask(1,1);
            decimal from = X(reverse ? 3082 : 3089), to = X(reverse ? 3092 : 3079);
            const int age = 13;
            Assert.That(arc.TryHullContact(mask, age, from, from, out _, out _), Is.False);
            Assert.That(arc.TryHullContact(mask, age, to, to, out _, out _), Is.False);
            Assert.That(arc.TryHullContact(mask, age-1, from, from, out _, out _), Is.False);
            Assert.That(arc.TryHullContact(mask, age, from, to, out var time, out var face), Is.True);
            Assert.That(face.Direction, Is.EqualTo(GridDirection.Up));
            Assert.That(arc.At(time).Y, Is.EqualTo(GunneryArc.Deck+2).Within(.00001m));
            decimal center = from+(to-from)*(time-age);
            Assert.That(arc.At(time).X, Is.InRange(center-1.5m, center+1.5m));
            Assert.That(time, Is.InRange(13.35m,13.36m));
            Assert.That(arc.TryHullContact(mask, age+1, to, to, out _, out _), Is.False);
        }

        [TestCase(RangeWeather.Calm, 2822, false)]
        [TestCase(RangeWeather.EastWind, 2850, false)]
        [TestCase(RangeWeather.WestWind, 2793, false)]
        [TestCase(RangeWeather.WestWind, 2850, true)]
        public void VerticalPlateIsIntersectedAtItsPositionAtTheInstantOfContact(
            RangeWeather weather, int start, bool east)
        {
            decimal X(decimal x) => east ? 3600-x : x;
            var arc = new GunneryArc(X(360), east, X(2800), 50, weather);
            var hull = new GunneryRange(true, 24).Own.Equipment.Hull.HullMask;
            Assert.That(arc.TryHullContact(hull, 12, X(start), X(start+10), out var t, out var face), Is.True);
            Assert.That(face, Is.EqualTo(new BastionHullFace(new GridPosition(15,0), GridDirection.Right)));
            Assert.That(hull.IsExteriorFace(face), Is.True);
            Assert.That(arc.At(t).X, Is.EqualTo(X(start+10*(t-12)-24)).Within(.00001m));
            Assert.That(arc.At(t).Y, Is.InRange(GunneryArc.Deck,GunneryArc.Deck+2));
        }

        [Test]
        public void StepInTheRoofLetsAShellDescendToTheFirstActualPlate()
        {
            var arc = new GunneryArc(360, false, 2800, 50);
            var hull = new GunneryRange(true, 24).Own.Equipment.Hull.HullMask;
            Assert.That(arc.TryHullContact(new BastionHullMask(16,4), 12, 2814, 2814,
                out var boxTime, out _), Is.True);
            Assert.That(arc.TryHullContact(hull, 12, 2814, 2814, out var t, out var face), Is.True);
            Assert.That(t, Is.GreaterThan(boxTime));
            Assert.That(face, Is.EqualTo(new BastionHullFace(new GridPosition(12,2), GridDirection.Up)));
            Assert.That(arc.At(t).Y, Is.EqualTo(GunneryArc.Deck+6).Within(.00001m));
        }

        [TestCase(3240, false, true)]
        [TestCase(3240, true, false)]
        [TestCase(3160, true, true)]
        public void OnlyTheRouteAfterLaunchDeterminesWhetherTheBatteryIsStillUnderTheShell(
            int aim, bool moveAfterLaunch, bool expectedHit)
        {
            var range = new GunneryRange(true, 24, mobile:true);
            Assert.That(range.Issue(null, 3, new GunneryOrder(aim)), Is.True);
            while (range.Resolving) Assert.That(range.Advance(range.Time), Is.True);
            var arc = range.Last.Flights.Single().Arc;
            int launch = range.Tick;
            Assert.That(range.IdentifiedX, Is.EqualTo(3240));
            Assert.That(range.SetMovingTarget(range.Time, moveAfterLaunch), Is.True);
            foreach (int duration in new[] { 12, 6 })
            {
                Assert.That(range.Issue(range.Time, duration, new GunneryOrder(0, fire:false)), Is.True);
                while (range.Resolving)
                {
                    var token = range.Time;
                    Assert.That(range.Advance(token), Is.True);
                    Assert.That(range.Advance(token), Is.False);
                }
            }
            Assert.That(range.Own.Shots, Is.EqualTo(1));
            var report = range.Journal.Single(entry => entry.Events.Count > 0);
            var impact = report.Events.Single();
            Assert.That(impact.Strike.Hit, Is.EqualTo(expectedHit));
            var t = report.Tick-launch+impact.Time;
            Assert.That(impact.Strike.Point, Is.EqualTo(arc.At(t)));
            if (expectedHit) Assert.That(t, Is.LessThan(arc.Duration));
            else Assert.That(t, Is.EqualTo(arc.Duration));
        }

        [Test]
        public void ForecastAndLaterWeatherOrdersCannotRetargetAShellAlreadyInFlight()
        {
            var range = new GunneryRange(true, 24, mobile:true);
            var order = new GunneryOrder(3150);
            Assert.That(range.SetWeather(null, (RangeWeather)9), Is.False);
            Assert.That(range.SetWeather(null, RangeWeather.EastWind), Is.True);
            Assert.That(range.TryForecast(order, out var predicted), Is.True);
            Assert.That(predicted.Wind, Is.EqualTo(.35m));
            Assert.That(range.Own.Shots, Is.Zero);
            Assert.That(range.Issue(null, 3, order), Is.True);
            Assert.That(range.SetWeather(range.Time, RangeWeather.Rain), Is.False);
            while (range.Resolving) Assert.That(range.Advance(range.Time), Is.True);
            var shot = range.Last.Flights.Single().Arc;
            Assert.That(shot.Weather, Is.EqualTo(predicted.Weather));
            Assert.That(range.SetWeather(range.Time, RangeWeather.WestWind), Is.True);
            Assert.That(range.TryForecast(order, out var revised), Is.True);
            Assert.That(revised.Endpoint, Is.LessThan(predicted.Endpoint));
            Assert.That(range.Issue(range.Time, 5, order), Is.True);
            while (range.Resolving) Assert.That(range.Advance(range.Time), Is.True);
            Assert.That(range.Last.Flights.Count, Is.EqualTo(2));
            Assert.That(range.Last.Flights.First().Arc, Is.EqualTo(shot));
            Assert.That(range.Last.Flights.Last().Arc.Wind, Is.EqualTo(-.35m));
        }
    }
}
