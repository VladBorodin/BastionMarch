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
    public sealed class TerminalBeamPhaseTests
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

        [TestCase(2L, true, 20, true, 0L)]
        [TestCase(7L, true, 20, true, 0L)]
        [TestCase(12L, true, 20, true, 4L)]
        [TestCase(12L, true, 2, true, 2L)]
        [TestCase(12L, false, 20, true, 0L)]
        [TestCase(12L, true, 20, false, 0L)]
        public void TerminalBeamModuleEffectUsesOnlyFinalReservedUnits(long units, bool enabled,
            int before, bool installed, long expectedApplied)
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 204m),
                impactProfile: new WeaponImpactProfile(0L, 0L, units, appliesTerminalBeamModuleEffect: enabled),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var endpoint = installed ? Install(defender, 2) : null;
            int originBefore = origin.CurrentDurability;
            if (endpoint != null)
                endpoint.ApplyDamage(endpoint.CurrentDurability - before);
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.terminal.beam.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.terminal.beam.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore));
            if (endpoint != null)
                Assert.That(endpoint.CurrentDurability, Is.EqualTo(before - expectedApplied));
            Assert.That(phase.TerminalBeamModuleEffects.Count, Is.EqualTo(expectedApplied > 0L ? 1 : 0));
            Assert.That(_battle.LastTerminalBeamModuleEffects, Is.SameAs(phase.TerminalBeamModuleEffects));
            if (expectedApplied > 0L)
            {
                var effect = phase.TerminalBeamModuleEffects.Single();
                Assert.That(effect.ModuleId, Is.EqualTo(endpoint.Id));
                Assert.That(effect.Impact, Is.SameAs(phase.InstantBeamSteps.Single().ImpactResolution));
                Assert.That(effect.ReservedUnits, Is.EqualTo(4L));
                Assert.That(effect.AppliedUnits, Is.EqualTo(expectedApplied));
                Assert.That(effect.RemainingUnits, Is.EqualTo(4L - expectedApplied));
                Assert.That(effect.DurabilityBefore, Is.EqualTo(before));
                Assert.That(effect.DurabilityAfter, Is.EqualTo(endpoint.CurrentDurability));
            }
            Assert.Throws<NotSupportedException>(() =>
                ((IList<BattleTerminalBeamModuleEffectResolution>)phase.TerminalBeamModuleEffects).Clear());
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(_battle.LastTerminalBeamModuleEffects, Is.SameAs(phase.TerminalBeamModuleEffects));
            var later = ResolveFire();
            Assert.That(later.IsSuccess, Is.True);
            Assert.That(later.TerminalBeamModuleEffects, Is.Empty);
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore));
            if (endpoint != null)
                Assert.That(endpoint.CurrentDurability, Is.EqualTo(before - expectedApplied));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void SendFromDamagedButSurvivingModuleCompletesWithConfirmedFire()
        {
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 204m),
                impactProfile: new WeaponImpactProfile(0L, 0L, 12L, appliesTerminalBeamModuleEffect: true),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var endpoint = Install(defender, 2);
            var crew = new Brigade(11, BrigadeType.Mechanic, 2, 3);
            Assert.That(defender.TryAddBrigade(crew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(crew.Id, endpoint.Id).IsSuccess, Is.True);
            endpoint.ApplyDamage(endpoint.CurrentDurability - 20);
            int originBefore = origin.CurrentDurability;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.terminal.beam.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.terminal.beam.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            var shot = Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m))));
            ConfirmFire(shot);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            var localPoint = new BattlePosition(0m, 0m);
            var external = new BattleParticipant(Guid.NewGuid(), _second.Participant.SideId, "Crew",
                _second.Participant.ToBattlePosition(localPoint));
            var send = BattleBrigadeTransferRequest.Send(_second.Participant.Id, crew.Id, endpoint.Id,
                external, new BattleBrigadeTransferAccess(localPoint, 0m));
            var transfers = new[] { send };
            var moves = Array.Empty<BattleMoveRequest>();
            var previousSpace = _battle.Space;
            Assert.That(_battle.AssessFirePhase(time, moves, sources, transfers).IsReady, Is.True);
            Assert.That(endpoint.CurrentDurability, Is.EqualTo(20));
            Assert.That(defender.IsBrigadeExternal(crew.Id), Is.False);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_battle.FireJournal, Is.Empty);
            AssertUnchanged(time, previousSpace);

            var result = ResolveFireAt(time, moves, sources, transfers);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(shot.Order.OrderId));
            Assert.That(result.FireAssessment.FailedOrders, Is.Empty);
            var effect = result.TerminalBeamModuleEffects.Single();
            Assert.That(effect.ModuleId, Is.EqualTo(endpoint.Id));
            Assert.That(effect.AppliedUnits, Is.EqualTo(4L));
            Assert.That(endpoint.CurrentDurability, Is.EqualTo(16));
            Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore));
            Assert.That(defender.IsBrigadeExternal(crew.Id), Is.True);
            Assert.That(defender.TryGetBrigade(crew.Id, out var owned), Is.True);
            Assert.That(owned, Is.SameAs(crew));
            Assert.That(crew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(crew.HealthyPersonnel, Is.EqualTo(2));
            CollectionAssert.DoesNotContain(endpoint.OccupyingBrigadeIds, crew.Id);
            Assert.That(previousSpace.TryGetParticipant(external.Id, out _), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(external.Id, out _), Is.True);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources, transfers));
            Assert.That(endpoint.CurrentDurability, Is.EqualTo(16));
            Assert.That(defender.IsBrigadeExternal(crew.Id), Is.True);
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void SamePhaseImpactCancelsOnlyInvalidatedTransfer(bool returning, bool totalLoss)
        {
            var crewProfile = totalLoss ? new BattleTerminalBeamCrewProfile(1L,
                CrewImpactOutcomeKind.Fatal, CrewImpactOutcomeKind.Fatal) : null;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 204m),
                impactProfile: new WeaponImpactProfile(0L, 0L, 12L, appliesTerminalBeamModuleEffect: true,
                    terminalBeamCrewProfile: crewProfile, appliesTerminalBeamCrewEffects: totalLoss),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var endpoint = Install(defender, 2);
            var crew = new Brigade(11, BrigadeType.Mechanic, 2, 3);
            var independentCrew = new Brigade(12, BrigadeType.Mechanic, 2, 3);
            Assert.That(defender.TryAddBrigade(crew), Is.True);
            Assert.That(defender.TryAddBrigade(independentCrew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(crew.Id, endpoint.Id).IsSuccess, Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(independentCrew.Id, origin.Id).IsSuccess, Is.True);
            endpoint.ApplyDamage(endpoint.CurrentDurability - 2);
            var localPoint = new BattlePosition(0m, 0m);
            var access = new BattleBrigadeTransferAccess(localPoint, 0m);
            // The returning participant is already in battle space. Give it a
            // known envelope behind the target so the delivery path is complete.
            var external = new BattleParticipant(Guid.NewGuid(), _second.Participant.SideId, "Crew",
                _second.Participant.ToBattlePosition(localPoint), new BattleGeometry(2m, 2m, BattleFacing.Right));
            var independentExternal = new BattleParticipant(Guid.NewGuid(), _second.Participant.SideId, "Other crew",
                _second.Participant.ToBattlePosition(new BattlePosition(40m, 0m)));
            if (returning)
                Assert.That(defender.TrySendBrigadeOutside(crew.Id, endpoint.Id, external.Id).IsSuccess, Is.True);
            var invalidated = returning
                ? BattleBrigadeTransferRequest.Return(_second.Participant.Id, crew.Id, external.Id, endpoint.Id, access)
                : BattleBrigadeTransferRequest.Send(_second.Participant.Id, crew.Id, endpoint.Id, external, access);
            var independent = BattleBrigadeTransferRequest.Send(_second.Participant.Id, independentCrew.Id,
                origin.Id, independentExternal, new BattleBrigadeTransferAccess(new BattlePosition(40m, 0m), 0m));
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.terminal.beam.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.terminal.beam.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(additionalParticipant: returning ? external : null, actionPhaseCount: 4);
            var shot = Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m))));
            ConfirmFire(shot);
            OpenBudgets();
            var time = _battle.CurrentTime;
            var sources = ConfirmedSources();
            var moves = Array.Empty<BattleMoveRequest>();
            var transfers = new[] { independent, invalidated };
            var previousSpace = _battle.Space;
            Assert.That(_battle.AssessFirePhase(time, moves, sources, transfers).IsReady, Is.True);
            Assert.That(endpoint.CurrentDurability, Is.EqualTo(2));
            AssertUnchanged(time, previousSpace);

            var result = ResolveFireAt(time, moves, sources, transfers);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.FailedTransfer, Is.Null);
            Assert.That(result.TransferFailureReason, Is.EqualTo(BattleBrigadeTransferFailureReason.None));
            Assert.That(endpoint.CurrentDurability, Is.Zero, "The fixture must destroy the transfer module.");
            Assert.That(result.TerminalBeamModuleEffects.Single().AppliedUnits, Is.EqualTo(2L));
            Assert.That(result.TransferOutcomes.Count, Is.EqualTo(2));
            var cancelled = result.TransferOutcomes.Single(item => item.BrigadeId == crew.Id);
            Assert.That(cancelled.Status, Is.EqualTo(BattleBrigadeTransferOutcomeStatus.Cancelled));
            Assert.That(cancelled.Kind, Is.EqualTo(invalidated.Kind));
            Assert.That(cancelled.OwnerParticipantId, Is.EqualTo(_second.Participant.Id));
            Assert.That(cancelled.ModuleId, Is.EqualTo(endpoint.Id));
            Assert.That(cancelled.ExternalParticipantId, Is.EqualTo(external.Id));
            Assert.That(cancelled.FailureReason, Is.EqualTo(totalLoss ? BattleBrigadeTransferFailureReason.BrigadeDisbanded
                : BattleBrigadeTransferFailureReason.ModuleUnavailable));
            var completed = result.TransferOutcomes.Single(item => item.BrigadeId == independentCrew.Id);
            Assert.That(completed.Status, Is.EqualTo(BattleBrigadeTransferOutcomeStatus.Completed));
            Assert.That(completed.FailureReason, Is.EqualTo(BattleBrigadeTransferFailureReason.None));
            Assert.That(crew.CurrentPersonnel, Is.EqualTo(totalLoss ? 0 : 2));
            Assert.That(defender.TryGetBrigadeOperationalState(crew.Id, out var state), Is.True);
            Assert.That(state.IsExternal, Is.EqualTo(returning));
            Assert.That(state.ExternalParticipantId, Is.EqualTo(returning ? (Guid?)external.Id : null));
            Assert.That(state.CurrentModuleId, Is.EqualTo(returning ? (Guid?)null : endpoint.Id));
            Assert.That(defender.IsBrigadeExternal(independentCrew.Id), Is.True);
            Assert.That(independentCrew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(previousSpace.TryGetParticipant(independentExternal.Id, out _), Is.False);
            Assert.That(_battle.Space.TryGetParticipant(external.Id, out _), Is.EqualTo(returning));
            Assert.That(_battle.Space.TryGetParticipant(independentExternal.Id, out _), Is.True);
            Assert.That(result.RosterChange.Space.TryGetParticipant(external.Id, out _), Is.EqualTo(returning));
            Assert.That(result.RosterChange.Space.TryGetParticipant(independentExternal.Id, out _), Is.True);
            Assert.That(_battle.Space.ParticipantCount, Is.EqualTo(previousSpace.ParticipantCount + 1));
            Assert.That(result.FireExecutions.Single().OrderId, Is.EqualTo(shot.Order.OrderId));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_first.Mount.RecordedShotCount, Is.EqualTo(1));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_second.Budget.DirectGridSpentEnergyUnits, Is.Zero);
            Assert.That(_first.Budget.IsClosed && _second.Budget.IsClosed, Is.True);
            Assert.That(_battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_first.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_second.Local.Cycle.CurrentActionPhase, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => ResolveFireAt(time, moves, sources, transfers));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(_first.Budget.DirectGridSpentEnergyUnits, Is.EqualTo(100));
            Assert.That(_battle.Space.ParticipantCount, Is.EqualTo(previousSpace.ParticipantCount + 1));
        }

        [Test]
        public void TerminalBeamCrewProfileRequiresTerminalModuleRule()
        {
            var profile = new BattleTerminalBeamCrewProfile(1L, CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe);
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(0L, 0L, 12L, terminalBeamCrewProfile: profile));
        }

        [Test]
        public void CrewApplicationRequiresItsExplicitProfile()
        {
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(0L, 0L, 12L,
                appliesTerminalBeamModuleEffect: true, appliesTerminalBeamCrewEffects: true));
            Assert.Throws<ArgumentException>(() => new WeaponImpactProfile(12L, 41L, 0L,
                interiorEffectBudget: new BattleInteriorEffectBudget(41L, 0L, 11L, 13L),
                appliesOriginFragmentModuleEffect: true, appliesFragmentCrewEffects: true));
        }

        [TestCase(12L, true, 2, true, 1L, 2, false)]
        [TestCase(12L, true, 0, true, 1L, 3, false)]
        [TestCase(12L, true, 20, true, 1L, 0, false)]
        [TestCase(12L, true, 2, true, 3L, 0, false)]
        [TestCase(12L, false, 2, true, 1L, 0, false)]
        [TestCase(7L, true, 2, true, 1L, 0, false)]
        [TestCase(12L, true, 2, false, 1L, 0, false)]
        [TestCase(12L, true, 2, true, 1L, 2, true)]
        [TestCase(12L, true, 0, true, 1L, 3, true)]
        [TestCase(12L, true, 20, true, 1L, 0, true)]
        [TestCase(12L, true, 2, true, 3L, 0, true)]
        [TestCase(7L, true, 2, true, 1L, 0, true)]
        [TestCase(12L, true, 2, false, 1L, 0, true)]
        public void TerminalBeamCrewPlanningUsesOnlyConfirmedTerminalRemainder(long units,
            bool enabled, int before, bool installed, long unitsPerOutcome, int expectedCount, bool applyCrew)
        {
            var profile = enabled ? new BattleTerminalBeamCrewProfile(unitsPerOutcome,
                CrewImpactOutcomeKind.Light, CrewImpactOutcomeKind.Severe,
                new CrewCasualtyMoraleProfile(10, 30, 60)) : null;
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 204m),
                impactProfile: new WeaponImpactProfile(0L, 0L, units, appliesTerminalBeamModuleEffect: true,
                    terminalBeamCrewProfile: profile, appliesTerminalBeamCrewEffects: applyCrew), accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var endpoint = installed ? Install(defender, 2, new CrewShelterFeatureDefinition(3)) : null;
            var originCrew = new Brigade(11, BrigadeType.Mechanic, 3, 3);
            Assert.That(defender.TryAddBrigade(originCrew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(originCrew.Id, origin.Id).IsSuccess, Is.True);
            Brigade endpointCrew = null;
            if (endpoint != null)
            {
                endpointCrew = new Brigade(12, BrigadeType.Mechanic, 3, 3);
                Assert.That(defender.TryAddBrigade(endpointCrew), Is.True);
                Assert.That(defender.TryDeployBrigadeToModule(endpointCrew.Id, endpoint.Id).IsSuccess, Is.True);
                endpoint.ApplyDamage(endpoint.CurrentDurability - before);
            }
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.terminal.beam.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.terminal.beam.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(phase.TerminalBeamModuleEffects.Sum(item => item.PlannedCrewUnits), Is.EqualTo(expectedCount * unitsPerOutcome));
            Assert.That(phase.TerminalBeamModuleEffects.Sum(item => item.AppliedCrewUnits),
                Is.EqualTo(applyCrew ? expectedCount * unitsPerOutcome : 0L));
            foreach (var effect in phase.TerminalBeamModuleEffects)
                Assert.That(effect.AppliedUnits + effect.AppliedCrewUnits + effect.UnspentUnits, Is.EqualTo(effect.ReservedUnits));
            var plans = phase.TerminalBeamModuleEffects.Where(item => item.CrewPlan != null).ToArray();
            Assert.That(plans.Length, Is.EqualTo(enabled && installed && units == 12L && before < 4 ? 1 : 0));
            foreach (var effect in plans)
            {
                var plan = effect.CrewPlan;
                Assert.That(effect.ModuleId, Is.EqualTo(endpoint.Id));
                Assert.That(plan.AvailableUnits, Is.EqualTo(effect.RemainingUnits));
                Assert.That(plan.AvailableUnits, Is.EqualTo(plan.ReservedUnits + plan.UnreservedUnits));
                Assert.That(plan.Allocation.ShelteredBudget.Total, Is.Zero);
                Assert.That(plan.Allocation.ExposedBudget.Severe, Is.EqualTo(expectedCount));
                Assert.That(plan.InjuryAssessments.Sum(item => item.Outcomes.Total), Is.EqualTo(expectedCount));
                Assert.That(plan.InjuryAssessments.All(item => item.BrigadeId == endpointCrew.Id), Is.True);
                if (!applyCrew)
                    foreach (var assessment in plan.InjuryAssessments)
                        AssertPublishedInjuryCannotBeApplied(endpointCrew, assessment);
            }
            Assert.That(originCrew.HealthyPersonnel, Is.EqualTo(3));
            if (endpointCrew != null)
            {
                Assert.That(endpointCrew.HealthyPersonnel, Is.EqualTo(3 - (applyCrew ? expectedCount : 0)));
                Assert.That(endpointCrew.SeverelyWoundedPersonnel, Is.EqualTo(applyCrew ? expectedCount : 0));
                Assert.That(endpointCrew.CurrentPersonnel, Is.EqualTo(3));
                Assert.That(endpointCrew.Morale, Is.EqualTo(100 - (applyCrew ? expectedCount * 10 : 0)));
            }
            Assert.That(ResolveFire().TerminalBeamModuleEffects, Is.Empty);
            if (endpointCrew != null)
                Assert.That(endpointCrew.SeverelyWoundedPersonnel, Is.EqualTo(applyCrew ? expectedCount : 0));
        }

        [TestCase(CrewImpactOutcomeKind.Light, true, 3, 0, 3, 90, 9L)]
        [TestCase(CrewImpactOutcomeKind.Severe, true, 3, 3, 0, 70, 9L)]
        [TestCase(CrewImpactOutcomeKind.Fatal, true, 0, 0, 0, 100, 3L)]
        [TestCase(CrewImpactOutcomeKind.Light, false, 3, 0, 0, 100, 0L)]
        public void TerminalBeamGroupUsesFreshCrewCompositionAndMorale(
            CrewImpactOutcomeKind outcome, bool applyCrew, int living, int severe, int light,
            int expectedMorale, long appliedCrewUnits)
        {
            var morale = new CrewCasualtyMoraleProfile(10, 30, 60);
            var profile = new BattleTerminalBeamCrewProfile(1L, outcome, outcome, morale);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                magazine: true, roundsPerShot: 3,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 204m),
                impactProfile: new WeaponImpactProfile(0L, 0L, 12L, appliesTerminalBeamModuleEffect: true,
                    terminalBeamCrewProfile: profile, appliesTerminalBeamCrewEffects: applyCrew),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            var origin = Install(defender, 3);
            var endpoint = Install(defender, 2);
            var crew = new Brigade(11, BrigadeType.Mechanic, 3, 3);
            Assert.That(defender.TryAddBrigade(crew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(crew.Id, endpoint.Id).IsSuccess, Is.True);
            endpoint.ApplyDamage(endpoint.CurrentDurability);
            int originBefore = origin.CurrentDurability;
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.crew.group.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.crew.group.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            OpenBudgets();
            var time = _battle.CurrentTime;
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(phase.FireExecutions.Single().Action.RoundsSpent, Is.EqualTo(3));
            Assert.That(_first.Mount.Magazine.RemainingRounds, Is.EqualTo(1997));
            Assert.That(_battle.FireJournal.Count, Is.EqualTo(1));
            Assert.That(phase.InstantBeamSteps.Count, Is.EqualTo(3));
            var effects = phase.TerminalBeamModuleEffects;
            Assert.That(effects.Count, Is.EqualTo(3));
            Assert.That(effects.Select(item => item.Impact).Distinct().Count(), Is.EqualTo(3));
            Assert.That(effects.Sum(item => item.AppliedCrewUnits), Is.EqualTo(appliedCrewUnits));
            foreach (var effect in effects)
            {
                Assert.That(effect.ModuleId, Is.EqualTo(endpoint.Id));
                Assert.That(effect.AppliedUnits + effect.AppliedCrewUnits + effect.UnspentUnits, Is.EqualTo(effect.ReservedUnits));
            }
            var assessments = effects.SelectMany(item => item.CrewPlan.InjuryAssessments).ToArray();
            Assert.That(assessments.Length, Is.EqualTo(outcome == CrewImpactOutcomeKind.Fatal ? 1 : 3));
            Assert.That(assessments[0].HealthyBefore, Is.EqualTo(3));
            Assert.That(assessments[0].MoraleBefore, Is.EqualTo(100));
            if (applyCrew && outcome != CrewImpactOutcomeKind.Fatal)
            {
                Assert.That(assessments.Skip(1).All(item => item.HealthyBefore == 0 &&
                    item.UnchangedInjuryOutcomes == 3 && item.MoraleLoss == 0 &&
                    item.MoraleBefore == expectedMorale), Is.True);
            }
            if (outcome == CrewImpactOutcomeKind.Fatal)
                Assert.That(effects.Skip(1).All(item => item.CrewPlan.Allocation.Shelter.OccupyingPersonnel == 0), Is.True);
            CheckState();
            Assert.Throws<InvalidOperationException>(() => _battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(ResolveFire().TerminalBeamModuleEffects, Is.Empty);
            CheckState();
            Assert.That(assessments[0].HealthyBefore, Is.EqualTo(3));
            Assert.That(assessments[0].MoraleBefore, Is.EqualTo(100));

            void CheckState()
            {
                Assert.That(crew.CurrentPersonnel, Is.EqualTo(living));
                Assert.That(crew.SeverelyWoundedPersonnel, Is.EqualTo(severe));
                Assert.That(crew.LightlyWoundedPersonnel, Is.EqualTo(light));
                Assert.That(crew.HealthyPersonnel, Is.EqualTo(living - severe - light));
                Assert.That(crew.Morale, Is.EqualTo(expectedMorale));
                Assert.That(origin.CurrentDurability, Is.EqualTo(originBefore));
                Assert.That(endpoint.CurrentDurability, Is.Zero);
                Assert.That(_battle.IsFaulted, Is.False);
            }
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void TerminalBeamCrewEffectsUseActualPostMovementLocation(bool entering, bool blocked)
        {
            var morale = new CrewCasualtyMoraleProfile(10, 30, 60);
            var profile = new BattleTerminalBeamCrewProfile(1L, CrewImpactOutcomeKind.Severe,
                CrewImpactOutcomeKind.Severe, morale);
            _first = CreateShooter(_first.Participant.Id, 100m, BattleFacing.Right,
                deliveryProfile: new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam, 204m),
                impactProfile: new WeaponImpactProfile(0L, 0L, 12L, appliesTerminalBeamModuleEffect: true,
                    terminalBeamCrewProfile: profile, appliesTerminalBeamCrewEffects: true),
                accuracyProfile: new WeaponAccuracyProfile(0m), exteriorWeapon: true);
            var defender = _second.Participant.Bastion;
            Install(defender, 3);
            var endpoint = Install(defender, 2);
            // This passage is behind the endpoint of the beam. Blocking the
            // movement must not change the already tested delivery geometry.
            var safe = _second.Gun;
            Assert.That(defender.TryGetModuleAdjacency(endpoint.Id, safe.Id, out var adjacency), Is.True);
            var placement = defender.TryInstallPassage(endpoint.Id, safe.Id, adjacency.SharedBoundaries[0],
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(placement.IsSuccess, Is.True);
            var crew = new Brigade(11, BrigadeType.Mechanic, 2, 3);
            var source = entering ? safe : endpoint;
            var destination = entering ? endpoint : safe;
            Assert.That(defender.TryAddBrigade(crew), Is.True);
            Assert.That(defender.TryDeployBrigadeToModule(crew.Id, source.Id).IsSuccess, Is.True);
            endpoint.ApplyDamage(endpoint.CurrentDurability - 2);
            Assert.That(defender.TryConfigureBaseArmor(new ArmorLayerDefinition("test.crew.move.hull", 100L, 50L, 5L, 1)), Is.True);
            Assert.That(defender.TryConfigurePartitionArmor(new ArmorLayerDefinition("test.crew.move.partition", 100L, 40L, 3L, 1)), Is.True);
            StartPlanning(actionPhaseCount: 4);
            Assert.That(_second.Local.TryPlanRoute(crew.Id, destination.Id, 1).IsSuccess, Is.True);
            ConfirmFire(Entry(_first, Order(_first, aim: BattleAimTarget.AtWorldPoint(new BattlePosition(294m, 5m)))));
            if (blocked)
                placement.Passage.SetState(ModulePassageState.Blocked);
            OpenBudgets();
            var phase = ResolveFire(ConfirmedSources());
            Assert.That(phase.IsSuccess, Is.True);
            Assert.That(defender.TryGetBrigadeLocation(crew.Id, out var actual), Is.True);
            Assert.That(actual.Id, Is.EqualTo((blocked ? source : destination).Id));
            bool affected = actual.Id == endpoint.Id;
            var effect = phase.TerminalBeamModuleEffects.Single();
            Assert.That(effect.ModuleId, Is.EqualTo(endpoint.Id));
            Assert.That(effect.CrewPlan.Allocation.Shelter.OccupyingPersonnel, Is.EqualTo(affected ? 2 : 0));
            Assert.That(effect.AppliedCrewUnits, Is.EqualTo(affected ? 2L : 0L));
            Assert.That(crew.CurrentPersonnel, Is.EqualTo(2));
            Assert.That(crew.SeverelyWoundedPersonnel, Is.EqualTo(affected ? 2 : 0));
            Assert.That(crew.Morale, Is.EqualTo(affected ? 70 : 100));
            Assert.That(_second.Crew.HealthyPersonnel, Is.EqualTo(2));
            Assert.That(_battle.IsFaulted, Is.False);
        }

        private BattleSpatialPhaseResult ResolveFire(params BattleFireSourceRequest[] sources) =>
            _scenario.ResolveFire(sources);

        private BattleSpatialPhaseResult ResolveFireAt(BattleTimeSnapshot time, BattleMoveRequest[] moves,
            BattleFireSourceRequest[] sources, BattleBrigadeTransferRequest[] transfers = null) =>
            _scenario.ResolveFireAt(time, moves, sources, transfers);

        private void StartPlanning(BrigadeWorkProfileCatalog profiles = null, BattleParticipant additionalParticipant = null,
            int actionPhaseCount = TurnCycle.DefaultActionPhaseCount, ulong randomSeed = 0UL) =>
            _scenario.StartPlanning(profiles, additionalParticipant, actionPhaseCount, randomSeed);

        private void OpenBudgets() => _scenario.OpenBudgets();

        private BattleFirePlanEntry Entry(Shooter shooter, BattleFireOrder order = null) => _scenario.Entry(shooter, order);

        private void ConfirmFire(params BattleFirePlanEntry[] entries) => _scenario.ConfirmFire(entries);

        private BattleFireSourceRequest[] ConfirmedSources() => _scenario.ConfirmedSources();

        private BattleFireOrder Order(Shooter source, Guid? id = null, BattleAimTarget aim = null, int turn = 1, int phase = 1) =>
            _scenario.Order(source, id, aim, turn, phase);

        private void AssertUnchanged(BattleTimeSnapshot time, BattleSpace space) => _scenario.AssertUnchanged(time, space);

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
