using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattlePlaneIsolationTests
    {
        private static BattleParticipant ArmoredHull(int plane, BattleFacing facing = BattleFacing.Left)
        {
            var hull = FirePhaseScenario.CreateShooter(Guid.NewGuid(), 300m, facing).Participant.WithPlane(plane);
            Assert.That(hull.Bastion.TryConfigureBaseArmor(
                new ArmorLayerDefinition("test.plane", 100L, 5L, 5L, 1)), Is.True);
            return hull;
        }

        private static FirePhaseScenario CreateRange(WeaponDeliveryProfile profile, WeaponImpactProfile impact,
            bool reverse = false)
        {
            var scenario = new FirePhaseScenario();
            scenario.First = FirePhaseScenario.CreateShooter(scenario.First.Participant.Id,
                reverse ? 500m : 100m, reverse ? BattleFacing.Left : BattleFacing.Right,
                deliveryProfile: profile, impactProfile: impact, accuracyProfile: new WeaponAccuracyProfile(0m),
                exteriorWeapon: true);
            return scenario;
        }

        [Test]
        public void PlaneZeroIsTheDefaultAndNegativePlanesAreRejected()
        {
            var participant = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "External", default);
            var point = new BattlePosition(1m, 1m);
            var area = new BattleBounds(default, point);
            Assert.That(participant.WithPlane(1).Plane, Is.EqualTo(1));
            Assert.That(participant.Plane, Is.Zero);
            Assert.That(BattleAimTarget.AtWorldPoint(point).HasSameIntent(BattleAimTarget.AtWorldPoint(point, 0)), Is.True);
            Assert.That(BattleAimTarget.AtWorldArea(area).HasSameIntent(BattleAimTarget.AtWorldArea(area, 0)), Is.True);
            Assert.That(BattleAimTarget.AtWorldArea(area).HasSameIntent(BattleAimTarget.AtWorldArea(area, 1)), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => participant.WithPlane(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => BattleAimTarget.AtWorldPoint(point, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => BattleAimTarget.AtWorldArea(area, -1));
        }

        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(3, false)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        [TestCase(3, true)]
        public void OnlyTheSelectedPlaneTakesDamageAtCoincidentPositions(int selected, bool reverse)
        {
            var scenario = reverse
                ? CreateRange(new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 193m),
                    new WeaponImpactProfile(5L, 0L, 0L), true)
                : CreateRange(new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 193m),
                    new WeaponImpactProfile(0L, 0L, 5L));
            var hulls = Enumerable.Range(1, 3).Select(plane =>
                ArmoredHull(plane, reverse ? BattleFacing.Right : BattleFacing.Left)).ToArray();
            scenario.Second.Participant = hulls[0];
            scenario.Target = hulls[1];
            scenario.StartPlanning(additionalParticipant: hulls[2]);
            var target = hulls.Single(item => item.Plane == selected);
            var aim = BattleAimTarget.AtParticipant(target.Id, new BattlePosition(36m, 5m));
            scenario.ConfirmFire(scenario.Entry(scenario.First, scenario.Order(scenario.First, aim: aim)));
            scenario.OpenBudgets();

            var phase = scenario.ResolveFire(scenario.ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var shot = phase.FireExecutions.Single();
            Assert.That(shot.TargetPlane, Is.EqualTo(selected));
            Assert.That(shot.Action.EnergySpent, Is.EqualTo(100L));
            var envelope = phase.EnvelopeContacts.Single();
            Assert.That(envelope.SourceContacts.Status, Is.EqualTo(BattleSourceContactStatus.Assessed));
            Assert.That(envelope.Contacts.Single(item => !item.IsSource).ParticipantId, Is.EqualTo(target.Id));
            var impact = phase.DeliveryImpactResolutions.Single();
            var hit = impact.DirectedPath.Entries.Single().Armor;
            Assert.That(hit.ParticipantId, Is.EqualTo(target.Id));
            foreach (var hull in hulls)
            {
                Assert.That(hull.Bastion.TryGetBaseArmor(hit.ExteriorFace.Value, out var armor), Is.True);
                Assert.That(armor.CurrentIntegrity, Is.EqualTo(hull.Id == target.Id ? 95L : 100L));
            }
        }

        [Test]
        public void DepartedMovingTargetDoesNotRetargetAnInFlightRoundToTheOtherPlane()
        {
            var scenario = CreateRange(new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 220m, 110m),
                new WeaponImpactProfile(5L, 0L, 0L));
            scenario.Second.Participant = ArmoredHull(0);
            scenario.Target = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Departing",
                new BattlePosition(290m, 0m), new BattleGeometry(20m, 10m, BattleFacing.Right))
                .WithPlane(2).WithMovementLimits(new BattleMovementLimits(10m, 0m, 0m));
            scenario.StartPlanning();
            scenario.ConfirmFire(scenario.Entry(scenario.First));
            scenario.OpenBudgets();
            var battle = scenario.Battle;
            var phase = battle.TryResolveSpatialPhaseWithFire(battle.CurrentTime,
                new[] { new BattleMoveRequest(scenario.Target.Id, 10m) }, Array.Empty<BattleParticipant>(),
                new[] { scenario.Target.Id }, Array.Empty<BattleBrigadeTransferRequest>(),
                Array.Empty<BattleExternalEncounterRequest>(), scenario.ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(battle.Space.TryGetParticipant(scenario.Target.Id, out _), Is.False);
            var launch = phase.FireExecutions.Single();
            Assert.That(launch.TargetPlane, Is.EqualTo(2));
            Assert.That(launch.Spatial.NominalAimPoint, Is.EqualTo(new BattlePosition(295m, 5m)));
            var pending = battle.ActiveDirectFlights.Single();

            var next = scenario.ResolveFire();
            Assert.That(next.IsSuccess, Is.True);
            var final = next.DirectFlightSteps.Single();
            Assert.That(final.Before, Is.SameAs(pending));
            Assert.That(final.Launch, Is.SameAs(launch));
            Assert.That(final.After.IsExhausted, Is.True);
            Assert.That(final.ImpactResolution.Order.Geometry.Contacts, Is.Empty);
            Assert.That(battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InterveningHullStillBlocksFireOnTheSamePlane(bool worldArea)
        {
            var scenario = CreateRange(new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 260m),
                new WeaponImpactProfile(0L, 0L, 5L));
            var hull = scenario.Second.Participant = ArmoredHull(3);
            // The blocker spans X = 280..320. Leave a gap before the intended target (335..355).
            scenario.Target = new BattleParticipant(Guid.NewGuid(), hull.SideId, "Behind hull",
                new BattlePosition(345m, 0m), new BattleGeometry(20m, 10m, BattleFacing.Right)).WithPlane(3);
            var unknown = new BattleParticipant(Guid.NewGuid(), hull.SideId, "No geometry", default).WithPlane(2);
            scenario.StartPlanning(additionalParticipant: unknown);
            var area = new BattleBounds(new BattlePosition(340m, 4m), new BattlePosition(341m, 5m));
            var aim = worldArea ? BattleAimTarget.AtWorldArea(area, 3) :
                BattleAimTarget.AtParticipant(scenario.Target.Id, new BattlePosition(5m, 5m));
            scenario.ConfirmFire(scenario.Entry(scenario.First, scenario.Order(scenario.First, aim: aim)));
            scenario.OpenBudgets();
            var phase = scenario.ResolveFire(scenario.ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(phase.EnvelopeContacts.Single().UnresolvedParticipantIds, Is.Empty);
            Assert.That(phase.FireExecutions.Single().TargetPlane, Is.EqualTo(3));
            var impact = phase.InstantBeamSteps.Single().ImpactResolution;
            Assert.That(impact.Order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.Ordered));
            Assert.That(impact.Order.OrderedPrefix.First().ParticipantId, Is.EqualTo(hull.Id));
            Assert.That(impact.Order.OrderedPrefix.Any(item => item.ParticipantId == scenario.Target.Id), Is.True);
            Assert.That(impact.DirectedPath.Entries.Single().Armor.ParticipantId, Is.EqualTo(hull.Id));
        }

        [Test]
        public void ShieldReleaseAndEveryPropagationPathStayOnTheSelectedWorldPointPlane()
        {
            var scenario = CreateRange(new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m,
                releasesPayloadOnShieldContact: true), new WeaponImpactProfile(1L, 40L, 0L, 5m));
            var defender = scenario.Second.Participant = ArmoredHull(2);
            var other = scenario.Target = ArmoredHull(1);
            var shield = FirePhaseScenario.Install(defender.Bastion, 2, new ShieldModuleFeatureDefinition(
                new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            scenario.StartPlanning(actionPhaseCount: 3);
            var battle = scenario.Battle;
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, defender.Id,
                shield.Id, ShieldCoverageMode.Global, null), Is.True);
            var point = new BattlePosition(284m, 5m);
            var aim = BattleAimTarget.AtWorldPoint(point, 2);
            Assert.That(aim.HasSameIntent(BattleAimTarget.AtWorldPoint(point, 1)), Is.False);
            scenario.ConfirmFire(scenario.Entry(scenario.First, scenario.Order(scenario.First, aim: aim, phase: 3)));
            Assert.That(scenario.ResolveFire().IsSuccess, Is.True);
            Assert.That(scenario.ResolveFire().IsSuccess, Is.True);
            scenario.OpenBudgets();
            var phase = scenario.ResolveFire(scenario.ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var effect = phase.ReleasedAreaEffects.Single();
            Assert.That(effect.Launch.TargetPlane, Is.EqualTo(2));
            Assert.That(effect.Plane, Is.EqualTo(2));
            var result = phase.AreaProtectionResolutions.Single();
            Assert.That(result.Plan.Geometry.Candidates.All(item => item.ParticipantId == defender.Id), Is.True);
            var sample = result.Samples.Single(item => !item.Sample.IsAtOrigin);
            Assert.That(sample.Sample.PathOrder.Geometry.Contacts.All(item => item.ParticipantId == defender.Id), Is.True);
            var damage = sample.ArmorContacts.Single();
            Assert.That(damage.ParticipantId, Is.EqualTo(defender.Id));
            Assert.That(sample.ArmorAbsorbedUnits, Is.EqualTo(5L));
            Assert.That(other.Bastion.TryGetBaseArmor(damage.ExteriorFace.Value, out var untouched), Is.True);
            Assert.That(untouched.CurrentIntegrity, Is.EqualTo(100L));
        }
    }
}
