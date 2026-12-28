using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleAimForecastTests
    {
        private static readonly Guid SideId = new Guid("10000000-0000-0000-0000-000000000001");
        private static readonly Guid OtherSideId = new Guid("10000000-0000-0000-0000-000000000002");
        private static readonly Guid TargetId = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly BattleGeometry Geometry = new BattleGeometry(20m, 10m, BattleFacing.Right);
        private static readonly WeaponAccuracyProfile Accuracy = new WeaponAccuracyProfile(10m);
        private static readonly WeaponAimSector Forward = new WeaponAimSector(0m, 45m);
        private static readonly BattleAimTarget LocalTarget = BattleAimTarget.AtParticipant(TargetId, new BattlePosition(10m, 0m));

        [Test]
        public void UnknownContactCannotProduceForecastEvenWhenParticipantExists()
        {
            var actual = new BattleParticipant(TargetId, OtherSideId, "Hidden", new BattlePosition(100m, 0m), Geometry);
            Assert.That(LocalTarget.Resolve(new BattleSpace(new[] { actual })).IsSuccess, Is.True);
            var forecast = Forecast(Snapshot(), LocalTarget, targetTravel: 10d);
            Assert.That(forecast.IntelEstimate.Status, Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            AssertNoGeometry(forecast);
            Assert.That(forecast.EstimatedTargetTravelDistance, Is.Null);
        }

        [Test]
        public void LastKnownForecastDoesNotFollowUndisclosedMovement()
        {
            var contact = Contact();
            var intel = new BattleIntelSnapshot(SideId, 1, 2, new[] { contact });
            var before = Forecast(intel, LocalTarget);
            var actual = new BattleParticipant(TargetId, OtherSideId, "Target", contact.ObservedPosition, Geometry)
                .WithMovementLimits(new BattleMovementLimits(100m, 20m, 0m));
            var session = new BattleSession(new BattleSpace(new[] { actual }));
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            Assert.That(session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(TargetId, 30m) }).IsSuccess, Is.True);
            Assert.That(LocalTarget.Resolve(session.Space).BattlePoint, Is.EqualTo(new BattlePosition(130m, 0m)));
            var after = Forecast(intel, LocalTarget);
            Assert.That(after.IntelEstimate.Status, Is.EqualTo(BattleIntelAimStatus.LastKnownObservation));
            Assert.That(after.NominalAimPoint, Is.EqualTo(new BattlePosition(100m, 0m)));
            Assert.That(after.NominalDistance, Is.EqualTo(before.NominalDistance));
            Assert.That(after.IsWithinNominalRange, Is.True);
            Assert.That(after.IsTargetTravelUnknown, Is.True);
            Assert.That(after.EstimatedMaximumDeviationDegrees, Is.Null);
            Assert.That(after.StationaryTargetDeviationDegrees, Is.EqualTo(before.StationaryTargetDeviationDegrees));
        }

        [Test]
        public void ContactWithoutGeometryCannotProduceNominalCoordinates()
        {
            var contact = new BattleIntelContact(TargetId, new BattlePosition(100m, 0m), 1, 1);
            var forecast = Forecast(Snapshot(contact), LocalTarget);
            Assert.That(forecast.IntelEstimate.Status, Is.EqualTo(BattleIntelAimStatus.GeometryUnknown));
            AssertNoGeometry(forecast);
        }

        [TestCase(false, 99, false)]
        [TestCase(false, 100, true)]
        [TestCase(true, 99, false)]
        [TestCase(true, 100, true)]
        public void PointAndAreaUseSameNominalRangeAndSector(bool area, int range, bool inRange)
        {
            var point = new BattlePosition(80m, 60m);
            var target = area
                ? BattleAimTarget.AtWorldArea(new BattleBounds(point, new BattlePosition(90m, 70m)))
                : BattleAimTarget.AtWorldPoint(point);
            var forecast = new BattleAimForecast(Snapshot(), target, default, BattleFacing.Right,
                Accuracy, 1d, 0, 0d, deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, range),
                aimSector: Forward);
            Assert.That(forecast.IntelEstimate.Status, Is.EqualTo(BattleIntelAimStatus.WorldIntent));
            Assert.That(forecast.NominalAimPoint, Is.EqualTo(point));
            Assert.That(forecast.NominalDistance, Is.EqualTo(100d));
            Assert.That(forecast.IsWithinNominalRange, Is.EqualTo(inRange));
            Assert.That(forecast.IsWithinNominalSector, Is.True);
            Assert.That(forecast.IsDirectionDefined, Is.True);
        }

        [Test]
        public void NominalOnlyCheckMatchesForecastWithoutAccuracyInputs()
        {
            var launch = new BattlePosition(25m, 10m);
            var area = new BattleBounds(new BattlePosition(80m, 0m), new BattlePosition(120m, 20m));
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 55m);
            var nominal = BattleNominalAimAssessment.Assess(launch, null, area, BattleFacing.Right, delivery, Forward);
            var forecast = new BattleAimForecast(Snapshot(), BattleAimTarget.AtWorldArea(area), launch, BattleFacing.Right,
                null, null, null, 0d, deliveryProfile: delivery, aimSector: Forward);
            Assert.That(nominal.AimPoint, Is.EqualTo(new BattlePosition(80m, 10m)));
            Assert.That(nominal.Distance, Is.EqualTo(forecast.NominalDistance));
            Assert.That(nominal.MaximumRange, Is.EqualTo(55m));
            Assert.That(nominal.IsWithinRange, Is.EqualTo(forecast.IsWithinNominalRange));
            Assert.That(nominal.IsWithinRange, Is.True);
            Assert.That(nominal.IsWithinSector, Is.EqualTo(forecast.IsWithinNominalSector));
            Assert.That(nominal.IsWithinSector, Is.True);
            Assert.Throws<ArgumentException>(() => BattleNominalAimAssessment.Assess(launch, launch, area,
                BattleFacing.Right, delivery, Forward));
            Assert.Throws<ArgumentException>(() => BattleNominalAimAssessment.Assess(launch, null, null,
                BattleFacing.Right, delivery, Forward));
        }

        [TestCase(BattleFacing.Right, false)]
        [TestCase(BattleFacing.Left, true)]
        public void NominalSectorRespectsOwnHullFacing(BattleFacing facing, bool inSector)
        {
            var forecast = new BattleAimForecast(Snapshot(), BattleAimTarget.AtWorldPoint(new BattlePosition(-50m, 0m)),
                default, facing, Accuracy, 1d, 0, 0d, aimSector: Forward);
            Assert.That(forecast.IsWithinNominalSector, Is.EqualTo(inSector));
            Assert.That(forecast.IsWithinNominalRange, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TravelEstimateIsNotSilentlyReplacedWithZero(bool known)
        {
            double? travel = known ? 100d : (double?)null;
            var forecast = Forecast(Snapshot(Contact()), LocalTarget, targetTravel: travel);
            Assert.That(forecast.IntelEstimate.Status, Is.EqualTo(BattleIntelAimStatus.CurrentObservation));
            Assert.That(forecast.ObserverSideId, Is.EqualTo(SideId));
            Assert.That(forecast.TurnNumber, Is.EqualTo(1));
            Assert.That(forecast.ActionPhase, Is.EqualTo(1));
            Assert.That(forecast.EstimatedTargetTravelDistance, Is.EqualTo(travel));
            Assert.That(forecast.IsTargetTravelUnknown, Is.EqualTo(!known));
            Assert.That(forecast.StationaryTargetDeviationDegrees, Is.EqualTo(10m));
            decimal? expected = known ? 12.5m : (decimal?)null;
            Assert.That(forecast.EstimatedMaximumDeviationDegrees, Is.EqualTo(expected));
        }

        [Test]
        public void FixedWorldIntentIncludesOnlyOwnMovement()
        {
            var forecast = Forecast(Snapshot(), BattleAimTarget.AtWorldPoint(new BattlePosition(100m, 0m)),
                sourceTravel: 100d, targetTravel: 100d);
            Assert.That(forecast.EstimatedTargetTravelDistance, Is.Null);
            Assert.That(forecast.IsTargetTravelUnknown, Is.False);
            Assert.That(forecast.EstimatedMaximumDeviationDegrees, Is.EqualTo(12.5m));
        }

        [Test]
        public void MissingProfilesDoNotImplyPerfectAccuracyOrUnlimitedRange()
        {
            var forecast = new BattleAimForecast(Snapshot(), BattleAimTarget.AtWorldPoint(new BattlePosition(100m, 0m)),
                default, BattleFacing.Right, null, null, null, 0d);
            Assert.That(forecast.NominalDistance, Is.EqualTo(100d));
            Assert.That(forecast.IsWithinNominalRange, Is.Null);
            Assert.That(forecast.IsWithinNominalSector, Is.Null);
            Assert.That(forecast.StationaryTargetDeviationDegrees, Is.Null);
            Assert.That(forecast.EstimatedMaximumDeviationDegrees, Is.Null);
        }

        [Test]
        public void CoincidentNominalPointHasNoDirection()
        {
            var area = new BattleBounds(new BattlePosition(-1m, -1m), new BattlePosition(1m, 1m));
            var forecast = Forecast(Snapshot(), BattleAimTarget.AtWorldArea(area));
            Assert.That(forecast.NominalAimPoint, Is.EqualTo(default(BattlePosition)));
            Assert.That(forecast.NominalDistance, Is.Zero);
            Assert.That(forecast.IsDirectionDefined, Is.False);
            Assert.That(forecast.IsWithinNominalSector, Is.False);
        }

        [Test]
        public void RepeatedForecastsUseOnlyTheSuppliedSideSnapshot()
        {
            var intel = Snapshot(Contact());
            var other = new BattleIntelSnapshot(OtherSideId, 1, 1, Array.Empty<BattleIntelContact>());
            var first = Forecast(intel, LocalTarget, targetTravel: 0d);
            AssertNoGeometry(Forecast(other, LocalTarget));
            for (int i = 0; i < 10; i++)
            {
                var next = Forecast(intel, LocalTarget, targetTravel: 0d);
                Assert.That(next.NominalAimPoint, Is.EqualTo(first.NominalAimPoint));
                Assert.That(next.EstimatedMaximumDeviationDegrees, Is.EqualTo(first.EstimatedMaximumDeviationDegrees));
                Assert.That(next.IntelEstimate.Observation, Is.SameAs(first.IntelEstimate.Observation));
            }
            Assert.That(intel.Contacts.Count, Is.EqualTo(1));
        }

        private static BattleIntelContact Contact() => new BattleIntelContact(TargetId,
            new BattlePosition(100m, 0m), 1, 1, Geometry);

        private static BattleIntelSnapshot Snapshot(params BattleIntelContact[] contacts) =>
            new BattleIntelSnapshot(SideId, 1, 1, contacts);

        private static BattleAimForecast Forecast(BattleIntelSnapshot intel, BattleAimTarget target,
            double sourceTravel = 0d, double? targetTravel = null) =>
            new BattleAimForecast(intel, target, default, BattleFacing.Right, Accuracy, 1d, 0,
                sourceTravel, targetTravel, new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 100m), Forward);

        private static void AssertNoGeometry(BattleAimForecast forecast)
        {
            Assert.That(forecast.IntelEstimate.IsSuccess, Is.False);
            Assert.That(forecast.NominalAimPoint, Is.Null);
            Assert.That(forecast.NominalDistance, Is.Null);
            Assert.That(forecast.IsWithinNominalRange, Is.Null);
            Assert.That(forecast.IsWithinNominalSector, Is.Null);
            Assert.That(forecast.IsDirectionDefined, Is.False);
            Assert.That(forecast.StationaryTargetDeviationDegrees, Is.Null);
            Assert.That(forecast.EstimatedMaximumDeviationDegrees, Is.Null);
        }
    }
}
