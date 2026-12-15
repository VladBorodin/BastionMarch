using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.EditModeTests.Support;
using NUnit.Framework;
using Shooter = BastionMarch.Simulation.EditModeTests.Combat.FirePhaseScenario.Shooter;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class InteriorImpactPhaseTests
    {
        private FirePhaseScenario _scenario;
        private BattleTurnCoordinator _battle => _scenario.Battle;
        private Shooter _first { get => _scenario.First; set => _scenario.First = value; }
        private Shooter _second { get => _scenario.Second; set => _scenario.Second = value; }
        private BattleParticipant _target { get => _scenario.Target; set => _scenario.Target = value; }

        [SetUp]
        public void SetUp()
        {
            _scenario = new FirePhaseScenario();
        }

        [TestCase(200, 2L, false, 4, 0, 3L)]
        [TestCase(200, 12L, true, 4, 1, 3L)]
        [TestCase(100, 2L, false, 4, 0, 3L)]
        [TestCase(100, 12L, true, 4, 1, 3L)]
        [TestCase(200, 12L, true, 0, 0, 3L)]
        [TestCase(200, 12L, true, 10, 1, 3L)]
        [TestCase(200, 12L, true, 15, 2, 3L)]
        [TestCase(200, 12L, true, 15, 2, 25L)]
        [TestCase(100, 12L, true, 15, 2, 3L)]
        [TestCase(200, 12L, true, 25, 3, 3L)]
        [TestCase(200, 12L, true, 25, 3, 8L)]
        [TestCase(200, 12L, true, 25, 3, 25L)]
        public void InteriorPayloadEventTerminatesOnlyAfterConfirmedEntry(int travel, long kinetic,
            bool releases, int radius, int candidateCount, long partitionResistance)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, travel,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(kinetic, 41L, 0L, radius == 0 ? (decimal?)null : radius),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.interior.event.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.interior.event.partition", 100L, partitionResistance, partitionResistance, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var launch = phase.FireExecutions.Single();
            Assert.That(launch.Action.RoundsSpent, Is.EqualTo(1));
            Assert.That(launch.Action.EnergySpent, Is.EqualTo(100L));
            if (travel == 100)
            {
                Assert.That(phase.InteriorPayloadReleases, Is.Empty);
                Assert.That(phase.InteriorAreaPlans, Is.Empty);
                Assert.That(phase.InteriorAreaProtectionResolutions, Is.Empty);
                Assert.That(_battle.ActiveDirectFlights.Single().RemainingImpact.ExplosiveUnits, Is.EqualTo(41L));
                phase = ResolveFire();
                Assert.That(phase.IsSuccess, Is.True);
            }
            var step = phase.DirectFlightSteps.Single();
            var impact = step.ImpactResolution;
            Assert.That(impact.DirectedPath.Status, Is.EqualTo(releases
                ? BattleDirectedPathStatus.InteriorPayloadReleased : BattleDirectedPathStatus.Stopped));
            Assert.That(impact.DirectedPath.Entries.Count, Is.EqualTo(1));
            Assert.That(impact.DirectedPath.Entries.Single().Armor.ExteriorFace.HasValue, Is.True);
            Assert.That(step.After.Position.X, Is.EqualTo(280m));
            Assert.That(step.IsActive, Is.False);
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.That(phase.ReleasedAreaEffects, Is.Empty);
            Assert.That(phase.AreaProtectionResolutions, Is.Empty);
            if (releases)
            {
                var effect = phase.InteriorPayloadReleases.Single();
                Assert.That(effect, Is.SameAs(impact.InteriorPayloadRelease));
                Assert.That(effect.Entry.Volume.ParticipantId, Is.EqualTo(_second.Participant.Id));
                Assert.That(effect.Entry.PenetratedResistance, Is.True);
                Assert.That(effect.Entry.EnteringUnits, Is.EqualTo(kinetic - 5L));
                Assert.That(effect.ExplosiveUnits, Is.EqualTo(41L));
                Assert.That(effect.Position, Is.EqualTo(step.After.Position));
                Assert.That(effect.Launch, Is.SameAs(launch));
                Assert.That(effect.IndividualIndex, Is.Zero);
                Assert.That(step.After.RemainingImpact.IsDepleted, Is.True);
                var plan = phase.InteriorAreaPlans.Single();
                Assert.That(plan.Effect, Is.SameAs(effect));
                Assert.That(_battle.LastInteriorAreaPlans, Is.SameAs(phase.InteriorAreaPlans));
                Assert.That(plan.Status, Is.EqualTo(radius == 0 ? BattleInteriorAreaPlanStatus.RadiusMissing :
                    BattleInteriorAreaPlanStatus.Planned));
                Assert.That(plan.Shares.Count, Is.EqualTo(candidateCount));
                Assert.That(plan.AssignedUnits + plan.UnassignedUnits, Is.EqualTo(effect.ExplosiveUnits));
                Assert.That(plan.Shares.Sum(item => item.AllocatedUnits), Is.EqualTo(plan.AssignedUnits));
                if (candidateCount > 0)
                {
                    var origin = plan.Shares.Single(item => item.IsOrigin);
                    Assert.That(origin.Anchor, Is.EqualTo(effect.Entry.Volume.Anchor));
                    Assert.That(origin.ClosestPoint, Is.EqualTo(effect.Position));
                    Assert.That(plan.Shares.All(item => item.ParticipantId == _second.Participant.Id &&
                        item.AllocatedUnits == 41L / candidateCount), Is.True);
                    Assert.That(plan.UnassignedUnits, Is.EqualTo(41L % candidateCount));
                }
                else
                    Assert.That(plan.UnassignedUnits, Is.EqualTo(41L));
                Assert.Throws<NotSupportedException>(() => ((IList<BattleInteriorAreaShare>)plan.Shares).Clear());
                var protection = phase.InteriorAreaProtectionResolutions.Single();
                Assert.That(protection.Plan, Is.SameAs(plan));
                Assert.That(_battle.LastInteriorAreaProtectionResolutions, Is.SameAs(phase.InteriorAreaProtectionResolutions));
                Assert.That(protection.Shares.Count, Is.EqualTo(candidateCount));
                Assert.That(protection.AbsorbedUnits + protection.AvailableUnits + protection.UnresolvedUnits,
                    Is.EqualTo(41L));
                if (candidateCount == 0)
                {
                    Assert.That(protection.AvailableUnits, Is.Zero);
                    Assert.That(protection.UnresolvedUnits, Is.EqualTo(41L));
                }
                else
                {
                    var originShare = protection.Shares.Single(item => item.Share.IsOrigin);
                    Assert.That(originShare.Status, Is.EqualTo(BattleInteriorAreaShareStatus.Reached));
                    Assert.That(originShare.PartitionContact, Is.Null);
                    Assert.That(originShare.AvailableUnits, Is.EqualTo(41L / candidateCount));
                    if (candidateCount == 2)
                    {
                        var neighbor = protection.Shares.Single(item => !item.Share.IsOrigin);
                        long absorbed = Math.Min(20L, partitionResistance);
                        Assert.That(neighbor.Status, Is.EqualTo(absorbed == 20L ?
                            BattleInteriorAreaShareStatus.Absorbed : BattleInteriorAreaShareStatus.Reached));
                        Assert.That(neighbor.PartitionContact.IsResolved, Is.True);
                        Assert.That(neighbor.PartitionContact.Partition.HasValue, Is.True);
                        Assert.That(neighbor.PartitionContact.IncomingUnits, Is.EqualTo(20L));
                        Assert.That(neighbor.AbsorbedUnits, Is.EqualTo(absorbed));
                        Assert.That(defender.TryGetPartitionArmor(neighbor.PartitionContact.Partition.Value, out var damaged), Is.True);
                        Assert.That(damaged.CurrentIntegrity, Is.EqualTo(100L - absorbed));
                        Assert.That(neighbor.AvailableUnits, Is.EqualTo(20L - absorbed));
                        Assert.That(protection.AvailableUnits, Is.EqualTo(40L - absorbed));
                        Assert.That(protection.UnresolvedUnits, Is.EqualTo(1L));
                    }
                    if (candidateCount == 3)
                    {
                        var ordered = protection.Shares.OrderBy(item => item.Share.Distance).ToArray();
                        var middle = ordered[1];
                        var far = ordered[2];
                        const long shareUnits = 13L;
                        long firstAbsorbed = Math.Min(shareUnits, partitionResistance);
                        long afterFirst = shareUnits - firstAbsorbed;
                        long secondAbsorbed = Math.Min(afterFirst, partitionResistance);
                        Assert.That(middle.PartitionContacts.Count, Is.EqualTo(1));
                        Assert.That(middle.AvailableUnits, Is.EqualTo(afterFirst));
                        Assert.That(far.PartitionContacts.Count, Is.EqualTo(afterFirst == 0L ? 1 : 2));
                        Assert.That(far.PartitionContacts[0].Partition,
                            Is.EqualTo(middle.PartitionContacts[0].Partition));
                        Assert.That(far.PartitionContacts[0].IncomingUnits, Is.EqualTo(shareUnits));
                        if (afterFirst > 0L)
                            Assert.That(far.PartitionContacts[1].IncomingUnits, Is.EqualTo(afterFirst));
                        Assert.That(far.AvailableUnits, Is.EqualTo(afterFirst - secondAbsorbed));
                        Assert.That(protection.AbsorbedUnits, Is.EqualTo(2L * firstAbsorbed + secondAbsorbed));
                        Assert.That(protection.UnresolvedUnits, Is.EqualTo(2L));
                        Assert.Throws<NotSupportedException>(() =>
                            ((IList<BattleArmorBoundaryContactAssessment>)far.PartitionContacts).Clear());
                    }
                }
                Assert.Throws<NotSupportedException>(() => ((IList<BattleInteriorAreaShareResolution>)protection.Shares).Clear());
            }
            else
            {
                Assert.That(phase.InteriorPayloadReleases, Is.Empty);
                Assert.That(phase.InteriorAreaPlans, Is.Empty);
                Assert.That(phase.InteriorAreaProtectionResolutions, Is.Empty);
                Assert.That(impact.RemainingExplosiveUnits, Is.EqualTo(41L));
            }
            var later = ResolveFire();
            Assert.That(later.InteriorPayloadReleases, Is.Empty);
            Assert.That(later.InteriorAreaPlans, Is.Empty);
            Assert.That(later.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(_battle.LastInteriorAreaProtectionResolutions, Is.SameAs(later.InteriorAreaProtectionResolutions));
            foreach (var contact in phase.InteriorAreaProtectionResolutions.SelectMany(item => item.Shares)
                .SelectMany(item => item.PartitionContacts).Where(item => item.IsResolved)
                .GroupBy(item => item.Partition.Value))
            {
                Assert.That(defender.TryGetPartitionArmor(contact.Key, out var unchanged), Is.True);
                Assert.That(unchanged.CurrentIntegrity, Is.EqualTo(100L - contact.Sum(item =>
                    item.IncomingUnits - item.ResidualUnits.Value)));
            }
            Assert.That(_battle.LastInteriorAreaPlans, Is.SameAs(later.InteriorAreaPlans));
            Assert.That(_battle.FireJournal.Single(), Is.SameAs(launch));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1999));
        }

        [TestCase(0L, BattleInteriorIsolationState.Unknown, BattleInteriorPressureShareStatus.IsolationUnknown, false)]
        [TestCase(10L, BattleInteriorIsolationState.Unknown, BattleInteriorPressureShareStatus.IsolationUnknown, false)]
        [TestCase(0L, BattleInteriorIsolationState.Isolated, BattleInteriorPressureShareStatus.Localized, false)]
        [TestCase(10L, BattleInteriorIsolationState.Isolated, BattleInteriorPressureShareStatus.Localized, false)]
        [TestCase(10L, BattleInteriorIsolationState.NotIsolated, BattleInteriorPressureShareStatus.NotLocalized, false)]
        [TestCase(11L, BattleInteriorIsolationState.Isolated, BattleInteriorPressureShareStatus.Localized, false)]
        [TestCase(0L, BattleInteriorIsolationState.Unknown, BattleInteriorPressureShareStatus.IsolationUnknown, true)]
        [TestCase(10L, BattleInteriorIsolationState.Isolated, BattleInteriorPressureShareStatus.Localized, true)]
        [TestCase(0L, BattleInteriorIsolationState.NotIsolated, BattleInteriorPressureShareStatus.Reached, true)]
        [TestCase(10L, BattleInteriorIsolationState.NotIsolated, BattleInteriorPressureShareStatus.Reached, true)]
        public void CategorizedInteriorEventReservesOnlyStructuralUnits(long structural,
            BattleInteriorIsolationState declared, BattleInteriorPressureShareStatus expected, bool deliverPressure)
        {
            var budget = new BattleInteriorEffectBudget(41L, structural, 11L, 13L);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    resolvesInteriorPressureDelivery: deliverPressure),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.categorized.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.categorized.partition", 100L, 3L, 3L, 1)), Is.True);
            var edge = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(3, 0));
            if (declared != BattleInteriorIsolationState.Unknown)
                Assert.That(defender.TryConfigurePartitionIsolation(edge, declared), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var plan = phase.InteriorAreaPlans.Single();
            Assert.That(plan.Effect.InteriorEffectBudget, Is.SameAs(budget));
            Assert.That(plan.AllocationUnits, Is.EqualTo(structural));
            Assert.That(plan.DeferredUnits, Is.EqualTo(41L - structural));
            Assert.That(plan.Shares.Count, Is.EqualTo(2));
            Assert.That(plan.Shares.All(item => item.AllocatedUnits == structural / 2L), Is.True);
            long assigned = structural / 2L * 2L;
            Assert.That(plan.AssignedUnits, Is.EqualTo(assigned));
            Assert.That(plan.UnassignedUnits, Is.EqualTo(plan.DeferredUnits + structural - assigned));
            var protection = phase.InteriorAreaProtectionResolutions.Single();
            var neighbor = protection.Shares.Single(item => !item.Share.IsOrigin);
            Assert.That(neighbor.PartitionContacts.Count, Is.EqualTo(structural == 0L ? 0 : 1));
            Assert.That(protection.AbsorbedUnits + protection.AvailableUnits, Is.EqualTo(assigned));
            long originAvailable = deliverPressure ? 6L : 0L;
            long neighborAvailable = expected == BattleInteriorPressureShareStatus.Reached ? 6L : 0L;
            long availablePressure = originAvailable + neighborAvailable;
            Assert.That(protection.PressureAvailableUnits, Is.EqualTo(availablePressure));
            Assert.That(protection.UnresolvedUnits + availablePressure, Is.EqualTo(plan.UnassignedUnits));
            Assert.That(protection.AbsorbedUnits + protection.AvailableUnits + protection.PressureAvailableUnits +
                protection.UnresolvedUnits, Is.EqualTo(41L));
            Assert.That(protection.PressureShares.Count, Is.EqualTo(2));
            var originPressure = protection.PressureShares.Single(item => item.Share.IsOrigin);
            Assert.That(originPressure.Status, Is.EqualTo(deliverPressure ?
                BattleInteriorPressureShareStatus.OriginReached : BattleInteriorPressureShareStatus.OriginPending));
            Assert.That(originPressure.AvailableUnits, Is.EqualTo(originAvailable));
            var pressure = protection.PressureShares.Single(item => !item.Share.IsOrigin);
            Assert.That(pressure.Status, Is.EqualTo(expected));
            Assert.That(pressure.Share, Is.SameAs(neighbor.Share));
            Assert.That(pressure.AllocatedUnits, Is.EqualTo(6L));
            Assert.That(pressure.AvailableUnits, Is.EqualTo(neighborAvailable));
            Assert.That(protection.LocalizedPressureUnits, Is.EqualTo(expected ==
                BattleInteriorPressureShareStatus.Localized ? 6L : 0L));
            Assert.That(protection.PendingPressureUnits + protection.LocalizedPressureUnits +
                protection.PressureAvailableUnits, Is.EqualTo(13L));
            Assert.That(protection.AllocationUnresolvedUnits, Is.EqualTo(structural - assigned));
            Assert.That(protection.PendingFragmentUnits, Is.EqualTo(11L));
            Assert.That(protection.UnassignedEffectUnits, Is.EqualTo(budget.UnassignedUnits));
            Assert.That(protection.AllocatedPressureUnits, Is.EqualTo(12L));
            Assert.That(protection.UnallocatedPressureUnits, Is.EqualTo(1L));
            Assert.That(protection.AllocationUnresolvedUnits + protection.PendingFragmentUnits +
                protection.UnassignedEffectUnits + protection.LocalizedPressureUnits + protection.PendingPressureUnits,
                Is.EqualTo(protection.UnresolvedUnits));
            Assert.Throws<NotSupportedException>(() =>
                ((IList<BattleInteriorPressureShareAssessment>)protection.PressureShares).Clear());
            if (structural > 0L)
            {
                Assert.That(neighbor.PartitionContact.IncomingUnits, Is.EqualTo(structural / 2L));
                Assert.That(defender.TryGetPartitionArmor(neighbor.PartitionContact.Partition.Value, out var armor), Is.True);
                Assert.That(armor.CurrentIntegrity, Is.EqualTo(97L));
            }
            var later = ResolveFire();
            Assert.That(later.IsSuccess, Is.True);
            Assert.That(later.InteriorAreaPlans, Is.Empty);
            Assert.That(later.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(false, BattleInteriorIsolationState.NotIsolated, 0L, 20, 20, 0L, 0L)]
        [TestCase(true, BattleInteriorIsolationState.NotIsolated, 0L, 20, 20, 6L, 6L)]
        [TestCase(true, BattleInteriorIsolationState.Isolated, 0L, 20, 20, 6L, 0L)]
        [TestCase(true, BattleInteriorIsolationState.Unknown, 0L, 20, 20, 6L, 0L)]
        [TestCase(true, BattleInteriorIsolationState.NotIsolated, 0L, 2, 1, 2L, 1L)]
        [TestCase(true, BattleInteriorIsolationState.NotIsolated, 0L, 0, 0, 0L, 0L)]
        [TestCase(true, BattleInteriorIsolationState.NotIsolated, 10L, 7, 3, 2L, 1L)]
        public void InteriorPressureEquipmentUsesOnlyDeliveredShares(bool enabled,
            BattleInteriorIsolationState isolation, long structural, int originBefore, int neighborBefore,
            long originApplied, long neighborApplied)
        {
            var budget = new BattleInteriorEffectBudget(41L, structural, 11L, 13L);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    resolvesInteriorPressureDelivery: true, appliesInteriorPressureModuleEffect: enabled),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var neighbor = Install(defender, 2);
            Assert.That(origin.CurrentDurability, Is.GreaterThanOrEqualTo(originBefore));
            Assert.That(neighbor.CurrentDurability, Is.GreaterThanOrEqualTo(neighborBefore));
            origin.ApplyDamage(origin.CurrentDurability - originBefore);
            neighbor.ApplyDamage(neighbor.CurrentDurability - neighborBefore);
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.pressure.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.pressure.partition", 100L, 3L, 3L, 1)), Is.True);
            var edge = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(3, 0));
            if (isolation != BattleInteriorIsolationState.Unknown)
                Assert.That(defender.TryConfigurePartitionIsolation(edge, isolation), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            long originStructural = Math.Min(structural / 2L, originBefore);
            long neighborStructural = Math.Min(Math.Max(0L, structural / 2L - 3L), neighborBefore);
            bool neighborReached = isolation == BattleInteriorIsolationState.NotIsolated;
            Assert.That(result.PressureAvailableUnits, Is.EqualTo(neighborReached ? 12L : 6L));
            Assert.That(result.AppliedPressureModuleUnits, Is.EqualTo(originApplied + neighborApplied));
            Assert.That(result.PressureRemainingUnits + result.AppliedPressureModuleUnits,
                Is.EqualTo(result.PressureAvailableUnits));
            Assert.That(result.PendingPressureUnits + result.LocalizedPressureUnits +
                result.AppliedPressureModuleUnits + result.PressureRemainingUnits, Is.EqualTo(13L));
            Assert.That(result.AbsorbedUnits + result.AppliedModuleUnits + result.AppliedFragmentModuleUnits +
                result.AvailableUnits + result.FragmentAbsorbedUnits + result.FragmentAvailableUnits +
                result.AppliedPressureModuleUnits + result.PressureRemainingUnits + result.UnresolvedUnits,
                Is.EqualTo(41L));
            Assert.That(result.AllocationUnresolvedUnits + result.PendingFragmentUnits + result.UnassignedEffectUnits +
                result.LocalizedPressureUnits + result.PendingPressureUnits, Is.EqualTo(result.UnresolvedUnits));
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - originStructural - originApplied));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - neighborStructural - neighborApplied));
            Assert.That(result.PressureModuleEffects.Count, Is.EqualTo(enabled ? (neighborReached ? 2 : 1) : 0));
            foreach (var effect in result.PressureModuleEffects)
            {
                bool isOrigin = effect.Source.Share.IsOrigin;
                Assert.That(effect.Source, Is.SameAs(result.PressureShares.Single(item => item.Share.IsOrigin == isOrigin)));
                Assert.That(effect.ModuleId, Is.EqualTo(isOrigin ? origin.Id : neighbor.Id));
                Assert.That(effect.DurabilityBefore, Is.EqualTo(isOrigin ? originBefore - originStructural : neighborBefore - neighborStructural));
                Assert.That(effect.AppliedUnits, Is.EqualTo(isOrigin ? originApplied : neighborApplied));
                Assert.That(effect.RemainingUnits, Is.EqualTo(6L - effect.AppliedUnits));
            }
            Assert.That(defender.TryGetPartitionArmor(edge, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(100L - Math.Min(3L, structural / 2L)));
            Assert.Throws<NotSupportedException>(() =>
                ((IList<BattleInteriorPressureModuleEffectResolution>)result.PressureModuleEffects).Clear());
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            var later = ResolveFire();
            Assert.That(later.IsSuccess, Is.True);
            Assert.That(later.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - originStructural - originApplied));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - neighborStructural - neighborApplied));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EquipmentEffectIndexMatchesReferencesAndRejectsDuplicateMatches(bool duplicate)
        {
            // Value-equal objects must not alias each other in the lookup.
            var first = new string(new[] { 's' });
            var second = new string(new[] { 's' });
            var missing = new string(new[] { 's' });
            Assert.That(first, Is.EqualTo(second));
            Assert.That(first, Is.Not.SameAs(second));
            Assert.That(first, Is.Not.SameAs(missing));
            Assert.That(second, Is.Not.SameAs(missing));
            var firstEffect = Tuple.Create(first, 1);
            var secondEffect = Tuple.Create(second, 2);
            var effects = new List<Tuple<string, int>> { secondEffect, firstEffect };
            if (duplicate)
                effects.Add(Tuple.Create(first, 3));

            // Internal phase helper: test identity and duplicate semantics without
            // widening the public simulation API for tests.
            var type = typeof(BattleInteriorPressureCrewPlan).Assembly.GetType(
                "BastionMarch.Simulation.Combat.BattleInteriorEquipmentEffectIndex", true);
            var build = type.GetMethod("Build", System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.NonPublic).MakeGenericMethod(typeof(string), typeof(Tuple<string, int>));
            Func<Tuple<string, int>, string> sourceOf = item => item.Item1;
            var index = (ILookup<string, Tuple<string, int>>)build.Invoke(null, new object[] { effects, sourceOf });
            Assert.That(index[missing].SingleOrDefault(), Is.Null);
            Assert.That(index[second].SingleOrDefault(), Is.SameAs(secondEffect));
            if (duplicate)
                Assert.Throws<InvalidOperationException>(() => index[first].SingleOrDefault());
            else
                Assert.That(index[first].SingleOrDefault(), Is.SameAs(firstEffect));
        }

        [Test]
        public void PressureCrewProfileRequiresExplicitDeliveryAndValidGameRules()
        {
            var profile = new BattleInteriorPressureCrewProfile(2L, CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe);
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 0L, 0L, pressureCrewProfile: profile));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleInteriorPressureCrewProfile(0L,
                CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleInteriorPressureCrewProfile(2L,
                (CrewImpactOutcomeKind)99, CrewImpactOutcomeKind.Severe));
            Assert.Throws<ArgumentException>(() => new BattleInteriorPressureCrewProfile(2L,
                CrewImpactOutcomeKind.Fatal, CrewImpactOutcomeKind.Light));
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 0L, 0L,
                appliesPressureCrewEffects: true));
        }

        [TestCase(false, false, BattleInteriorIsolationState.NotIsolated, 20, 2L, 0, 0, 0, false, false)]
        [TestCase(true, false, BattleInteriorIsolationState.NotIsolated, 20, 2L, 3, 3, 2, false, false)]
        [TestCase(true, false, BattleInteriorIsolationState.Isolated, 20, 2L, 3, 0, 2, false, false)]
        [TestCase(true, false, BattleInteriorIsolationState.Unknown, 20, 2L, 3, 0, 2, false, false)]
        [TestCase(true, true, BattleInteriorIsolationState.NotIsolated, 20, 2L, 0, 0, 0, false, false)]
        [TestCase(true, true, BattleInteriorIsolationState.NotIsolated, 2, 2L, 2, 0, 0, false, false)]
        [TestCase(true, false, BattleInteriorIsolationState.NotIsolated, 20, 7L, 0, 0, 0, false, false)]
        [TestCase(true, false, BattleInteriorIsolationState.NotIsolated, 20, 2L, 3, 3, 2, true, false)]
        [TestCase(true, false, BattleInteriorIsolationState.Isolated, 20, 2L, 3, 0, 2, true, false)]
        [TestCase(true, false, BattleInteriorIsolationState.Unknown, 20, 2L, 3, 0, 2, true, false)]
        [TestCase(true, true, BattleInteriorIsolationState.NotIsolated, 20, 2L, 0, 0, 0, true, false)]
        [TestCase(true, true, BattleInteriorIsolationState.NotIsolated, 2, 2L, 2, 0, 0, true, false)]
        [TestCase(true, false, BattleInteriorIsolationState.NotIsolated, 20, 7L, 0, 0, 0, true, false)]
        [TestCase(true, false, BattleInteriorIsolationState.NotIsolated, 20, 2L, 3, 3, 2, true, true)]
        public void InteriorPressureCrewPlansUseOnlyUnspentDeliveredShares(bool enabled, bool equipment,
            BattleInteriorIsolationState isolation, int originBefore, long unitsPerOutcome,
            int originCount, int neighborCount, int originLight, bool apply, bool fatal)
        {
            var budget = new BattleInteriorEffectBudget(41L, 0L, 11L, 13L);
            var profile = enabled ? new BattleInteriorPressureCrewProfile(unitsPerOutcome,
                CrewImpactOutcomeKind.Light, fatal ? CrewImpactOutcomeKind.Fatal : CrewImpactOutcomeKind.Severe) : null;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    resolvesInteriorPressureDelivery: true, appliesInteriorPressureModuleEffect: equipment,
                    pressureCrewProfile: profile, appliesPressureCrewEffects: apply), accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3, new CrewShelterFeatureDefinition(2));
            var neighbor = Install(defender, 2);
            var firstCrew = new Brigade(11, BrigadeType.Mechanic, 3, 3);
            var secondCrew = new Brigade(12, BrigadeType.Mechanic, 3, 3);
            Assert.That(defender.TryAddBrigade(firstCrew), Is.True);
            Assert.That(defender.TryAddBrigade(secondCrew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(firstCrew.Id, origin.Id).IsSuccess, Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(secondCrew.Id, neighbor.Id).IsSuccess, Is.True);
            origin.ApplyDamage(origin.CurrentDurability - originBefore);
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.pressure.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.pressure.partition", 100L, 3L, 3L, 1)), Is.True);
            var edge = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(3, 0));
            if (isolation != BattleInteriorIsolationState.Unknown)
                Assert.That(defender.TryConfigurePartitionIsolation(edge, isolation), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            var originPlans = result.PressureCrewPlans.Where(item => item.Source.Share.IsOrigin).ToArray();
            var neighborPlans = result.PressureCrewPlans.Where(item => !item.Source.Share.IsOrigin).ToArray();
            Assert.That(originPlans.Sum(item => item.Allocation.ShelteredBudget.Total + item.Allocation.ExposedBudget.Total), Is.EqualTo(originCount));
            Assert.That(neighborPlans.Sum(item => item.Allocation.ShelteredBudget.Total + item.Allocation.ExposedBudget.Total), Is.EqualTo(neighborCount));
            Assert.That(originPlans.Sum(item => item.Allocation.ShelteredBudget.Light), Is.EqualTo(originLight));
            Assert.That(result.PlannedPressureCrewUnits, Is.EqualTo((originCount + neighborCount) * unitsPerOutcome));
            Assert.That(result.PlannedPressureCrewUnits, Is.LessThanOrEqualTo(result.PressureRemainingUnits));
            Assert.That(result.AppliedPressureCrewUnits, Is.EqualTo(apply ? result.PlannedPressureCrewUnits : 0L));
            Assert.That(result.PressureUnspentUnits + result.AppliedPressureCrewUnits +
                result.AppliedPressureModuleUnits, Is.EqualTo(result.PressureAvailableUnits));
            CollectionAssert.AreEqual(result.PressureShares.Where(source =>
                result.PressureCrewPlans.Any(item => ReferenceEquals(item.Source, source))),
                result.PressureCrewPlans.Select(item => item.Source));
            foreach (var item in result.PressureCrewPlans)
            {
                Assert.That(item.Source.AvailableUnits, Is.Positive);
                var matchedEffect = result.PressureModuleEffects.SingleOrDefault(effect =>
                    ReferenceEquals(effect.Source, item.Source));
                Assert.That(item.AvailableUnits, Is.EqualTo(item.Source.AvailableUnits -
                    (matchedEffect?.AppliedUnits ?? 0L)));
                Assert.That(item.AvailableUnits, Is.EqualTo(item.ReservedUnits + item.UnreservedUnits));
                Assert.That(item.InjuryAssessments.Sum(value => value.Outcomes.Total),
                    Is.EqualTo(item.Allocation.ShelteredBudget.Total + item.Allocation.ExposedBudget.Total));
                if (!apply)
                    foreach (var assessment in item.InjuryAssessments)
                    {
                        Assert.That(defender.TryGetBrigade(assessment.BrigadeId, out var crew), Is.True);
                        AssertPublishedInjuryCannotBeApplied(crew, assessment);
                    }
            }
            AssertCrewState();
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(ResolveFire().InteriorAreaProtectionResolutions, Is.Empty);
            AssertCrewState();

            void AssertCrewState()
            {
                Assert.That(firstCrew.HealthyPersonnel, Is.EqualTo(apply ? 3 - originCount : 3));
                Assert.That(firstCrew.LightlyWoundedPersonnel, Is.EqualTo(apply ? originLight : 0));
                Assert.That(firstCrew.SeverelyWoundedPersonnel, Is.EqualTo(apply && !fatal ? originCount - originLight : 0));
                Assert.That(firstCrew.CurrentPersonnel, Is.EqualTo(apply && fatal ? 3 - originCount + originLight : 3));
                Assert.That(secondCrew.HealthyPersonnel, Is.EqualTo(apply ? 3 - neighborCount : 3));
                Assert.That(secondCrew.SeverelyWoundedPersonnel, Is.EqualTo(apply && !fatal ? neighborCount : 0));
                Assert.That(secondCrew.CurrentPersonnel, Is.EqualTo(apply && fatal ? 3 - neighborCount : 3));
                Assert.That(secondCrew.IsDisbanded, Is.EqualTo(apply && fatal && neighborCount == 3));
                Assert.That(firstCrew.Morale, Is.EqualTo(100));
                Assert.That(secondCrew.Morale, Is.EqualTo(100));
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void FragmentCrewProfileRequiresResolvedOriginAndRejectsUncommittedCombinedPlans(
            bool applyPressure, bool applyFragments)
        {
            var fragment = new BattleInteriorFragmentCrewProfile(1L, CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe);
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(1L, 0L, 0L, fragmentCrewProfile: fragment));
            var budget = new BattleInteriorEffectBudget(41L, 0L, 11L, 13L);
            var pressure = new BattleInteriorPressureCrewProfile(1L, CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe);
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(12L, 41L, 0L, 15m,
                interiorEffectBudget: budget, appliesOriginFragmentModuleEffect: true,
                resolvesInteriorPressureDelivery: true, pressureCrewProfile: pressure, fragmentCrewProfile: fragment,
                appliesPressureCrewEffects: applyPressure, appliesFragmentCrewEffects: applyFragments));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleInteriorFragmentCrewProfile(0L,
                CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe));
        }

        [TestCase(CrewImpactOutcomeKind.Fatal, 2L, BattleInteriorIsolationState.NotIsolated, 3, 3, 0, 0)]
        [TestCase(CrewImpactOutcomeKind.Fatal, 3L, BattleInteriorIsolationState.NotIsolated, 2, 2, 1, 1)]
        [TestCase(CrewImpactOutcomeKind.Severe, 2L, BattleInteriorIsolationState.Isolated, 3, 0, 3, 2)]
        [TestCase(CrewImpactOutcomeKind.Severe, 3L, BattleInteriorIsolationState.NotIsolated, 2, 2, 3, 2)]
        public void CombinedCrewChannelsAssessFragmentsAfterCommittedPressure(
            CrewImpactOutcomeKind pressureOutcome, long pressureCost, BattleInteriorIsolationState isolation,
            int originPressure, int neighborPressure, int originFragments, int neighborFragments)
        {
            var budget = new BattleInteriorEffectBudget(41L, 0L, 11L, 13L);
            var morale = new CrewCasualtyMoraleProfile(10, 30, 60);
            var pressure = new BattleInteriorPressureCrewProfile(pressureCost, pressureOutcome, pressureOutcome, morale);
            var fragments = new BattleInteriorFragmentCrewProfile(1L, CrewImpactOutcomeKind.Fatal, CrewImpactOutcomeKind.Fatal, morale);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    appliesOriginFragmentModuleEffect: true, resolvesNeighborFragmentProtection: true,
                    resolvesInteriorPressureDelivery: true, pressureCrewProfile: pressure, fragmentCrewProfile: fragments,
                    appliesPressureCrewEffects: true, appliesFragmentCrewEffects: true),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3, new CrewShelterFeatureDefinition(2));
            var neighbor = Install(defender, 2);
            var firstCrew = new Brigade(11, BrigadeType.Mechanic, 3, 3);
            var secondCrew = new Brigade(12, BrigadeType.Mechanic, 3, 3);
            Assert.That(defender.TryAddBrigade(firstCrew), Is.True);
            Assert.That(defender.TryAddBrigade(secondCrew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(firstCrew.Id, origin.Id).IsSuccess, Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(secondCrew.Id, neighbor.Id).IsSuccess, Is.True);
            origin.ApplyDamage(origin.CurrentDurability - 2);
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.combined.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.combined.partition", 100L, 3L, 3L, 1)), Is.True);
            var edge = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(3, 0));
            Assert.That(defender.TryConfigurePartitionIsolation(edge, isolation), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            Assert.That(result.AppliedPressureCrewUnits, Is.EqualTo((originPressure + neighborPressure) * pressureCost));
            Assert.That(result.AppliedOriginFragmentCrewUnits, Is.EqualTo(originFragments));
            Assert.That(result.AppliedNeighborFragmentCrewUnits, Is.EqualTo(neighborFragments));
            CheckCrew(firstCrew, true, originPressure, originFragments);
            CheckCrew(secondCrew, false, neighborPressure, neighborFragments);
            Assert.That(result.PressureUnspentUnits + result.AppliedPressureCrewUnits, Is.EqualTo(result.PressureRemainingUnits));
            Assert.That(result.FragmentUnspentUnits + result.AppliedNeighborFragmentCrewUnits, Is.EqualTo(result.FragmentAvailableUnits));
            Assert.That(result.AbsorbedUnits + result.AppliedModuleUnits + result.AppliedFragmentModuleUnits +
                result.AvailableUnits + result.FragmentAbsorbedUnits + result.FragmentUnspentUnits + result.AppliedFragmentCrewUnits +
                result.AppliedPressureModuleUnits + result.PressureUnspentUnits + result.AppliedPressureCrewUnits +
                result.UnresolvedUnits, Is.EqualTo(41L));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(ResolveFire().InteriorAreaProtectionResolutions, Is.Empty);
            CheckCrew(firstCrew, true, originPressure, originFragments);
            CheckCrew(secondCrew, false, neighborPressure, neighborFragments);

            void CheckCrew(Brigade crew, bool isOrigin, int pressureCount, int fragmentCount)
            {
                int pressureFatal = pressureOutcome == CrewImpactOutcomeKind.Fatal ? pressureCount : 0;
                int pressureSevere = pressureOutcome == CrewImpactOutcomeKind.Severe ? pressureCount : 0;
                var pressureAssessment = result.PressureCrewPlans.SelectMany(item => item.InjuryAssessments)
                    .SingleOrDefault(item => item.BrigadeId == crew.Id);
                if (pressureCount > 0)
                {
                    Assert.That(pressureAssessment.HealthyBefore, Is.EqualTo(3));
                    Assert.That(pressureAssessment.LivingAfter, Is.EqualTo(3 - pressureFatal));
                    Assert.That(pressureAssessment.SevereAfter, Is.EqualTo(pressureSevere));
                }
                else
                    Assert.That(pressureAssessment, Is.Null);
                var fragmentPlan = result.FragmentCrewPlans.Single(item => item.Source.IsOrigin == isOrigin);
                Assert.That(fragmentPlan.Allocation.Shelter.OccupyingPersonnel, Is.EqualTo(3 - pressureFatal));
                var fragmentAssessment = fragmentPlan.InjuryAssessments.SingleOrDefault();
                if (fragmentCount > 0)
                {
                    Assert.That(fragmentAssessment.BrigadeId, Is.EqualTo(crew.Id));
                    Assert.That(fragmentAssessment.HealthyBefore, Is.EqualTo(3 - pressureFatal - pressureSevere));
                    Assert.That(fragmentAssessment.SevereBefore, Is.EqualTo(pressureSevere));
                    Assert.That(fragmentAssessment.LivingAfter, Is.EqualTo(3 - pressureFatal - fragmentCount));
                    Assert.That(crew.HealthyPersonnel, Is.EqualTo(fragmentAssessment.HealthyAfter));
                    Assert.That(crew.SeverelyWoundedPersonnel, Is.EqualTo(fragmentAssessment.SevereAfter));
                }
                else
                    Assert.That(fragmentAssessment, Is.Null);
                Assert.That(crew.CurrentPersonnel, Is.EqualTo(3 - pressureFatal - fragmentCount));
                Assert.That(crew.LightlyWoundedPersonnel, Is.Zero);
                int afterPressure = 3 - pressureFatal;
                int pressureLoss = afterPressure == 0 ? 0 : pressureFatal * 20 + pressureSevere * 10;
                int fragmentLoss = afterPressure == fragmentCount ? 0 :
                    (60 * fragmentCount + afterPressure - 1) / afterPressure;
                if (pressureAssessment != null)
                    Assert.That(pressureAssessment.MoraleAfter, Is.EqualTo(100 - pressureLoss));
                if (fragmentAssessment != null)
                    Assert.That(fragmentAssessment.MoraleBefore, Is.EqualTo(100 - pressureLoss));
                Assert.That(crew.Morale, Is.EqualTo(100 - pressureLoss - fragmentLoss));
            }
        }

        [TestCase(false, true, false, 3L, 2, 20, 0, 0, false)]
        [TestCase(true, false, false, 3L, 2, 20, 3, 0, false)]
        [TestCase(true, true, false, 3L, 2, 20, 3, 2, false)]
        [TestCase(true, true, false, 5L, 2, 20, 3, 0, false)]
        [TestCase(true, true, true, 3L, 2, 20, 3, 0, false)]
        [TestCase(true, true, true, 3L, 2, 1, 3, 1, false)]
        [TestCase(true, true, false, 3L, 20, 20, 0, 2, false)]
        [TestCase(true, false, false, 3L, 2, 20, 3, 0, true)]
        [TestCase(true, true, false, 3L, 2, 20, 3, 2, true)]
        [TestCase(true, true, false, 5L, 2, 20, 3, 0, true)]
        [TestCase(true, true, true, 3L, 2, 20, 3, 0, true)]
        [TestCase(true, true, true, 3L, 2, 1, 3, 1, true)]
        [TestCase(true, true, false, 3L, 20, 20, 0, 2, true)]
        public void InteriorFragmentCrewPlansUseOnlyConfirmedUnspentShares(bool enabled, bool neighborProtection,
            bool equipment, long resistance, int originBefore, int neighborBefore, int originCount, int neighborCount, bool applyCrew)
        {
            var budget = new BattleInteriorEffectBudget(41L, 0L, 11L, 13L);
            var profile = enabled ? new BattleInteriorFragmentCrewProfile(1L,
                CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe) : null;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    appliesOriginFragmentModuleEffect: true, resolvesNeighborFragmentProtection: neighborProtection,
                    appliesNeighborFragmentModuleEffect: equipment, fragmentCrewProfile: profile, appliesFragmentCrewEffects: applyCrew),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3, new CrewShelterFeatureDefinition(2));
            var neighbor = Install(defender, 2, new CrewShelterFeatureDefinition(2));
            var firstCrew = new Brigade(11, BrigadeType.Mechanic, 3, 3);
            var secondCrew = new Brigade(12, BrigadeType.Mechanic, 3, 3);
            Assert.That(defender.TryAddBrigade(firstCrew), Is.True);
            Assert.That(defender.TryAddBrigade(secondCrew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(firstCrew.Id, origin.Id).IsSuccess, Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(secondCrew.Id, neighbor.Id).IsSuccess, Is.True);
            origin.ApplyDamage(origin.CurrentDurability - originBefore);
            neighbor.ApplyDamage(neighbor.CurrentDurability - neighborBefore);
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.fragments.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.fragments.partition", 100L, resistance, resistance, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            Assert.That(result.PressureCrewPlans, Is.Empty);
            Assert.That(result.PlannedOriginFragmentCrewUnits, Is.EqualTo(originCount));
            Assert.That(result.PlannedNeighborFragmentCrewUnits, Is.EqualTo(neighborCount));
            Assert.That(result.PlannedFragmentCrewUnits, Is.EqualTo(originCount + neighborCount));
            Assert.That(result.PlannedOriginFragmentCrewUnits, Is.LessThanOrEqualTo(result.PendingFragmentUnits + result.AppliedOriginFragmentCrewUnits));
            Assert.That(result.PlannedNeighborFragmentCrewUnits, Is.LessThanOrEqualTo(result.FragmentAvailableUnits));
            Assert.That(result.AppliedOriginFragmentCrewUnits, Is.EqualTo(applyCrew ? originCount : 0));
            Assert.That(result.AppliedNeighborFragmentCrewUnits, Is.EqualTo(applyCrew ? neighborCount : 0));
            Assert.That(result.FragmentUnspentUnits + result.AppliedNeighborFragmentCrewUnits, Is.EqualTo(result.FragmentAvailableUnits));
            foreach (var item in result.FragmentCrewPlans)
            {
                Assert.That(item.ReservedUnits + item.UnreservedUnits, Is.EqualTo(item.AvailableUnits));
                Assert.That(item.InjuryAssessments.Sum(value => value.Outcomes.Total), Is.EqualTo(item.ReservedUnits));
                if (!applyCrew)
                    foreach (var assessment in item.InjuryAssessments)
                    {
                        Assert.That(defender.TryGetBrigade(assessment.BrigadeId, out var crew), Is.True);
                        AssertPublishedInjuryCannotBeApplied(crew, assessment);
                    }
                if (item.Source.IsOrigin)
                {
                    Assert.That(item.OriginEffect, Is.SameAs(result.OriginFragmentModuleEffect));
                    Assert.That(item.AvailableUnits, Is.EqualTo(item.OriginEffect.RemainingUnits));
                    Assert.That(item.Allocation.ShelteredBudget.Total, Is.Zero); // destroyed by equipment effect
                }
                else
                {
                    Assert.That(item.NeighborProtection, Is.SameAs(result.NeighborFragmentShares.Single()));
                    var matchedEffect = result.NeighborFragmentModuleEffects.SingleOrDefault(effect =>
                        ReferenceEquals(effect.Source, item.NeighborProtection));
                    if (matchedEffect == null)
                        Assert.That(item.NeighborEquipmentEffect, Is.Null);
                    else
                        Assert.That(item.NeighborEquipmentEffect, Is.SameAs(matchedEffect));
                    Assert.That(item.AvailableUnits, Is.EqualTo(item.NeighborProtection.AvailableUnits -
                        (item.NeighborEquipmentEffect?.AppliedUnits ?? 0L)));
                    Assert.That(item.Allocation.ShelteredBudget.Total, Is.EqualTo(equipment ? 0 : 1));
                }
            }
            Assert.That(firstCrew.HealthyPersonnel, Is.EqualTo(3 - (applyCrew ? originCount : 0)));
            Assert.That(secondCrew.HealthyPersonnel, Is.EqualTo(3 - (applyCrew ? neighborCount : 0)));
            Assert.That(firstCrew.SeverelyWoundedPersonnel, Is.EqualTo(applyCrew ? originCount : 0));
            Assert.That(secondCrew.LightlyWoundedPersonnel, Is.EqualTo(applyCrew && !equipment && neighborCount > 0 ? 1 : 0));
            Assert.That(firstCrew.CurrentPersonnel, Is.EqualTo(3));
            Assert.That(secondCrew.CurrentPersonnel, Is.EqualTo(3));
            Assert.That(firstCrew.Morale, Is.EqualTo(100));
            Assert.That(secondCrew.Morale, Is.EqualTo(100));
            Assert.That(result.AbsorbedUnits + result.AppliedModuleUnits + result.AppliedFragmentModuleUnits +
                result.AvailableUnits + result.FragmentAbsorbedUnits + result.FragmentUnspentUnits + result.AppliedFragmentCrewUnits +
                result.AppliedPressureModuleUnits + result.PressureRemainingUnits + result.UnresolvedUnits, Is.EqualTo(41L));
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(ResolveFire().InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(firstCrew.HealthyPersonnel, Is.EqualTo(3 - (applyCrew ? originCount : 0)));
            Assert.That(secondCrew.HealthyPersonnel, Is.EqualTo(3 - (applyCrew ? neighborCount : 0)));
        }

        [TestCase(true, 20, 3L, 5L, 2L)]
        [TestCase(true, 2, 3L, 2L, 2L)]
        [TestCase(true, 20, 25L, 5L, 0L)]
        [TestCase(false, 20, 3L, 0L, 0L)]
        public void CategorizedInteriorEquipmentUsesOnlyReachedStructuralRemainder(bool categorized,
            int originBefore, long resistance, long originApplied, long neighborApplied)
        {
            var budget = categorized ? new BattleInteriorEffectBudget(41L, 10L, 11L, 13L) : null;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var neighbor = Install(defender, 2);
            Assert.That(origin.CurrentDurability, Is.GreaterThanOrEqualTo(originBefore));
            origin.ApplyDamage(origin.CurrentDurability - originBefore);
            int neighborBefore = neighbor.CurrentDurability;
            Assert.That(neighborBefore, Is.GreaterThanOrEqualTo(neighborApplied));
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.equipment.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.equipment.partition", 100L, resistance, resistance, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            Assert.That(result.Shares.Count, Is.EqualTo(2));
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - originApplied));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - neighborApplied));
            Assert.That(result.AppliedModuleUnits, Is.EqualTo(originApplied + neighborApplied));
            Assert.That(result.ProtectionAvailableUnits, Is.EqualTo(result.Shares.Sum(item => item.AvailableUnits)));
            Assert.That(result.AvailableUnits + result.AppliedModuleUnits, Is.EqualTo(result.ProtectionAvailableUnits));
            Assert.That(result.AbsorbedUnits + result.AppliedModuleUnits + result.AvailableUnits + result.UnresolvedUnits,
                Is.EqualTo(41L));
            if (categorized)
            {
                var effect = result.ModuleEffects.Single(item => item.ModuleId == origin.Id);
                Assert.That(effect.Source, Is.SameAs(result.Shares.Single(item => item.Share.IsOrigin)));
                Assert.That(effect.DurabilityBefore, Is.EqualTo(originBefore));
                Assert.That(effect.DurabilityAfter, Is.EqualTo(origin.CurrentDurability));
                Assert.That(effect.RemainingUnits, Is.EqualTo(5L - originApplied));
                Assert.That(result.ModuleEffects.Count, Is.EqualTo(neighborApplied > 0L ? 2 : 1));
                Assert.That(result.PendingFragmentUnits, Is.EqualTo(11L));
                Assert.That(result.PendingPressureUnits, Is.EqualTo(13L));
            }
            else
                Assert.That(result.ModuleEffects, Is.Empty);
            Assert.Throws<NotSupportedException>(() =>
                ((IList<BattleInteriorModuleEffectResolution>)result.ModuleEffects).Clear());
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            var later = ResolveFire();
            Assert.That(later.IsSuccess, Is.True);
            Assert.That(later.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - originApplied));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - neighborApplied));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(true, 0L, 20, 11L, 5L)]
        [TestCase(true, 0L, 2, 11L, 2L)]
        [TestCase(true, 10L, 20, 11L, 5L)]
        [TestCase(true, 10L, 2, 11L, 0L)]
        [TestCase(true, 0L, 20, 1L, 0L)]
        [TestCase(false, 0L, 20, 11L, 0L)]
        public void OriginFragmentEquipmentUsesSeparateLocalShare(bool enabled, long structural,
            int originBefore, long fragments, long expectedApplied)
        {
            var budget = new BattleInteriorEffectBudget(41L, structural, fragments, 13L);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    appliesOriginFragmentModuleEffect: enabled),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var neighbor = Install(defender, 2);
            Assert.That(origin.CurrentDurability, Is.GreaterThanOrEqualTo(originBefore));
            origin.ApplyDamage(origin.CurrentDurability - originBefore);
            int neighborBefore = neighbor.CurrentDurability;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.fragments.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.fragments.partition", 100L, 3L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            Assert.That(result.Shares.Count, Is.EqualTo(2));
            long originStructural = Math.Min(structural / 2L, originBefore);
            long neighborStructural = Math.Min(Math.Max(0L, structural / 2L - 3L), neighborBefore);
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - originStructural - expectedApplied));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - neighborStructural));
            Assert.That(result.AppliedModuleUnits, Is.EqualTo(originStructural + neighborStructural));
            Assert.That(result.AppliedFragmentModuleUnits, Is.EqualTo(expectedApplied));
            Assert.That(result.PendingFragmentUnits, Is.EqualTo(fragments - expectedApplied));
            Assert.That(result.PendingPressureUnits + result.LocalizedPressureUnits, Is.EqualTo(13L));
            Assert.That(result.AbsorbedUnits + result.AppliedModuleUnits + result.AppliedFragmentModuleUnits +
                result.AvailableUnits + result.UnresolvedUnits, Is.EqualTo(41L));
            Assert.That(result.AllocationUnresolvedUnits + result.PendingFragmentUnits + result.UnassignedEffectUnits +
                result.LocalizedPressureUnits + result.PendingPressureUnits, Is.EqualTo(result.UnresolvedUnits));
            var effect = result.OriginFragmentModuleEffect;
            if (enabled && fragments / 2L > 0L)
            {
                Assert.That(effect, Is.Not.Null);
                Assert.That(effect.Source, Is.SameAs(result.Plan.Shares.Single(item => item.IsOrigin)));
                Assert.That(effect.ModuleId, Is.EqualTo(origin.Id));
                Assert.That(effect.ReservedUnits, Is.EqualTo(fragments / 2L));
                Assert.That(effect.DurabilityBefore, Is.EqualTo(originBefore - originStructural));
                Assert.That(effect.DurabilityAfter, Is.EqualTo(origin.CurrentDurability));
                Assert.That(effect.RemainingUnits, Is.EqualTo(effect.ReservedUnits - expectedApplied));
            }
            else
                Assert.That(effect, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            var later = ResolveFire();
            Assert.That(later.IsSuccess, Is.True);
            Assert.That(later.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - originStructural - expectedApplied));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - neighborStructural));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(true, false, 3L, 3L, 2L, -1, 0L)]
        [TestCase(true, false, 5L, 5L, 0L, -1, 0L)]
        [TestCase(true, false, 25L, 5L, 0L, -1, 0L)]
        [TestCase(false, false, 3L, 0L, 0L, -1, 0L)]
        [TestCase(true, true, 3L, 3L, 2L, -1, 2L)]
        [TestCase(true, true, 3L, 3L, 2L, 1, 1L)]
        [TestCase(true, true, 3L, 3L, 2L, 0, 0L)]
        [TestCase(true, true, 5L, 5L, 0L, -1, 0L)]
        public void NeighborFragmentsResolveIndependentProtectionAndOptInEquipment(bool enabled, bool equipment,
            long resistance, long absorbed, long available, int neighborCap, long expectedApplied)
        {
            var budget = new BattleInteriorEffectBudget(41L, 0L, 11L, 13L);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    appliesOriginFragmentModuleEffect: true, resolvesNeighborFragmentProtection: enabled,
                    appliesNeighborFragmentModuleEffect: equipment),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var neighbor = Install(defender, 2);
            int originBefore = origin.CurrentDurability;
            if (neighborCap >= 0)
            {
                Assert.That(neighbor.CurrentDurability, Is.GreaterThanOrEqualTo(neighborCap));
                neighbor.ApplyDamage(neighbor.CurrentDurability - neighborCap);
            }
            int neighborBefore = neighbor.CurrentDurability;
            Assert.That(originBefore, Is.GreaterThanOrEqualTo(5));
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.neighbor.fragments.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.neighbor.fragments.partition", 100L, resistance, resistance, 1)), Is.True);
            var edge = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(3, 0));
            Assert.That(defender.TryConfigurePartitionIsolation(edge, BattleInteriorIsolationState.Isolated), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            Assert.That(result.Shares.Count, Is.EqualTo(2));
            Assert.That(result.Shares.All(item => item.Share.AllocatedUnits == 0L), Is.True);
            Assert.That(result.AbsorbedUnits, Is.Zero);
            Assert.That(result.AppliedModuleUnits, Is.Zero);
            Assert.That(result.AppliedOriginFragmentModuleUnits, Is.EqualTo(5L));
            Assert.That(result.AppliedNeighborFragmentModuleUnits, Is.EqualTo(expectedApplied));
            Assert.That(result.AppliedFragmentModuleUnits, Is.EqualTo(5L + expectedApplied));
            Assert.That(result.FragmentAbsorbedUnits, Is.EqualTo(absorbed));
            Assert.That(result.FragmentProtectionAvailableUnits, Is.EqualTo(available));
            Assert.That(result.FragmentAvailableUnits, Is.EqualTo(available - expectedApplied));
            Assert.That(result.PendingFragmentUnits, Is.EqualTo(11L - 5L - absorbed - available));
            Assert.That(result.LocalizedPressureUnits, Is.EqualTo(6L));
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - 5));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - expectedApplied));
            Assert.That(result.AbsorbedUnits + result.AppliedModuleUnits + result.AppliedFragmentModuleUnits +
                result.AvailableUnits + result.FragmentAbsorbedUnits + result.FragmentAvailableUnits +
                result.UnresolvedUnits, Is.EqualTo(41L));
            Assert.That(result.AllocationUnresolvedUnits + result.PendingFragmentUnits + result.UnassignedEffectUnits +
                result.LocalizedPressureUnits + result.PendingPressureUnits, Is.EqualTo(result.UnresolvedUnits));
            if (enabled)
            {
                var share = result.NeighborFragmentShares.Single();
                Assert.That(share.Share.ModuleId, Is.EqualTo(neighbor.Id));
                Assert.That(share.Share.AllocatedUnits, Is.EqualTo(5L));
                Assert.That(share.Status, Is.EqualTo(available > 0L ? BattleInteriorAreaShareStatus.Reached :
                    BattleInteriorAreaShareStatus.Absorbed));
                Assert.That(share.PartitionContacts.Count, Is.EqualTo(1));
                Assert.That(share.PartitionContact.Partition.Value, Is.EqualTo(edge));
                Assert.That(share.AbsorbedUnits, Is.EqualTo(absorbed));
                Assert.That(share.AvailableUnits, Is.EqualTo(available));
            }
            else
                Assert.That(result.NeighborFragmentShares, Is.Empty);
            if (equipment && available > 0L)
            {
                var effect = result.NeighborFragmentModuleEffects.Single();
                Assert.That(effect.Source, Is.SameAs(result.NeighborFragmentShares.Single()));
                Assert.That(effect.ModuleId, Is.EqualTo(neighbor.Id));
                Assert.That(effect.DurabilityBefore, Is.EqualTo(neighborBefore));
                Assert.That(effect.DurabilityAfter, Is.EqualTo(neighbor.CurrentDurability));
                Assert.That(effect.AppliedUnits, Is.EqualTo(expectedApplied));
                Assert.That(effect.RemainingUnits, Is.EqualTo(available - expectedApplied));
            }
            else
                Assert.That(result.NeighborFragmentModuleEffects, Is.Empty);
            Assert.Throws<NotSupportedException>(() =>
                ((IList<BattleInteriorModuleEffectResolution>)result.NeighborFragmentModuleEffects).Clear());
            Assert.That(defender.TryGetPartitionArmor(edge, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(100L - absorbed));
            Assert.Throws<NotSupportedException>(() =>
                ((IList<BattleInteriorAreaShareResolution>)result.NeighborFragmentShares).Clear());
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(ResolveFire().InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(defender.TryGetPartitionArmor(edge, out var laterArmor), Is.True);
            Assert.That(laterArmor.CurrentIntegrity, Is.EqualTo(100L - absorbed));
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore - 5));
            Assert.That(neighbor.CurrentDurability, Is.EqualTo(neighborBefore - expectedApplied));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(0L, 3L, 2L)]
        [TestCase(10L, 0L, 5L)]
        public void SharedInteriorPathReadsCurrentPartitionProtection(long structural,
            long fragmentAbsorbed, long fragmentAvailable)
        {
            var budget = new BattleInteriorEffectBudget(41L, structural, 11L, 13L);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 204m, 204m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(12L, 41L, 0L, 15m, interiorEffectBudget: budget,
                    resolvesInteriorPressureDelivery: true, resolvesNeighborFragmentProtection: true,
                    appliesOriginFragmentModuleEffect: true),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.shared.path.hull", 100L, 5L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.shared.path.partition", 3L, 3L, 3L, 1)), Is.True);
            var edge = new GridBoundarySegment(new GridPosition(2, 0), new GridPosition(3, 0));
            Assert.That(defender.TryConfigurePartitionIsolation(edge, BattleInteriorIsolationState.Isolated), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var result = phase.InteriorAreaProtectionResolutions.Single();
            var pressure = result.PressureShares.Single(item => !item.Share.IsOrigin);
            var structure = result.Shares.Single(item => !item.Share.IsOrigin);
            var fragment = result.NeighborFragmentShares.Single();
            Assert.That(pressure.Status, Is.EqualTo(BattleInteriorPressureShareStatus.Localized));
            Assert.That(pressure.Share, Is.SameAs(structure.Share));
            Assert.That(fragment.Share, Is.Not.SameAs(structure.Share));
            Assert.That(fragment.Share.ClosestPoint, Is.EqualTo(structure.Share.ClosestPoint));
            Assert.That(structure.AbsorbedUnits, Is.EqualTo(structural == 0L ? 0L : 3L));
            Assert.That(structure.PartitionContacts.Count, Is.EqualTo(structural == 0L ? 0 : 1));
            Assert.That(fragment.PartitionContacts.Count, Is.EqualTo(1));
            Assert.That(fragment.PartitionContact.Partition.Value, Is.EqualTo(edge));
            Assert.That(fragment.AbsorbedUnits, Is.EqualTo(fragmentAbsorbed));
            Assert.That(fragment.AvailableUnits, Is.EqualTo(fragmentAvailable));
            Assert.That(defender.TryGetPartitionArmor(edge, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.Zero);
            Assert.That(ResolveFire().InteriorAreaProtectionResolutions, Is.Empty);
        }

        [TestCase(2L, false)]
        [TestCase(12L, true)]
        public void InteriorAreaEventRespectsShieldAndPhaseOwnership(long incoming, bool releases)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 1,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 193m, 190m,
                    releasesPayloadOnInteriorEntry: true),
                impactProfile: new WeaponImpactProfile(incoming, 41L, 0L, 4m),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.interior.shield", 100L, 5L, 5L, 1)), Is.True);
            var face = new BastionHullFace(new GridPosition(3, 0), GridDirection.Right);
            var shield = Install(defender, 2, new ShieldModuleFeatureDefinition(
                new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 1, 10));
            StartPlanning(actionPhaseCount: 5);
            Assert.That(_battle.TryRequestShieldConfiguration(_battle.CurrentTime, _second.Participant.Id,
                shield.Id, ShieldCoverageMode.Global, null), Is.True);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(284m, 5m)), phase: 3)));
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(ResolveFire().IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10L));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            var impact = phase.DeliveryImpactResolutions.Single();
            var path = impact.DirectedPath;
            var reaction = path.Entries[0].ShieldReaction;
            Assert.That(reaction.Contact.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
            Assert.That(reaction.Status, Is.EqualTo(releases ? BattleShieldPayloadStatus.ContinueDirected :
                BattleShieldPayloadStatus.Stopped));
            Assert.That(path.Status, Is.EqualTo(releases ? BattleDirectedPathStatus.InteriorPayloadReleased :
                BattleDirectedPathStatus.Stopped));
            Assert.That(path.Entries.Count, Is.EqualTo(releases ? 2 : 1));
            Assert.That(phase.ReleasedAreaEffects, Is.Empty);
            Assert.That(phase.AreaProtectionResolutions, Is.Empty);
            Assert.That(phase.InteriorPayloadReleases.Count, Is.EqualTo(releases ? 1 : 0));
            Assert.That(phase.InteriorAreaPlans.Count, Is.EqualTo(releases ? 1 : 0));
            Assert.That(phase.InteriorAreaProtectionResolutions.Count, Is.EqualTo(releases ? 1 : 0));
            if (releases)
            {
                var effect = phase.InteriorPayloadReleases.Single();
                Assert.That(effect.Entry.Boundary, Is.SameAs(path.Entries[1]));
                Assert.That(effect.Entry.Boundary.IncomingUnits, Is.EqualTo(reaction.RemainingDirectedUnits.Value));
                Assert.That(impact.RemainingExplosiveUnits, Is.Zero);
                var protection = phase.InteriorAreaProtectionResolutions.Single();
                Assert.That(protection.Plan.Effect, Is.SameAs(effect));
                Assert.That(protection.AbsorbedUnits + protection.AvailableUnits + protection.UnresolvedUnits,
                    Is.EqualTo(effect.ExplosiveUnits));
            }
            else
                Assert.That(impact.RemainingExplosiveUnits, Is.EqualTo(41L));
            Assert.That(defender.TryGetBaseArmor(face, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(releases ? 95L : 100L));
            Assert.That(_battle.ActiveDirectFlights, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastInteriorAreaPlans, Is.SameAs(phase.InteriorAreaPlans));
            Assert.That(_battle.LastInteriorAreaProtectionResolutions, Is.SameAs(phase.InteriorAreaProtectionResolutions));
            Assert.That(_battle.LastDeliveryImpactResolutions, Is.SameAs(phase.DeliveryImpactResolutions));
            Assert.That(defender.TryGetBaseArmor(face, out var unchanged), Is.True);
            Assert.That(unchanged.CurrentIntegrity, Is.EqualTo(armor.CurrentIntegrity));
            var later = ResolveFire();
            Assert.That(later.IsSuccess, Is.True);
            Assert.That(later.InteriorPayloadReleases, Is.Empty);
            Assert.That(later.InteriorAreaPlans, Is.Empty);
            Assert.That(later.InteriorAreaProtectionResolutions, Is.Empty);
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1999));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        private BattleSpatialPhaseResult ResolveFire(params BattleFireSourceRequest[] sources) =>
            _scenario.ResolveFire(sources);

        private void StartPlanning(BrigadeWorkProfileCatalog profiles = null, BattleParticipant additionalParticipant = null,
            int actionPhaseCount = TurnCycle.DefaultActionPhaseCount, ulong randomSeed = 0UL) =>
            _scenario.StartPlanning(profiles, additionalParticipant, actionPhaseCount, randomSeed);

        private void OpenBudgets() => _scenario.OpenBudgets();

        private BattleFirePlanEntry Entry(Shooter shooter, BattleFireOrder order = null) => _scenario.Entry(shooter, order);

        private void ConfirmFire(params BattleFirePlanEntry[] entries) => _scenario.ConfirmFire(entries);

        private BattleFireSourceRequest[] ConfirmedSources() => _scenario.ConfirmedSources();

        private BattleFireOrder Order(Shooter source, Guid? id = null, BattleAimTarget aim = null, int turn = 1, int phase = 1) =>
            _scenario.Order(source, id, aim, turn, phase);

        private static Shooter CreateShooter(Guid id, decimal x, BattleFacing facing, bool magazine = false,
            WeaponDeliveryProfile deliveryProfile = null, WeaponDeliveryMode deliveryMode = WeaponDeliveryMode.InstantBeam,
            WeaponImpactProfile impactProfile = null, WeaponAimSector aimSector = null,
            WeaponAimModes aimModes = WeaponAimModes.PointAndArea, int aimingPhases = 0,
            WeaponAccuracyProfile accuracyProfile = null, bool exteriorWeapon = false, bool configureAnchor = true,
            bool portWeapon = false, int roundsPerShot = 100) =>
            FirePhaseScenario.CreateShooter(id, x, facing, magazine, deliveryProfile, deliveryMode, impactProfile,
                aimSector, aimModes, aimingPhases, accuracyProfile, exteriorWeapon, configureAnchor, portWeapon, roundsPerShot);

        private static ModuleInstance Install(Bastion bastion, int x, params IModuleFeatureDefinition[] features) =>
            FirePhaseScenario.Install(bastion, x, features);

        private static void AssertPublishedInjuryCannotBeApplied(Brigade crew, CrewBrigadeInjuryAssessment assessment) =>
            FirePhaseScenario.AssertPublishedInjuryCannotBeApplied(crew, assessment);
    }
}
