using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using System.Linq;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Orders;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleTurnCoordinatorTests
    {
        private static readonly Guid FirstId = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondId = new Guid("20000000-0000-0000-0000-000000000002");
        private static readonly Guid SideId = new Guid("10000000-0000-0000-0000-000000000001");

        private static BattleParticipant CreateShieldBastion(out ModuleInstance shield, bool global = false)
        {
            var bastion = new Bastion(FirstId, "Shield bastion", 4, 4);
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.shield.command", "test.shield.command.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                {
                    new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100, 10, 1, 3, 1),
                        global, new GridPosition(0, 0), 2, 10)
                });
            var placement = bastion.TryInstallModule(definition, new GridPosition(1, 2));
            Assert.That(placement.IsSuccess, Is.True);
            shield = placement.Module;
            return BattleParticipant.FromBastion(bastion, SideId, default,
                new BattleGeometry(40m, 40m, BattleFacing.Right));
        }

        [Test]
        public void ScheduledShieldConfigurationIsFrozenWithoutChangingLiveField()
        {
            var participant = CreateShieldBastion(out var shield);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 4);
            var before = shield.Shield;
            var time = battle.CurrentTime;
            var local = Local(battle, participant);
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, shield.Id, 3,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            var draft = local.PlannedShieldConfigurationOrders.Single();
            Assert.That(draft.ModuleId, Is.EqualTo(shield.Id));
            Assert.That(draft.TurnNumber, Is.EqualTo(1));
            Assert.That(draft.ActionPhase, Is.EqualTo(3));
            Assert.That(local.ConfirmedShieldConfigurationOrders, Is.Empty);
            Assert.That(shield.Shield, Is.SameAs(before));
            Confirm(battle);
            Assert.That(local.ConfirmedShieldConfigurationOrders.Single(), Is.SameAs(draft));
            Assert.That(shield.Shield, Is.SameAs(before));
            Assert.Throws<InvalidOperationException>(() => battle.TryScheduleShieldConfiguration(time,
                participant.Id, shield.Id, 2, ShieldCoverageMode.Local, GridDirection.Left));
            Assert.Throws<InvalidOperationException>(() => battle.TryCancelScheduledShieldConfiguration(
                battle.CurrentTime, participant.Id, shield.Id));
        }

        [Test]
        public void ShieldDraftReplacementAndCancellationDoNotMutateField()
        {
            var participant = CreateShieldBastion(out var shield);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 4);
            var before = shield.Shield;
            var time = battle.CurrentTime;
            var local = Local(battle, participant);
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, shield.Id, 3,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            var original = local.PlannedShieldConfigurationOrders.Single();
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, shield.Id, 2,
                ShieldCoverageMode.Local, GridDirection.Left), Is.True);
            var replacement = local.PlannedShieldConfigurationOrders.Single();
            Assert.That(replacement, Is.Not.SameAs(original));
            Assert.That(replacement.ActionPhase, Is.EqualTo(2));
            Assert.That(replacement.Direction, Is.EqualTo(GridDirection.Left));
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, shield.Id, 5,
                ShieldCoverageMode.Local, GridDirection.Up), Is.False);
            Assert.That(local.PlannedShieldConfigurationOrders.Single(), Is.SameAs(replacement));
            Assert.That(battle.TryCancelScheduledShieldConfiguration(time, participant.Id, shield.Id), Is.True);
            Assert.That(local.PlannedShieldConfigurationOrders, Is.Empty);
            Assert.That(shield.Shield, Is.SameAs(before));
        }

        [Test]
        public void ScheduledShieldChangeStartsAtEntryAndSpendsChargeOnlyOnce()
        {
            var participant = CreateShieldBastion(out var shield);
            InstallShieldTestGenerator(participant.Bastion);
            shield.SetPowerMode(ModulePowerMode.Active);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 8);
            var local = Local(battle, participant);
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, participant.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Assert.That(battle.TryScheduleShieldConfiguration(battle.CurrentTime, participant.Id, shield.Id, 6,
                ShieldCoverageMode.Local, GridDirection.Left), Is.True);
            Confirm(battle);
            for (int i = 0; i < 4; i++)
                Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Direction, Is.EqualTo(GridDirection.Up));
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Ready));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(20));
            Assert.That(local.ShieldConfigurationJournal, Is.Empty);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var entry = local.ShieldConfigurationJournal.Single();
            Assert.That(entry.Status, Is.EqualTo(ShieldConfigurationExecutionStatus.Applied));
            Assert.That(entry.Order.ActionPhase, Is.EqualTo(6));
            Assert.That(entry.Before.Field.CurrentCharge, Is.EqualTo(30));
            Assert.That(entry.After, Is.SameAs(shield.Shield));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(5));
            Assert.That(shield.Shield.Direction, Is.EqualTo(GridDirection.Left));
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(2));
            var time = battle.CurrentTime;
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(time, participant.Id, out var budget), Is.True);
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(time, participant.Id, out var again), Is.True);
            Assert.That(again, Is.SameAs(budget));
            Assert.That(shield.Shield, Is.SameAs(entry.After));
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(1));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(5));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Ready));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(15));
            Assert.That(local.ShieldConfigurationJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void ScheduledOrderIsRejectedIfModuleDestroyedBeforePhaseEntry()
        {
            var participant = CreateShieldBastion(out var shield);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 3);
            Assert.That(battle.TryScheduleShieldConfiguration(battle.CurrentTime, participant.Id, shield.Id, 2,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Confirm(battle);
            var before = shield.Shield;
            shield.ApplyDamage(shield.CurrentDurability);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var local = Local(battle, participant);
            var entry = local.ShieldConfigurationJournal.Single();
            Assert.That(entry.Status, Is.EqualTo(ShieldConfigurationExecutionStatus.Rejected));
            Assert.That(entry.Before, Is.SameAs(before));
            Assert.That(entry.After, Is.SameAs(before));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(local.ShieldConfigurationJournal.Count, Is.EqualTo(1));
        }

        [Test]
        public void ScheduledSameConfigurationDoesNotRestartSetupOrSpendCharge()
        {
            var participant = CreateShieldBastion(out var shield);
            InstallShieldTestGenerator(participant.Bastion);
            shield.SetPowerMode(ModulePowerMode.Active);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 4);
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, participant.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Assert.That(battle.TryScheduleShieldConfiguration(battle.CurrentTime, participant.Id, shield.Id, 4,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Confirm(battle);
            for (int i = 0; i < 3; i++)
                Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var entry = Local(battle, participant).ShieldConfigurationJournal.Single();
            Assert.That(entry.Status, Is.EqualTo(ShieldConfigurationExecutionStatus.Unchanged));
            Assert.That(entry.Before, Is.SameAs(entry.After));
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Ready));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10));
        }

        [Test]
        public void StandaloneFirstPhaseOrderExecutesAndSetupSurvivesTurnBoundary()
        {
            var participant = CreateShieldBastion(out var shield);
            InstallShieldTestGenerator(participant.Bastion);
            shield.SetPowerMode(ModulePowerMode.Active);
            var session = new BastionTurnSession(participant.Bastion, Profiles(), 1);
            Assert.That(session.TryScheduleShieldConfiguration(shield.Id, 1,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Assert.That(shield.Shield.Mode, Is.EqualTo(ShieldCoverageMode.Unconfigured));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ShieldConfigurationJournal.Single().Status,
                Is.EqualTo(ShieldConfigurationExecutionStatus.Applied));
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(2));
            session.ResolveCurrentPhase();
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(1));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.ShieldConfigurationJournal, Is.Empty);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(1));
            session.ResolveCurrentPhase();
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            Assert.That(session.ShieldConfigurationJournal, Is.Empty);
        }

        [Test]
        public void ShieldSchedulingRejectsInvalidOwnershipPhaseAndCapability()
        {
            var participant = CreateShieldBastion(out var shield);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 4);
            var time = battle.CurrentTime;
            var local = Local(battle, participant);
            Assert.That(battle.TryScheduleShieldConfiguration(time, SecondId, shield.Id, 2,
                ShieldCoverageMode.Local, GridDirection.Up), Is.False);
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, Guid.NewGuid(), 2,
                ShieldCoverageMode.Local, GridDirection.Up), Is.False);
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, shield.Id, 0,
                ShieldCoverageMode.Local, GridDirection.Up), Is.False);
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, shield.Id, 2,
                ShieldCoverageMode.Global, null), Is.False);
            Assert.That(battle.TryScheduleShieldConfiguration(time, participant.Id, shield.Id, 2,
                ShieldCoverageMode.Local, (GridDirection)999), Is.False);
            Assert.Throws<InvalidOperationException>(() => local.TryScheduleShieldConfiguration(shield.Id, 2,
                ShieldCoverageMode.Local, GridDirection.Up));
            Assert.That(local.PlannedShieldConfigurationOrders, Is.Empty);
        }

        [Test]
        public void StandaloneShieldPlanFreezesAndClearsAtNextTurn()
        {
            var participant = CreateShieldBastion(out var shield);
            var session = new BastionTurnSession(participant.Bastion, Profiles(), 4);
            Assert.That(session.TryScheduleShieldConfiguration(shield.Id, 2,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ConfirmedShieldConfigurationOrders.Count, Is.EqualTo(1));
            for (int i = 0; i < 4; i++)
                session.ResolveCurrentPhase();
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.PlannedShieldConfigurationOrders, Is.Empty);
            Assert.That(session.ConfirmedShieldConfigurationOrders, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ShieldScheduleRetainsOldSnapshotsAcrossTurnReset(bool configureImmediately)
        {
            var participant = CreateShieldBastion(out var shield);
            var session = new BastionTurnSession(participant.Bastion, Profiles(), 2);
            if (configureImmediately)
                Assert.That(session.TryRequestShieldConfiguration(shield.Id,
                    ShieldCoverageMode.Local, GridDirection.Up), Is.True);

            var before = shield.Shield;
            Assert.That(session.TryScheduleShieldConfiguration(shield.Id, 1,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            var planned = session.PlannedShieldConfigurationOrders;
            Assert.That(shield.Shield, Is.SameAs(before));
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var confirmed = session.ConfirmedShieldConfigurationOrders;
            var journal = session.ShieldConfigurationJournal;
            var entry = journal.Single();
            Assert.That(entry.Order, Is.SameAs(planned.Single()));
            Assert.That(confirmed.Single(), Is.SameAs(entry.Order));
            Assert.That(entry.Before, Is.SameAs(before));
            Assert.That(entry.After, Is.SameAs(shield.Shield));
            Assert.That(entry.Status, Is.EqualTo(configureImmediately
                ? ShieldConfigurationExecutionStatus.Unchanged : ShieldConfigurationExecutionStatus.Applied));
            Assert.That(ReferenceEquals(entry.Before, entry.After), Is.EqualTo(configureImmediately));

            session.ResolveCurrentPhase();
            session.ResolveCurrentPhase();
            Assert.That(session.ShieldConfigurationJournal.Single(), Is.SameAs(entry));
            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(session.PlannedShieldConfigurationOrders, Is.Empty);
            Assert.That(session.ConfirmedShieldConfigurationOrders, Is.Empty);
            Assert.That(session.ShieldConfigurationJournal, Is.Empty);

            Assert.That(session.TryScheduleShieldConfiguration(shield.Id, 1,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            var next = session.ShieldConfigurationJournal.Single();
            Assert.That(next.Order.TurnNumber, Is.EqualTo(2));
            Assert.That(next.Order, Is.Not.SameAs(entry.Order));
            Assert.That(next.Status, Is.EqualTo(ShieldConfigurationExecutionStatus.Unchanged));
            Assert.That(planned.Single(), Is.SameAs(entry.Order));
            Assert.That(confirmed.Single(), Is.SameAs(entry.Order));
            Assert.That(journal.Single(), Is.SameAs(entry));
            Assert.That(entry.Order.TurnNumber, Is.EqualTo(1));
        }

        private static ModuleInstance InstallShieldTestGenerator(Bastion bastion)
        {
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.shield.generator", "test.shield.generator.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 0, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                { new PowerGenerationFeatureDefinition(21, 0) });
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            placement.Module.SetPowerMode(ModulePowerMode.Active);
            return placement.Module;
        }

        [TestCase(2L, 0L, 4L, 100L, 1)]
        [TestCase(8L, 0L, 1L, 95L, 2)]
        [TestCase(20L, 12L, 1L, 95L, 2)]
        public void ScenarioDirectedPathPassesOnlyResidualFromShieldToArmor(long incoming, long residual,
            long charge, long integrity, int count)
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var bastion = participant.Bastion;
            var roof = new BastionHullFace(new GridPosition(1, 3), GridDirection.Up);
            Assert.That(bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("test.path.base", 100L, 5L, 5L, 1)), Is.True);
            var time = battle.CurrentTime;
            var result = battle.ResolveScenarioDirectedPath(time,
                new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget> { { participant.Id, budget } },
                new BattlePosition(-5m, 55m), new BattlePosition(-5m, 35m), ArmorDirectedImpactKind.Kinetic, incoming);
            Assert.That(result.Status, Is.EqualTo(residual == 0 ? BattleDirectedPathStatus.Stopped : BattleDirectedPathStatus.Completed));
            Assert.That(result.ResidualUnits, Is.EqualTo(residual));
            Assert.That(result.Entries.Count, Is.EqualTo(count));
            Assert.That(result.Entries[0].ShieldReaction, Is.Not.Null);
            Assert.That(result.Entries[0].IncomingUnits, Is.EqualTo(incoming));
            if (count == 2)
            {
                Assert.That(result.Entries[1].Armor, Is.Not.Null);
                Assert.That(result.Entries[1].IncomingUnits, Is.EqualTo(result.Entries[0].ResidualUnits));
            }
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(charge));
            Assert.That(bastion.TryGetBaseArmor(roof, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(integrity));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
        }

        [TestCase(ArmorDirectedImpactKind.Kinetic)]
        [TestCase(ArmorDirectedImpactKind.Thermal)]
        public void ScenarioDirectedPathZeroUnitsAndStaleTimeLeaveProtectionUntouched(ArmorDirectedImpactKind kind)
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var roof = new BastionHullFace(new GridPosition(1, 3), GridDirection.Up);
            Assert.That(participant.Bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("test.path.base", 100L, 5L, 5L, 1)), Is.True);
            var time = battle.CurrentTime;
            var start = new BattlePosition(-5m, 55m);
            var end = new BattlePosition(-5m, 35m);
            var before = shield.Shield;
            long spent = budget.TotalSpentEnergyUnits;
            var empty = battle.ResolveScenarioDirectedPath(time,
                new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget>(), start, end, kind, 0L);
            Assert.That(empty.Status, Is.EqualTo(BattleDirectedPathStatus.Stopped));
            Assert.That(empty.Entries, Is.Empty);
            Assert.That(empty.ResidualUnits, Is.Zero);
            Assert.That(shield.Shield, Is.SameAs(before));
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(spent));
            Assert.That(battle.CurrentTime, Is.SameAs(time));

            var budgets = new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget> { { participant.Id, budget } };
            var resolved = battle.ResolveScenarioDirectedPath(time, budgets, start, end, kind, 1L);
            Assert.That(resolved.Status, Is.EqualTo(BattleDirectedPathStatus.Stopped));
            Assert.That(resolved.Entries.Count, Is.EqualTo(1));
            Assert.That(resolved.Entries[0].IncomingUnits, Is.EqualTo(1L));
            Assert.That(resolved.ResidualUnits, Is.Zero);
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var nextTime = battle.CurrentTime;
            var after = shield.Shield;
            Assert.That(budget.IsClosed, Is.True);
            Assert.Throws<InvalidOperationException>(() => battle.ResolveScenarioDirectedPath(time, budgets, start, end, kind, 1L));
            Assert.That(shield.Shield, Is.SameAs(after));
            Assert.That(participant.Bastion.TryGetBaseArmor(roof, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
            Assert.That(resolved.Entries.Count, Is.EqualTo(1));
            Assert.That(battle.CurrentTime, Is.SameAs(nextTime));
            Assert.That(battle.IsFaulted, Is.False);
        }

        [Test]
        public void ScenarioDirectedPathRejectsMissingBudgetBeforeArmorOrShieldMutation()
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out _);
            var bastion = participant.Bastion;
            var roof = new BastionHullFace(new GridPosition(1, 3), GridDirection.Up);
            Assert.That(bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("test.path.base", 100L, 5L, 5L, 1)), Is.True);
            var before = shield.Shield;
            var result = battle.ResolveScenarioDirectedPath(battle.CurrentTime,
                new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget>(),
                new BattlePosition(-5m, 35m), new BattlePosition(-5m, 55m), ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(result.Status, Is.EqualTo(BattleDirectedPathStatus.BudgetUnavailable));
            Assert.That(result.Entries, Is.Empty);
            Assert.That(result.ResidualUnits, Is.Null);
            Assert.That(result.BlockedContact.ProtectionContact.ShieldContact.ModuleId, Is.EqualTo(shield.Id));
            Assert.That(shield.Shield, Is.SameAs(before));
            Assert.That(bastion.TryGetBaseArmor(roof, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
        }

        [Test]
        public void ScenarioDirectedPathStopsAtUnconfiguredArmorAfterCommittedShieldContact()
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var result = battle.ResolveScenarioDirectedPath(battle.CurrentTime,
                new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget> { { participant.Id, budget } },
                new BattlePosition(-5m, 55m), new BattlePosition(-5m, 35m), ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(result.Status, Is.EqualTo(BattleDirectedPathStatus.UnresolvedContact));
            Assert.That(result.Entries.Count, Is.EqualTo(1));
            Assert.That(result.RemainingAfterResolvedPrefix, Is.EqualTo(17L));
            Assert.That(result.BlockReason, Is.EqualTo(BattleDirectedContactBlockReason.ArmorAssessmentUnresolved));
            Assert.That(result.BlockedArmorAssessment.IsResolved, Is.False);
            Assert.That(result.BlockedArmorAssessment.IncomingUnits, Is.EqualTo(17L));
            Assert.That(result.ResidualUnits, Is.Null);
            Assert.That(result.BlockedContact.ProtectionContact.BastionContact.BoundaryContact.ExteriorFace.HasValue, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(1L));
            Assert.That(battle.IsFaulted, Is.False);
        }

        [Test]
        public void ScenarioDirectedPathPassesResidualThroughHullAndPartition()
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget,
                partitionArmor: new ArmorLayerDefinition("test.path.partition", 100L, 7L, 7L, 1));
            var bastion = participant.Bastion;
            var roof = new BastionHullFace(new GridPosition(1, 3), GridDirection.Up);
            var partition = new GridBoundarySegment(new GridPosition(1, 2), new GridPosition(1, 3));
            Assert.That(bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("test.path.base", 100L, 5L, 5L, 1)), Is.True);
            var result = battle.ResolveScenarioDirectedPath(battle.CurrentTime,
                new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget> { { participant.Id, budget } },
                new BattlePosition(-5m, 55m), new BattlePosition(-5m, 25m), ArmorDirectedImpactKind.Kinetic, 20L);
            Assert.That(result.Status, Is.EqualTo(BattleDirectedPathStatus.Completed));
            Assert.That(result.Entries.Select(item => item.IncomingUnits), Is.EqualTo(new long[] { 20, 17, 12 }));
            Assert.That(result.Entries.Select(item => item.ResidualUnits), Is.EqualTo(new long[] { 17, 12, 5 }));
            Assert.That(result.Entries[2].Armor.Partition.HasValue, Is.True);
            Assert.That(result.ResidualUnits, Is.EqualTo(5L));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(1L));
            Assert.That(bastion.TryGetBaseArmor(roof, out var armor), Is.True);
            Assert.That(armor.CurrentIntegrity, Is.EqualTo(95L));
            Assert.That(bastion.TryGetPartitionArmor(partition, out var inner), Is.True);
            Assert.That(inner.CurrentIntegrity, Is.EqualTo(93L));
        }

        [TestCase(2L)]
        [TestCase(20L)]
        public void ScenarioDirectedPayloadReleaseDoesNotDamageLaterHull(long incoming)
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var roof = new BastionHullFace(new GridPosition(1, 3), GridDirection.Up);
            Assert.That(participant.Bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("test.path.base", 100L, 5L, 5L, 1)), Is.True);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var result = battle.ResolveScenarioDirectedPath(battle.CurrentTime,
                new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget> { { participant.Id, budget } },
                new BattlePosition(-5m, 55m), new BattlePosition(-5m, 35m), ArmorDirectedImpactKind.Kinetic, incoming,
                delivery, new WeaponImpactProfile(incoming, 8L, 0L));
            Assert.That(result.Status, Is.EqualTo(BattleDirectedPathStatus.PayloadReleased));
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(result.Entries.Count, Is.EqualTo(1));
            Assert.That(result.ReleasedPayload, Is.SameAs(result.Entries[0].ShieldReaction));
            Assert.That(result.ReleasedPayload.ReleasedExplosiveUnits, Is.EqualTo(8L));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10L - Math.Min(incoming, 3L) * 3L));
            Assert.That(participant.Bastion.TryGetBaseArmor(roof, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ScenarioDirectedPathDoesNotRestartAtNextParticipant(bool smallBetween)
        {
            var near = new Bastion(FirstId, "Near", 1, 1);
            var far = new Bastion(SecondId, "Far", 1, 1);
            var armorDefinition = new ArmorLayerDefinition("test.path.base", 100L, 5L, 5L, 1);
            Assert.That(near.TryConfigureBaseArmor(armorDefinition), Is.True);
            Assert.That(far.TryConfigureBaseArmor(armorDefinition), Is.True);
            var a = BattleParticipant.FromBastion(near, SideId, new BattlePosition(5m, 0m),
                new BattleGeometry(10m, 10m, BattleFacing.Right));
            var b = BattleParticipant.FromBastion(far, SideId, new BattlePosition(25m, 0m),
                new BattleGeometry(10m, 10m, BattleFacing.Right));
            var small = new BattleParticipant(Guid.NewGuid(), SideId, "Small unit", new BattlePosition(15m, 0m),
                new BattleGeometry(2m, 2m, BattleFacing.Right));
            var battle = Create(smallBetween ? new[] { b, small, a } : new[] { b, a });
            Confirm(battle);
            var result = battle.ResolveScenarioDirectedPath(battle.CurrentTime,
                new System.Collections.Generic.Dictionary<Guid, PhaseGridEnergyBudget>(),
                new BattlePosition(-5m, 1m), new BattlePosition(25m, 1m), ArmorDirectedImpactKind.Kinetic, 18L);
            Assert.That(result.Entries.Select(item => item.IncomingUnits),
                Is.EqualTo(smallBetween ? new long[] { 18, 13 } : new long[] { 18, 13, 8 }));
            Assert.That(result.Entries.Select(item => item.Contact.ParticipantId),
                Is.EqualTo(smallBetween ? new[] { a.Id, a.Id } : new[] { a.Id, a.Id, b.Id }));
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Left);
            Assert.That(far.TryGetBaseArmor(face, out var after), Is.True);
            if (smallBetween)
            {
                Assert.That(result.Status, Is.EqualTo(BattleDirectedPathStatus.UnresolvedContact));
                Assert.That(result.BlockReason, Is.EqualTo(BattleDirectedContactBlockReason.SmallParticipantUnsupported));
                Assert.That(result.BlockedContact.ParticipantId, Is.EqualTo(small.Id));
                Assert.That(result.RemainingAfterResolvedPrefix, Is.EqualTo(8L));
                Assert.That(result.ResidualUnits, Is.Null);
                Assert.That(after.IsIntact, Is.True);
            }
            else
            {
                Assert.That(result.Status, Is.EqualTo(BattleDirectedPathStatus.Completed));
                Assert.That(result.ResidualUnits, Is.EqualTo(3L));
                Assert.That(after.CurrentIntegrity, Is.EqualTo(95L));
            }
            Assert.That(battle.IsFaulted, Is.False);
        }

        private static BattleTurnCoordinator OpenShieldContactPhase(out BattleParticipant participant,
            out ModuleInstance shield, out PhaseGridEnergyBudget budget, int completedPhases = 3,
            bool global = false, ArmorLayerDefinition partitionArmor = null)
        {
            participant = CreateShieldBastion(out shield, global);
            if (partitionArmor != null)
                Assert.That(participant.Bastion.TryConfigurePartitionArmor(partitionArmor), Is.True);
            InstallShieldTestGenerator(participant.Bastion);
            shield.SetPowerMode(ModulePowerMode.Active);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 5);
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, participant.Id, shield.Id,
                global ? ShieldCoverageMode.Global : ShieldCoverageMode.Local,
                global ? (GridDirection?)null : GridDirection.Up), Is.True);
            Confirm(battle);
            for (int i = 0; i < completedPhases; i++)
                Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(battle.CurrentTime, participant.Id, out budget), Is.True);
            return battle;
        }

        private static BattleTurnCoordinator OpenLayeredShieldPhase(out BattleParticipant participant,
            out ModuleInstance first, out ModuleInstance second, out PhaseGridEnergyBudget budget)
        {
            participant = CreateShieldBastion(out first, true);
            var placement = participant.Bastion.TryInstallModule(first.Definition, new GridPosition(2, 2));
            Assert.That(placement.IsSuccess, Is.True);
            second = placement.Module;
            InstallShieldTestGenerator(participant.Bastion);
            first.SetPowerMode(ModulePowerMode.Active);
            second.SetPowerMode(ModulePowerMode.Active);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }), Profiles(), 5);
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, participant.Id, first.Id,
                ShieldCoverageMode.Global, null), Is.True);
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, participant.Id, second.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Confirm(battle);
            for (int i = 0; i < 4; i++)
                Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(battle.CurrentTime, participant.Id, out budget), Is.True);
            Assert.That(first.Shield.Stage, Is.EqualTo(ShieldSetupStage.Ready));
            Assert.That(second.Shield.Stage, Is.EqualTo(ShieldSetupStage.Ready));
            return battle;
        }

        [Test]
        public void LayeredShieldsConsumeOnlyResidualAndExhaustIndependently()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var ordered = new[] { first, second }.OrderBy(module => module.Id).ToArray();
            long charge0 = ordered[0].Shield.Field.CurrentCharge;
            long charge1 = ordered[1].Shield.Field.CurrentCharge;
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 42m),
                ArmorDirectedImpactKind.Thermal, charge0 + charge1 + 5);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.Completed));
            Assert.That(result.ResidualUnits, Is.EqualTo(5));
            Assert.That(result.ResolvedContacts.Count, Is.EqualTo(2));
            Assert.That(result.ResolvedContacts[0].Geometry.ModuleId, Is.EqualTo(ordered[0].Id));
            Assert.That(result.ResolvedContacts[0].ResidualUnits, Is.EqualTo(charge1 + 5));
            Assert.That(result.ResolvedContacts[1].IncomingUnits, Is.EqualTo(charge1 + 5));
            Assert.That(first.Shield.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            Assert.That(second.Shield.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            Assert.That(first.Shield.Field.CurrentCharge + second.Shield.Field.CurrentCharge, Is.Zero);
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [TestCase(1L)]
        [TestCase(100L)]
        public void LayeredPathReleasesPayloadOnceAndStopsOriginalDirectedRemainder(long incoming)
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var ordered = new[] { first, second }.OrderBy(module => module.Id).ToArray();
            long before = ordered[0].Shield.Field.CurrentCharge;
            var later = ordered[1].Shield;
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 42m),
                ArmorDirectedImpactKind.Kinetic, incoming, delivery, new WeaponImpactProfile(incoming, 8, 0));
            long absorbed = Math.Min(incoming, before / 3);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.PayloadReleased));
            Assert.That(result.IsResolved, Is.True);
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(result.ResolvedContacts.Count, Is.EqualTo(1));
            Assert.That(result.ReleasedPayload.Contact, Is.SameAs(result.ResolvedContacts[0]));
            Assert.That(result.ReleasedPayload.Contact.ResidualUnits, Is.EqualTo(incoming - absorbed));
            Assert.That(result.ReleasedPayload.PayloadPosition, Is.EqualTo(new BattlePosition(0m, 45m)));
            Assert.That(result.ReleasedPayload.ReleasedExplosiveUnits, Is.EqualTo(8));
            Assert.That(ordered[0].Shield.Field.CurrentCharge, Is.EqualTo(before - absorbed * 3));
            Assert.That(ordered[1].Shield, Is.SameAs(later));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void InactiveFirstLayerDoesNotReleasePayloadButNextActiveLayerDoes()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var ordered = new[] { first, second }.OrderBy(module => module.Id).ToArray();
            var before = ordered[0].Shield;
            ordered[0].SetPowerMode(ModulePowerMode.Offline);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 42m),
                ArmorDirectedImpactKind.Kinetic, 1, delivery, new WeaponImpactProfile(1, 8, 0));
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.PayloadReleased));
            Assert.That(result.ResolvedContacts.Count, Is.EqualTo(2));
            Assert.That(result.ResolvedContacts[0].Status, Is.EqualTo(BattleShieldContactStatus.Inactive));
            Assert.That(result.ReleasedPayload.Contact.Geometry.ModuleId, Is.EqualTo(ordered[1].Id));
            Assert.That(ordered[0].Shield, Is.SameAs(before));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidPayloadProfileRejectsPathBeforeAnyChargeLoss(bool missingImpact)
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var firstBefore = first.Shield;
            var secondBefore = second.Shield;
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var impact = missingImpact ? null : new WeaponImpactProfile(1, 0, 0);
            Assert.Throws<ArgumentException>(() => battle.ResolveScenarioShieldPath(battle.CurrentTime,
                participant.Id, budget, new BattlePosition(0m, 55m), new BattlePosition(0m, 42m),
                ArmorDirectedImpactKind.Kinetic, 1, delivery, impact));
            Assert.That(first.Shield, Is.SameAs(firstBefore));
            Assert.That(second.Shield, Is.SameAs(secondBefore));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void PayloadPathWithoutContactDoesNotReleaseAreaEffect()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 50m),
                ArmorDirectedImpactKind.Kinetic, 1, delivery, new WeaponImpactProfile(1, 8, 0));
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.Completed));
            Assert.That(result.ResidualUnits, Is.EqualTo(1));
            Assert.That(result.ResolvedContacts, Is.Empty);
            Assert.That(result.ReleasedPayload, Is.Null);
        }

        [TestCase(1L)]
        [TestCase(4L)]
        [TestCase(10L)]
        public void ShieldPayloadProposalEndsOriginalDeliveryWithSeparateAreaComponent(long incoming)
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var before = shield.Shield;
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var impact = new WeaponImpactProfile(incoming, 8, 0);
            var contact = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(-10m, 55m), new BattlePosition(-10m, 35m), 0,
                ArmorDirectedImpactKind.Kinetic, incoming, deliveryProfile: delivery);
            var result = BattleShieldPayloadQuery.Assess(contact, delivery, impact);
            Assert.That(contact.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
            Assert.That(contact.ResidualUnits, Is.EqualTo(Math.Max(0L, incoming - 3)));
            Assert.That(result.Status, Is.EqualTo(BattleShieldPayloadStatus.PayloadReleased));
            Assert.That(result.EndsOriginalDelivery, Is.True);
            Assert.That(result.RemainingDirectedUnits, Is.Zero);
            Assert.That(result.PayloadPosition, Is.EqualTo(new BattlePosition(-10m, 45m)));
            Assert.That(result.ReleasedExplosiveUnits, Is.EqualTo(8));
            Assert.That(shield.Shield, Is.SameAs(before));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void OrdinaryDeliveryRetainsResidualAndDoesNotReleaseAreaComponent()
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m);
            var contact = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(-10m, 55m), new BattlePosition(-10m, 35m), 0,
                ArmorDirectedImpactKind.Kinetic, 10, deliveryProfile: delivery);
            var result = BattleShieldPayloadQuery.Assess(contact, delivery, new WeaponImpactProfile(10, 8, 0));
            Assert.That(delivery.ReleasesPayloadOnShieldContact, Is.False);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPayloadStatus.ContinueDirected));
            Assert.That(result.RemainingDirectedUnits, Is.EqualTo(7));
            Assert.That(result.EndsOriginalDelivery, Is.False);
            Assert.That(result.PayloadPosition, Is.Null);
            Assert.That(result.ReleasedExplosiveUnits, Is.Zero);
        }

        [Test]
        public void ExemptOrInactiveContactDoesNotReleasePayload()
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var impact = new WeaponImpactProfile(10, 8, 0);
            var inside = new BattlePosition(-10m, 35m);
            var outside = new BattlePosition(-10m, 55m);
            var own = BattleShieldContactQuery.Assess(participant, shield.Id, budget, inside, outside,
                0, ArmorDirectedImpactKind.Kinetic, 10, participant.Id, delivery);
            Assert.That(own.Status, Is.EqualTo(BattleShieldContactStatus.OwnOutgoing));
            var passed = BattleShieldPayloadQuery.Assess(own, delivery, impact);
            Assert.That(passed.RemainingDirectedUnits, Is.EqualTo(10));
            Assert.That(passed.ReleasedExplosiveUnits, Is.Zero);
            shield.SetPowerMode(ModulePowerMode.Offline);
            var inactive = BattleShieldContactQuery.Assess(participant, shield.Id, budget, outside, inside,
                0, ArmorDirectedImpactKind.Kinetic, 10, deliveryProfile: delivery);
            Assert.That(inactive.Status, Is.EqualTo(BattleShieldContactStatus.Inactive));
            var result = BattleShieldPayloadQuery.Assess(inactive, delivery, impact);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPayloadStatus.ContinueDirected));
            Assert.That(result.ReleasedExplosiveUnits, Is.Zero);
        }

        [Test]
        public void UnresolvedContactDoesNotProposePayloadOrFinalRemainder()
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var contact = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(10m, 55m), new BattlePosition(10m, 35m), 0,
                ArmorDirectedImpactKind.Kinetic, 10, deliveryProfile: delivery);
            Assert.That(contact.Status, Is.EqualTo(BattleShieldContactStatus.NonCrossingContact));
            var result = BattleShieldPayloadQuery.Assess(contact, delivery, new WeaponImpactProfile(10, 8, 0));
            Assert.That(result.Status, Is.EqualTo(BattleShieldPayloadStatus.Unresolved));
            Assert.That(result.RemainingDirectedUnits, Is.Null);
            Assert.That(result.PayloadPosition, Is.Null);
            Assert.That(result.ReleasedExplosiveUnits, Is.Zero);
        }

        [Test]
        public void ShieldContactPayloadRequiresInteractingProjectileAndAreaComponent()
        {
            Assert.Throws<ArgumentException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam,
                100m, releasesPayloadOnShieldContact: true));
            Assert.Throws<ArgumentException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile,
                100m, 20m, bypassesShields: true, releasesPayloadOnShieldContact: true));
            OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnShieldContact: true);
            var contact = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(-10m, 55m), new BattlePosition(-10m, 35m), 0,
                ArmorDirectedImpactKind.Kinetic, 10, deliveryProfile: delivery);
            Assert.Throws<ArgumentException>(() => BattleShieldPayloadQuery.Assess(contact, delivery,
                new WeaponImpactProfile(10, 0, 0)));
        }

        [Test]
        public void InteriorEntryReleaseRuleIsExplicitAndExclusive()
        {
            var ordinary = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m);
            var configured = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                releasesPayloadOnInteriorEntry: true);
            Assert.That(ordinary.ReleasesPayloadOnInteriorEntry, Is.False);
            Assert.That(configured.ReleasesPayloadOnInteriorEntry, Is.True);
            Assert.That(configured.ReleasesPayloadOnShieldContact, Is.False);
            Assert.That(configured.BypassesShields, Is.False);
            Assert.Throws<ArgumentException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.InstantBeam,
                100m, releasesPayloadOnInteriorEntry: true));
            Assert.Throws<ArgumentException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile,
                100m, 20m, releasesPayloadOnInteriorEntry: true));
            Assert.Throws<ArgumentException>(() => new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile,
                100m, 20m, releasesPayloadOnShieldContact: true, releasesPayloadOnInteriorEntry: true));
        }

        [TestCase(ArmorDirectedImpactKind.Kinetic)]
        [TestCase(ArmorDirectedImpactKind.Thermal)]
        public void ExplicitDeliveryBypassPreservesEveryActiveLayer(ArmorDirectedImpactKind kind)
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var firstBefore = first.Shield;
            var secondBefore = second.Shield;
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m,
                bypassesShields: true);
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 42m), kind, 50, delivery);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.Completed));
            Assert.That(result.ResidualUnits, Is.EqualTo(50));
            Assert.That(result.ResolvedContacts.Count, Is.EqualTo(2));
            Assert.That(result.ResolvedContacts.Select(item => item.Status), Is.All.EqualTo(BattleShieldContactStatus.Bypassed));
            Assert.That(result.ResolvedContacts.All(item => item.Protection == null), Is.True);
            Assert.That(first.Shield, Is.SameAs(firstBefore));
            Assert.That(second.Shield, Is.SameAs(secondBefore));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void StandardDeliveryAndIndependentEffectDoNotInheritBypass()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var ordinary = new WeaponDeliveryProfile(WeaponDeliveryMode.DirectProjectile, 100m, 20m);
            Assert.That(ordinary.BypassesShields, Is.False);
            var start = new BattlePosition(0m, 55m);
            var end = new BattlePosition(0m, 42m);
            var bypass = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 100m, 20m,
                bypassesShields: true);
            var before = first.Shield.Field.CurrentCharge + second.Shield.Field.CurrentCharge;
            var passed = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                start, end, ArmorDirectedImpactKind.Thermal, 4, bypass);
            Assert.That(passed.ResidualUnits, Is.EqualTo(4));
            var effect = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                start, end, ArmorDirectedImpactKind.Thermal, 4, ordinary);
            Assert.That(effect.Status, Is.EqualTo(BattleShieldPathResolutionStatus.Stopped));
            Assert.That(first.Shield.Field.CurrentCharge + second.Shield.Field.CurrentCharge, Is.EqualTo(before - 4));
        }

        [Test]
        public void ExplicitBypassPassesAmbiguousCornerWithoutInventingAnAbsorbingHit()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var before = first.Shield;
            var delivery = new WeaponDeliveryProfile(WeaponDeliveryMode.BallisticProjectile, 100m, 20m,
                bypassesShields: true);
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(-35m, 55m), new BattlePosition(-22.5m, 42.5m),
                ArmorDirectedImpactKind.Kinetic, 4, delivery);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.Completed));
            Assert.That(result.ResidualUnits, Is.EqualTo(4));
            Assert.That(result.Geometry.Contacts.Single().Contacts.Count, Is.EqualTo(2));
            Assert.That(result.ResolvedContacts.Single().Status, Is.EqualTo(BattleShieldContactStatus.Bypassed));
            Assert.That(first.Shield, Is.SameAs(before));
        }

        [Test]
        public void StoppedPathDoesNotSpendChargeOfLaterField()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var ordered = new[] { first, second }.OrderBy(module => module.Id).ToArray();
            var later = ordered[1].Shield;
            long charge = ordered[0].Shield.Field.CurrentCharge;
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 42m), ArmorDirectedImpactKind.Thermal, 4);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.Stopped));
            Assert.That(result.ResidualUnits, Is.Zero);
            Assert.That(result.ResolvedContacts.Count, Is.EqualTo(1));
            Assert.That(ordered[0].Shield.Field.CurrentCharge, Is.EqualTo(charge - 4));
            Assert.That(ordered[1].Shield, Is.SameAs(later));
        }

        [Test]
        public void InactiveLayerPassesResidualToOtherLayer()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var ordered = new[] { first, second }.OrderBy(module => module.Id).ToArray();
            var inactive = ordered[0].Shield;
            ordered[0].SetPowerMode(ModulePowerMode.Offline);
            long charge = ordered[1].Shield.Field.CurrentCharge;
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 42m), ArmorDirectedImpactKind.Thermal, 4);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.Stopped));
            Assert.That(result.ResolvedContacts.Count, Is.EqualTo(2));
            Assert.That(result.ResolvedContacts[0].Status, Is.EqualTo(BattleShieldContactStatus.Inactive));
            Assert.That(result.ResolvedContacts[1].IncomingUnits, Is.EqualTo(4));
            Assert.That(ordered[0].Shield, Is.SameAs(inactive));
            Assert.That(ordered[1].Shield.Field.CurrentCharge, Is.EqualTo(charge - 4));
        }

        [Test]
        public void AmbiguousCornerBlocksPathWithoutChargingEitherBoundary()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var before = first.Shield;
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, budget,
                new BattlePosition(-35m, 55m), new BattlePosition(-22.5m, 42.5m), ArmorDirectedImpactKind.Thermal, 4);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.UnresolvedContact));
            Assert.That(result.ResidualUnits, Is.Null);
            Assert.That(result.RemainingAfterResolvedPrefix, Is.EqualTo(4));
            Assert.That(result.BlockedContact.ModuleId, Is.EqualTo(first.Id));
            Assert.That(result.BlockedContact.Contacts.Count, Is.EqualTo(2));
            Assert.That(result.ResolvedContacts, Is.Empty);
            Assert.That(first.Shield, Is.SameAs(before));
        }

        [Test]
        public void DetachedBudgetCannotResolveEvenAnEmptyShieldPath()
        {
            var battle = OpenLayeredShieldPhase(out var participant, out var first, out var second, out var budget);
            var detached = new PhaseGridEnergyBudget(budget.PowerDistribution, budget.TurnNumber,
                budget.ActionPhase, budget.EnergyUnitsPerPowerUnitPerPhase);
            var result = battle.ResolveScenarioShieldPath(battle.CurrentTime, participant.Id, detached,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 50m), ArmorDirectedImpactKind.Thermal, 4);
            Assert.That(result.Status, Is.EqualTo(BattleShieldPathResolutionStatus.BudgetUnavailable));
            Assert.That(result.ResidualUnits, Is.Null);
            Assert.That(result.ResolvedContacts, Is.Empty);
        }

        private static BattleParticipant CreateShieldPathBastion(out ModuleInstance first,
            out ModuleInstance second, bool configureSecond = true)
        {
            var participant = CreateShieldBastion(out first, true);
            var placement = participant.Bastion.TryInstallModule(first.Definition, new GridPosition(2, 2));
            Assert.That(placement.IsSuccess, Is.True);
            second = placement.Module;
            var session = new BastionTurnSession(participant.Bastion, Profiles());
            Assert.That(session.TryRequestShieldConfiguration(first.Id, ShieldCoverageMode.Global, null), Is.True);
            if (configureSecond)
                Assert.That(session.TryRequestShieldConfiguration(second.Id, ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            return participant;
        }

        [Test]
        public void CoincidentFieldsAreSeparateOrderedCandidatesWithoutMutation()
        {
            var participant = CreateShieldPathBastion(out var first, out var second);
            var firstBefore = first.Shield;
            var secondBefore = second.Shield;
            var result = BattleShieldPathQuery.Assess(participant,
                new BattlePosition(0m, 55m), new BattlePosition(0m, 35m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Fields.Count, Is.EqualTo(2));
            Assert.That(result.Contacts.Select(item => item.ModuleId),
                Is.EqualTo(new[] { first.Id, second.Id }.OrderBy(id => id).ToArray()));
            Assert.That(result.Contacts.Select(item => item.EntryFraction), Is.All.EqualTo(0.5m));
            Assert.That(result.Contacts.All(item => item.IsStrictCrossing), Is.True);
            Assert.That(first.Shield, Is.SameAs(firstBefore));
            Assert.That(second.Shield, Is.SameAs(secondBefore));
        }

        [Test]
        public void OppositeCrossingsOfOneFieldAreNotDeduplicatedAcrossDistance()
        {
            var participant = CreateShieldPathBastion(out var first, out var second, false);
            var result = BattleShieldPathQuery.Assess(participant,
                new BattlePosition(-50m, 20m), new BattlePosition(50m, 20m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Fields.Single(item => item.ModuleId == second.Id).Status,
                Is.EqualTo(BattleShieldGeometryStatus.Unconfigured));
            Assert.That(result.Contacts.Select(item => item.ModuleId), Is.EqualTo(new[] { first.Id, first.Id }));
            Assert.That(result.Contacts.Select(item => item.EntryFraction), Is.EqualTo(new[] { 0.25m, 0.75m }));
            Assert.That(result.Contacts.All(item => item.IsStrictCrossing), Is.True);
        }

        [Test]
        public void CornerOfOneFieldProducesOneAmbiguousGroupNotTwoHits()
        {
            var participant = CreateShieldPathBastion(out var first, out _, false);
            var result = BattleShieldPathQuery.Assess(participant,
                new BattlePosition(-35m, 55m), new BattlePosition(-15m, 35m));
            Assert.That(result.IsComplete, Is.True);
            var contact = result.Contacts.Single();
            Assert.That(contact.ModuleId, Is.EqualTo(first.Id));
            Assert.That(contact.EntryFraction, Is.EqualTo(0.5m));
            Assert.That(contact.Contacts.Count, Is.EqualTo(2));
            Assert.That(contact.Contacts.Select(item => item.Contact.Kind), Is.All.EqualTo(BattleBoundaryContactKind.Touch));
            Assert.That(contact.IsStrictCrossing, Is.False);
        }

        [Test]
        public void MissingPoseDoesNotBecomeACompletePathWithoutContacts()
        {
            var participant = CreateShieldPathBastion(out var first, out _, false);
            var withoutGeometry = BattleParticipant.FromBastion(participant.Bastion, participant.SideId, participant.Position);
            var result = BattleShieldPathQuery.Assess(withoutGeometry, default, default);
            Assert.That(result.IsComplete, Is.False);
            Assert.That(result.Contacts, Is.Empty);
            Assert.That(result.Fields.Single(item => item.ModuleId == first.Id).Status,
                Is.EqualTo(BattleShieldGeometryStatus.GeometryInvalid));
        }

        [Test]
        public void ShieldContactsCommitCurrentChargeAndDepletionRequiresPaidReactivation()
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var time = battle.CurrentTime;
            var start = new BattlePosition(-10m, 55m);
            var end = new BattlePosition(-10m, 35m);
            var before = shield.Shield;
            var first = battle.ResolveScenarioShieldContact(time, participant.Id, shield.Id, budget,
                start, end, 0, ArmorDirectedImpactKind.Thermal, 4);
            Assert.That(first.ResidualUnits, Is.Zero);
            Assert.That(first.Geometry.Shield, Is.SameAs(before));
            Assert.That(before.Field.CurrentCharge, Is.EqualTo(10));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(6));
            var second = battle.ResolveScenarioShieldContact(time, participant.Id, shield.Id, budget,
                start, end, 0, ArmorDirectedImpactKind.Thermal, 10);
            Assert.That(second.ResidualUnits, Is.EqualTo(4));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.Zero);
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            var depleted = shield.Shield;
            var third = battle.ResolveScenarioShieldContact(time, participant.Id, shield.Id, budget,
                start, end, 0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(third.Status, Is.EqualTo(BattleShieldContactStatus.Inactive));
            Assert.That(third.ResidualUnits, Is.EqualTo(7));
            Assert.That(shield.Shield, Is.SameAs(depleted));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);

            Assert.That(budget.TrySpendForDirectGrid(17), Is.True);
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(3));
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            Assert.That(budget.ShieldChargingSpentEnergyUnits, Is.EqualTo(3));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(13));
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Ready));
        }

        [Test]
        public void ShieldContactResolutionRejectsDetachedBudgetAndStaleTimeWithoutMutation()
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var time = battle.CurrentTime;
            var detached = new PhaseGridEnergyBudget(budget.PowerDistribution, budget.TurnNumber,
                budget.ActionPhase, budget.EnergyUnitsPerPowerUnitPerPhase);
            var start = new BattlePosition(-10m, 55m);
            var end = new BattlePosition(-10m, 35m);
            var before = shield.Shield;
            var result = battle.ResolveScenarioShieldContact(time, participant.Id, shield.Id, detached,
                start, end, 0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(result.Status, Is.EqualTo(BattleShieldContactStatus.BudgetUnavailable));
            Assert.That(shield.Shield, Is.SameAs(before));
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            var after = shield.Shield;
            Assert.Throws<InvalidOperationException>(() => battle.ResolveScenarioShieldContact(time,
                participant.Id, shield.Id, budget, start, end, 0, ArmorDirectedImpactKind.Thermal, 7));
            Assert.That(shield.Shield, Is.SameAs(after));
        }

        [TestCase(ArmorDirectedImpactKind.Kinetic, 3L, 9L, 7L)]
        [TestCase(ArmorDirectedImpactKind.Thermal, 10L, 10L, 0L)]
        public void ShieldContactUsesActiveChargeWithoutMutatingPreview(ArmorDirectedImpactKind kind,
            long absorbed, long chargeSpent, long residual)
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var before = shield.Shield;
            var result = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(-10m, 55m), new BattlePosition(-10m, 35m), 0, kind, 10);
            Assert.That(result.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
            Assert.That(result.Protection.AbsorbedUnits, Is.EqualTo(absorbed));
            Assert.That(result.Protection.ChargeSpent, Is.EqualTo(chargeSpent));
            Assert.That(result.ResidualUnits, Is.EqualTo(residual));
            Assert.That(result.Geometry.Shield, Is.SameAs(before));
            Assert.That(shield.Shield, Is.SameAs(before));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10));
            Assert.That(budget.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void OnlyOwnOutwardCrossingIgnoresActiveField()
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget, global: true);
            var inside = new BattlePosition(0m, 20m);
            var outside = new BattlePosition(35m, 20m);
            var own = BattleShieldContactQuery.Assess(participant, shield.Id, budget, inside, outside,
                1, ArmorDirectedImpactKind.Thermal, 4, participant.Id);
            Assert.That(own.Status, Is.EqualTo(BattleShieldContactStatus.OwnOutgoing));
            Assert.That(own.ResidualUnits, Is.EqualTo(4));
            Assert.That(own.Protection, Is.Null);
            var incoming = BattleShieldContactQuery.Assess(participant, shield.Id, budget, outside, inside,
                1, ArmorDirectedImpactKind.Thermal, 4, participant.Id);
            Assert.That(incoming.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
            Assert.That(incoming.ResidualUnits, Is.Zero);
            var foreign = BattleShieldContactQuery.Assess(participant, shield.Id, budget, inside, outside,
                1, ArmorDirectedImpactKind.Thermal, 4, Guid.NewGuid());
            Assert.That(foreign.Status, Is.EqualTo(BattleShieldContactStatus.Assessed));
        }

        [Test]
        public void SetupAndLiveShutdownDoNotIntercept()
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget, 1);
            var result = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(-10m, 55m), new BattlePosition(-10m, 35m), 0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(result.Status, Is.EqualTo(BattleShieldContactStatus.Inactive));
            Assert.That(result.ResidualUnits, Is.EqualTo(7));
            OpenShieldContactPhase(out participant, out shield, out budget);
            shield.SetPowerMode(ModulePowerMode.Offline);
            result = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(-10m, 55m), new BattlePosition(-10m, 35m), 0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(result.Status, Is.EqualTo(BattleShieldContactStatus.Inactive));
            Assert.That(result.ResidualUnits, Is.EqualTo(7));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(10));
        }

        [Test]
        public void DetachedOrClosedBudgetCannotAuthorizeInterception()
        {
            var battle = OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var detached = new PhaseGridEnergyBudget(budget.PowerDistribution, budget.TurnNumber,
                budget.ActionPhase, budget.EnergyUnitsPerPowerUnitPerPhase);
            var start = new BattlePosition(-10m, 55m);
            var end = new BattlePosition(-10m, 35m);
            var result = BattleShieldContactQuery.Assess(participant, shield.Id, detached, start, end,
                0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(result.Status, Is.EqualTo(BattleShieldContactStatus.BudgetUnavailable));
            Assert.That(result.ResidualUnits, Is.Null);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            result = BattleShieldContactQuery.Assess(participant, shield.Id, budget, start, end,
                0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(result.Status, Is.EqualTo(BattleShieldContactStatus.BudgetUnavailable));
            Assert.That(result.ResidualUnits, Is.Null);
        }

        [Test]
        public void ActiveFieldMissAndEdgeTouchAreDistinct()
        {
            OpenShieldContactPhase(out var participant, out var shield, out var budget);
            var miss = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(15m, 55m), new BattlePosition(15m, 35m), 0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(miss.Status, Is.EqualTo(BattleShieldContactStatus.NoContact));
            Assert.That(miss.ResidualUnits, Is.EqualTo(7));
            var edge = BattleShieldContactQuery.Assess(participant, shield.Id, budget,
                new BattlePosition(10m, 55m), new BattlePosition(10m, 35m), 0, ArmorDirectedImpactKind.Thermal, 7);
            Assert.That(edge.Status, Is.EqualTo(BattleShieldContactStatus.NonCrossingContact));
            Assert.That(edge.ResidualUnits, Is.Null);
        }

        [Test]
        public void ShieldSetupAndRecoveryUseSuccessfulPhasesAndSharedBudget()
        {
            var first = CreateShieldBastion(out var shield);
            InstallShieldTestGenerator(first.Bastion);
            shield.SetPowerMode(ModulePowerMode.Active);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { first }), Profiles(), 4);
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, first.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Confirm(battle);
            var firstTime = battle.CurrentTime;
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(firstTime, first.Id, out var firstBudget), Is.True);
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(2));
            Assert.That(battle.TryResolvePhase(firstTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(1));
            Assert.That(firstBudget.ShieldChargingSpentEnergyUnits, Is.Zero);
            Assert.That(firstBudget.IsClosed, Is.True);
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(firstTime, Array.Empty<BattleMoveRequest>()));
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(1));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Charging));
            Assert.That(shield.Shield.Field.CurrentCharge, Is.Zero);
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(battle.CurrentTime, first.Id, out var budget), Is.True);
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(20));
            Assert.That(budget.TrySpendForDirectGrid(17), Is.True);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(3));
            Assert.That(budget.ShieldChargingSpentEnergyUnits, Is.EqualTo(3));
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(20));
            Assert.That(budget.RemainingEnergyUnits, Is.Zero);
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.Field.CurrentCharge, Is.EqualTo(13));
            Assert.That(shield.Shield.Stage, Is.EqualTo(ShieldSetupStage.Ready));
        }

        [Test]
        public void MissingPowerAndDestroyedModuleDoNotAdvanceShieldSetup()
        {
            var first = CreateShieldBastion(out var shield);
            var generator = InstallShieldTestGenerator(first.Bastion);
            generator.SetPowerMode(ModulePowerMode.Offline);
            shield.SetPowerMode(ModulePowerMode.Active);
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { first }), Profiles(), 4);
            Assert.That(battle.TryRequestShieldConfiguration(battle.CurrentTime, first.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Confirm(battle);
            var initial = shield.Shield;
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield, Is.SameAs(initial));
            generator.SetPowerMode(ModulePowerMode.Active);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(1));
            var beforeDamage = shield.Shield;
            Assert.That(battle.TryOpenPhaseGridEnergyBudget(battle.CurrentTime, first.Id, out var budget), Is.True);
            shield.ApplyDamage(shield.CurrentDurability);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(shield.Shield, Is.SameAs(beforeDamage));
            Assert.That(budget.ShieldChargingSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void ShieldPlanningRequestCommitsOnlySelectedModuleWithoutAdvancingTime()
        {
            var first = CreateShieldBastion(out var shield);
            var battle = Create(first);
            var time = battle.CurrentTime;
            var before = shield.Shield;
            Assert.That(battle.TryRequestShieldConfiguration(time, first.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            var configured = shield.Shield;
            Assert.That(configured.Stage, Is.EqualTo(ShieldSetupStage.SettingUp));
            Assert.That(configured.SetupPhasesRemaining, Is.EqualTo(2));
            Assert.That(configured.Field.CurrentCharge, Is.Zero);
            Assert.That(before.Stage, Is.EqualTo(ShieldSetupStage.Unconfigured));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(battle.TryRequestShieldConfiguration(time, first.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.True);
            Assert.That(shield.Shield, Is.SameAs(configured));
            Assert.That(battle.TryRequestShieldConfiguration(time, first.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Left), Is.False);
            Assert.That(shield.Shield, Is.SameAs(configured));
        }

        [Test]
        public void InvalidShieldRequestsDoNotChangeInstalledState()
        {
            var first = CreateShieldBastion(out var shield);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            var time = battle.CurrentTime;
            var before = shield.Shield;
            Assert.That(battle.TryRequestShieldConfiguration(time, second.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.False);
            Assert.That(battle.TryRequestShieldConfiguration(time, first.Id, shield.Id,
                ShieldCoverageMode.Global, null), Is.False);
            Assert.That(battle.TryRequestShieldConfiguration(time, first.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Right), Is.False);
            Assert.That(battle.TryRequestShieldConfiguration(time, first.Id, shield.Id,
                ShieldCoverageMode.Local, (GridDirection)999), Is.False);
            shield.ApplyDamage(shield.CurrentDurability);
            Assert.That(battle.TryRequestShieldConfiguration(time, first.Id, shield.Id,
                ShieldCoverageMode.Local, GridDirection.Up), Is.False);
            Assert.That(shield.Shield, Is.SameAs(before));
        }

        [Test]
        public void ShieldRequestCannotBypassBattleOwnerOrUseStaleTime()
        {
            var first = CreateShieldBastion(out var shield, true);
            var battle = Create(first);
            var time = battle.CurrentTime;
            var before = shield.Shield;
            Assert.Throws<InvalidOperationException>(() => Local(battle, first).TryRequestShieldConfiguration(
                shield.Id, ShieldCoverageMode.Global, null));
            Confirm(battle);
            Assert.Throws<InvalidOperationException>(() => battle.TryRequestShieldConfiguration(
                time, first.Id, shield.Id, ShieldCoverageMode.Global, null));
            Assert.Throws<InvalidOperationException>(() => battle.TryRequestShieldConfiguration(
                battle.CurrentTime, first.Id, shield.Id, ShieldCoverageMode.Global, null));
            Assert.That(shield.Shield, Is.SameAs(before));
        }

        [Test]
        public void StandaloneSessionCanRequestSupportedGlobalModeDuringPlanning()
        {
            var first = CreateShieldBastion(out var shield, true);
            var session = new BastionTurnSession(first.Bastion, Profiles());
            Assert.That(session.TryRequestShieldConfiguration(shield.Id, ShieldCoverageMode.Global, null), Is.True);
            Assert.That(shield.Shield.Mode, Is.EqualTo(ShieldCoverageMode.Global));
            Assert.That(shield.Shield.SetupPhasesRemaining, Is.EqualTo(2));
        }

        [Test]
        public void EachBastionHasOneLocalSessionAndStandaloneUnitHasNone()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var vehicle = CreateVehicle();
            var battle = Create(first, second, vehicle);
            Assert.That(Local(battle, first).Bastion, Is.SameAs(first.Bastion));
            Assert.That(Local(battle, second).Bastion, Is.SameAs(second.Bastion));
            Assert.That(Local(battle, first), Is.SameAs(Local(battle, first)));
            Assert.That(battle.TryGetLocalSession(vehicle.Id, out _), Is.False);
        }

        [Test]
        public void PlanningConfirmationAdvancesAllSessionsTogether()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(Local(battle, first).ConfirmedPlan, Is.Not.Null);
            Assert.That(Local(battle, second).ConfirmedPlan, Is.Not.Null);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void InvalidLocalDraftPreventsConfirmationOfEveryPlan()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            var time = battle.CurrentTime;
            Local(battle, second).Draft.TryAddOrder(new PrepareWeaponMountOrder(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "missing"));
            Assert.That(battle.TryConfirmPlanning(time, out var failed), Is.False);
            Assert.That(failed, Is.EqualTo(second.Id));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local(battle, first).ConfirmedPlan, Is.Null);
            Assert.That(Local(battle, second).ConfirmedPlan, Is.Null);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void EmptyMovementStillResolvesEveryLocalPhase()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(Local(battle, first).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(Local(battle, second).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
            AssertAligned(battle, first, second);
        }

        [Test]
        public void SuccessfulMovementAndLocalPhaseShareOneTransition()
        {
            var first = CreateBastion(FirstId);
            InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            var vehicle = CreateVehicle();
            var battle = Create(first, vehicle);
            var initial = battle.Space;
            Confirm(battle);
            var result = battle.TryResolvePhase(battle.CurrentTime, new[]
            {
                new BattleMoveRequest(first.Id, 10m), new BattleMoveRequest(vehicle.Id, 15m)
            });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(battle.Space, Is.SameAs(result.Space));
            Assert.That(initial.TryGetParticipant(first.Id, out var original), Is.True);
            Assert.That(original.Position.X, Is.Zero);
            Assert.That(battle.Space.TryGetParticipant(first.Id, out var moved), Is.True);
            Assert.That(moved.Position.X, Is.EqualTo(10m));
            Assert.That(moved.Bastion, Is.SameAs(first.Bastion));
            Assert.That(battle.Space.TryGetParticipant(vehicle.Id, out var movedVehicle), Is.True);
            Assert.That(movedVehicle.Position.X, Is.EqualTo(485m));
            Assert.That(Local(battle, first).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            AssertAligned(battle, first);
        }

        [Test]
        public void RejectedMovementLeavesAllLocalPhasesUntouchedAndAllowsRetry()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            var time = battle.CurrentTime;
            var space = battle.Space;
            var result = battle.TryResolvePhase(time, new[] { new BattleMoveRequest(second.Id, 10m) });
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(battle.Space, Is.SameAs(space));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local(battle, first).LastPhaseResult, Is.Null);
            Assert.That(Local(battle, second).LastPhaseResult, Is.Null);
            Assert.That(battle.IsFaulted, Is.False);
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void StaleTimeCannotRepeatLocalPhase()
        {
            var first = CreateBastion(FirstId);
            var battle = Create(first);
            Confirm(battle);
            var time = battle.CurrentTime;
            battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>());
            var last = Local(battle, first).LastPhaseResult;
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(Local(battle, first).LastPhaseResult, Is.SameAs(last));
            Assert.That(battle.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void ManagedSessionRejectsIndependentTransitions()
        {
            var first = CreateBastion(FirstId);
            var battle = Create(first);
            var local = Local(battle, first);
            Assert.Throws<InvalidOperationException>(() => local.ConfirmPlanning());
            Confirm(battle);
            Assert.Throws<InvalidOperationException>(() => local.ResolveCurrentPhase());
            Assert.Throws<InvalidOperationException>(() => local.BeginNextTurn());
            AssertAligned(battle, first);
        }

        [Test]
        public void IndependentCycleMutationIsRejectedBeforeOtherSessionsAdvance()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            var time = battle.CurrentTime;
            Assert.Throws<InvalidOperationException>(() => Local(battle, second).Cycle.TryConfirmPlanning());
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            AssertAligned(battle, first, second);
            Assert.That(battle.IsFaulted, Is.False);
            Confirm(battle);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void ManagedCycleCannotAdvanceAnActionPhaseIndependently()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            var time = battle.CurrentTime;
            var local = Local(battle, second);

            Assert.Throws<InvalidOperationException>(() => local.Cycle.TryAdvanceActionPhase());
            Assert.That(local.LastPhaseResult, Is.Null);
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            AssertAligned(battle, first, second);
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            AssertAligned(battle, first, second);
        }

        [Test]
        public void ManagedCycleCannotBeginNextTurnIndependently()
        {
            var first = CreateBastion(FirstId);
            var battle = Create(first);
            Confirm(battle);
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            var local = Local(battle, first);
            var time = battle.CurrentTime;
            var draft = local.Draft;

            Assert.Throws<InvalidOperationException>(() => local.Cycle.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>()));
            Assert.That(local.Draft, Is.SameAs(draft));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            AssertAligned(battle, first);

            battle.BeginNextTurn(time);
            Assert.That(local.Cycle.TurnNumber, Is.EqualTo(2));
            Assert.Throws<InvalidOperationException>(() => local.Cycle.TryConfirmPlanning());
            Confirm(battle);
            AssertAligned(battle, first);
        }

        [Test]
        public void ExternalPlanningCoordinatorCannotConfirmManagedCycle()
        {
            var first = CreateBastion(FirstId);
            var battle = Create(first);
            var local = Local(battle, first);
            var time = battle.CurrentTime;
            var planner = new TurnPlanningCoordinator();

            Assert.Throws<InvalidOperationException>(() => planner.TryConfirmPlan(local.Cycle, local.Draft));
            Assert.That(local.ConfirmedPlan, Is.Null);
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            AssertAligned(battle, first);
            Confirm(battle);
        }

        [Test]
        public void ExternalResolverCannotMutateManagedPhaseOrInvokeActivityCallback()
        {
            var first = CreateBastion(FirstId);
            InstallEngine(first.Bastion);
            var battle = Create(first);
            Confirm(battle);
            var local = Local(battle, first);
            var time = battle.CurrentTime;
            int callbackCount = 0;
            var resolver = new TurnPhaseResolver(local.Cycle, local.ConfirmedPlan, local.ExecutionRegistry,
                _ => { callbackCount++; return null; }, first.Bastion, Profiles());

            Assert.Throws<InvalidOperationException>(() => resolver.ResolvePhase(1));
            Assert.That(callbackCount, Is.Zero);
            Assert.That(local.LastPhaseResult, Is.Null);
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            AssertAligned(battle, first);
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            AssertAligned(battle, first);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IndependentResolverCannotAdvanceOwnedBastion(bool managedByBattle)
        {
            var first = CreateBastion(FirstId);
            InstallEngine(first.Bastion);
            BattleTurnCoordinator battle = managedByBattle ? Create(first) : null;
            var local = managedByBattle ? Local(battle, first) : new BastionTurnSession(first.Bastion, Profiles());
            if (managedByBattle)
                Confirm(battle);
            else
                Assert.That(local.ConfirmPlanning().IsSuccess, Is.True);

            var independentCycle = new TurnCycle(local.Cycle.TurnNumber,
                local.Cycle.ActionPhaseCount, local.Cycle.ActiveBrigades);
            Assert.That(independentCycle.TryConfirmPlanning().IsSuccess, Is.True);
            var registry = new OrderExecutionRegistry();
            int callbacks = 0;
            var resolver = new TurnPhaseResolver(independentCycle, local.ConfirmedPlan, registry,
                _ => { callbacks++; return null; }, first.Bastion, Profiles());
            var time = battle?.CurrentTime;

            Assert.Throws<InvalidOperationException>(() => resolver.ResolvePhase(1));
            Assert.That(callbacks, Is.Zero);
            Assert.That(registry.Count, Is.Zero);
            Assert.That(independentCycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(local.Cycle.CurrentActionPhase, Is.EqualTo(1));
            Assert.That(local.LastPhaseResult, Is.Null);

            if (managedByBattle)
            {
                Assert.That(battle.CurrentTime, Is.SameAs(time));
                Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
                AssertAligned(battle, first);
            }
            else
                Assert.That(local.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
            Assert.That(local.Cycle.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void StandaloneSessionOwnsItsCycleTransitions()
        {
            var local = new BastionTurnSession(new Bastion("Standalone", 4, 1), Profiles());
            Assert.Throws<InvalidOperationException>(() => local.Cycle.TryConfirmPlanning());
            Assert.That(local.Cycle.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(local.ConfirmPlanning().IsSuccess, Is.True);
            Assert.Throws<InvalidOperationException>(() => local.Cycle.TryAdvanceActionPhase());
            Assert.That(local.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
            Assert.That(local.ResolveCurrentPhase().ActionPhase, Is.EqualTo(2));
            Assert.Throws<InvalidOperationException>(() => local.Cycle.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>()));
            Assert.That(local.BeginNextTurn().IsSuccess, Is.True);
            Assert.That(local.Cycle.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void IndependentTurnCycleRetainsPublicTransitions()
        {
            var cycle = new TurnCycle(1, 1);
            Assert.That(cycle.TryConfirmPlanning().IsSuccess, Is.True);
            Assert.That(cycle.TryAdvanceActionPhase().IsSuccess, Is.True);
            Assert.That(cycle.TryBeginNextTurn(Array.Empty<TurnBrigadeParticipant>()).IsSuccess, Is.True);
            Assert.That(cycle.TurnNumber, Is.EqualTo(2));
            Assert.That(cycle.Stage, Is.EqualTo(TurnStage.Planning));
        }

        [Test]
        public void NextTurnResetsLocalDraftsAndPreservesSharedTurnNumber()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var battle = Create(first, second);
            Confirm(battle);
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            Assert.That(battle.CurrentTime.Stage, Is.EqualTo(TurnStage.TurnEnd));
            battle.BeginNextTurn(battle.CurrentTime);
            Assert.That(battle.CurrentTime.TurnNumber, Is.EqualTo(2));
            Assert.That(Local(battle, first).Draft.TurnNumber, Is.EqualTo(2));
            Assert.That(Local(battle, second).LastPhaseResult, Is.Null);
            AssertAligned(battle, first, second);
            Confirm(battle);
            battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>());
            Assert.That(Local(battle, first).LastPhaseResult.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void CorruptedPowerTimelineFaultsBeforeLocalExecutionAndPreventsReplay()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            // Inject an invalid imported timeline before acquiring ownership.
            second.Bastion.ResolveAccumulatorCharging(2, 1, 1);
            var battle = Create(first, second);
            Confirm(battle);
            var time = battle.CurrentTime;
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(battle.IsFaulted, Is.True);
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(Local(battle, first).LastPhaseResult, Is.Null);
            Assert.That(Local(battle, second).LastPhaseResult, Is.Null);
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
        }

        [Test]
        public void FaultedBattleRejectsRetainedSessionAndDraftCommandsBeforeBudgetCreation()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var engine = InstallEngine(first.Bastion);
            second.Bastion.ResolveAccumulatorCharging(2, 1, 1);
            var battle = Create(first, second);
            var local = Local(battle, first);
            var draft = local.Draft;
            var brigade = first.Bastion.Brigades.Single();
            var order = new PrepareWeaponMountOrder(Guid.NewGuid(), brigade.Id, engine.Id, "test");
            var reservation = new PhaseReservation(order.OrderId, 1, brigade.Id);
            Confirm(battle);
            var time = battle.CurrentTime;
            var space = battle.Space;
            var journal = battle.FireJournal;
            var plan = local.ConfirmedPlan;
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(battle.IsFaulted, Is.False);
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()));
            Assert.That(battle.IsFaulted, Is.True);

            // The retained session previously opened a new budget here and shed the engine.
            Assert.Throws<InvalidOperationException>(() => local.GetCurrentPhaseGridEnergyBudget());
            // A public Bastion read may return an existing budget, but cannot create one.
            Assert.Throws<InvalidOperationException>(() => first.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1));
            Assert.Throws<InvalidOperationException>(() => local.TryPlanMove(brigade.Id, engine.Id, 1));
            Assert.Throws<InvalidOperationException>(() => local.TryPlanRoute(brigade.Id, engine.Id, 1));
            Assert.Throws<InvalidOperationException>(() => local.TryPlanWeaponPreparation(brigade.Id, engine.Id, "test", 1));
            Assert.Throws<InvalidOperationException>(() => local.TryPlanWeaponReload(brigade.Id, engine.Id, "test", 1));
            Assert.Throws<InvalidOperationException>(() => local.TryPlanAmmoFeedDelivery(null, null, out _));
            Assert.Throws<InvalidOperationException>(() => local.TryCancelAmmoFeedDelivery(Guid.NewGuid()));
            Assert.Throws<InvalidOperationException>(() => draft.TryAddOrder(order));
            Assert.Throws<InvalidOperationException>(() => draft.TryAddReservation(reservation));
            Assert.Throws<InvalidOperationException>(() => draft.TryAddOrderWithReservation(order, reservation));
            Assert.Throws<InvalidOperationException>(() => draft.TryAddOrdersWithReservations(
                new[] { ((ITurnOrder)order, reservation) }));

            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(local.Draft, Is.SameAs(draft));
            Assert.That(draft.OrderCount, Is.Zero);
            Assert.That(draft.ReservationCount, Is.Zero);
            Assert.That(local.ConfirmedPlan, Is.SameAs(plan));
            Assert.That(local.ActiveAmmoFeedDeliveryJobs, Is.Empty);
            Assert.That(local.RoutePlans, Is.Empty);
            Assert.That(local.ExecutionRegistry.Count, Is.Zero);
            Assert.That(local.LastPhaseResult, Is.Null);
            Assert.That(Local(battle, first), Is.SameAs(local));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(battle.Space, Is.SameAs(space));
            Assert.That(battle.FireJournal, Is.SameAs(journal));
            Assert.That(battle.IsFaulted, Is.True);
        }

        [Test]
        public void StandaloneLocalSessionCanStillAdvanceNormally()
        {
            var local = new BastionTurnSession(new Bastion("Standalone", 4, 1), Profiles());
            Assert.That(local.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(local.ResolveCurrentPhase().ActionPhase, Is.EqualTo(1));
            Assert.That(local.ResolveCurrentPhase().ActionPhase, Is.EqualTo(2));
            Assert.That(local.BeginNextTurn().IsSuccess, Is.True);
        }

        [Test]
        public void PreviewPowerDistributionDoesNotMutateActualModes()
        {
            var first = CreateBastion(FirstId);
            var engine = InstallEngine(first.Bastion);
            var preview = first.Bastion.PreviewPowerDistribution();
            Assert.That(preview.Allocations.Single(item => item.ModuleId == engine.Id).EffectiveMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(engine.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(first.Bastion.ResolvePowerDistribution().PowerReserve, Is.EqualTo(preview.PowerReserve));
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
        }

        [Test]
        public void RequestedActiveEngineCannotMoveWithoutRealGridPower()
        {
            var first = CreateBastion(FirstId);
            var engine = InstallEngine(first.Bastion);
            var battle = Create(first);
            Confirm(battle);
            var time = battle.CurrentTime;
            var result = battle.TryResolvePhase(time, new[] { new BattleMoveRequest(first.Id, 10m) });
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(Local(battle, first).LastPhaseResult, Is.Null);
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            InstallGenerator(first.Bastion);
            Assert.That(battle.TryResolvePhase(time, new[] { new BattleMoveRequest(first.Id, 10m) }).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
        }

        [Test]
        public void RejectedMovementDoesNotFreezeOtherBastionPower()
        {
            var first = CreateBastion(FirstId);
            var second = CreateBastion(SecondId);
            var engine = InstallEngine(first.Bastion);
            var generator = InstallGenerator(first.Bastion);
            var battle = Create(first, second);
            Confirm(battle);
            var time = battle.CurrentTime;
            var result = battle.TryResolvePhase(time, new[] { new BattleMoveRequest(second.Id, 10m) });
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(Local(battle, first).LastPhaseResult, Is.Null);
            generator.SetPowerMode(ModulePowerMode.Offline);
            var budget = Local(battle, first).GetCurrentPhaseGridEnergyBudget();
            Assert.That(budget.InitialPowerReserve, Is.Zero);
            Assert.That(budget.PowerDistribution.GrossPowerGeneration, Is.Zero);
            Assert.That(battle.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(budget.IsClosed, Is.True);
        }

        [Test]
        public void RaisingEnginePriorityAllowsRetryWithoutPartialPowerChanges()
        {
            var first = CreateBastion(FirstId, 10);
            var engine = InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            InstallCompetingLoads(first.Bastion);
            engine.SetPowerPriority(PowerPriority.Low);
            var battle = Create(first);
            Confirm(battle);
            var time = battle.CurrentTime;
            var moves = new[] { new BattleMoveRequest(first.Id, 10m) };
            Assert.That(battle.TryResolvePhase(time, moves).FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            engine.SetPowerPriority(PowerPriority.Critical);
            Assert.That(battle.TryResolvePhase(time, moves).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(first.Bastion.Modules.Any(module => module.RequestedPowerMode == ModulePowerMode.Active && module.EffectivePowerMode != ModulePowerMode.Active), Is.True);
        }

        [Test]
        public void ManualShutdownOverridesCriticalPriority()
        {
            var first = CreateBastion(FirstId);
            var engine = InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            engine.SetPowerPriority(PowerPriority.Critical);
            engine.SetPowerMode(ModulePowerMode.Offline);
            var battle = Create(first);
            Confirm(battle);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(engine.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Offline));
            engine.SetPowerMode(ModulePowerMode.Active);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, new[] { new BattleMoveRequest(first.Id, 10m) }).IsSuccess, Is.True);
        }

        [Test]
        public void ShuttingDownCompetingLoadRestoresOriginalEngineRequestNextPhase()
        {
            var first = CreateBastion(FirstId, 10);
            var engine = InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            InstallCompetingLoads(first.Bastion);
            engine.SetPowerPriority(PowerPriority.Low);
            var battle = Create(first);
            Confirm(battle);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Standby));
            Assert.That(engine.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(first.Bastion.TryGetModuleAt(new GridPosition(3, 0), out var load), Is.True);
            load.SetPowerMode(ModulePowerMode.Offline);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, new[] { new BattleMoveRequest(first.Id, 10m) }).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
        }

        [Test]
        public void DestroyedGeneratorStopsMovementInNextPhase()
        {
            var first = CreateBastion(FirstId);
            var engine = InstallEngine(first.Bastion);
            var generator = InstallGenerator(first.Bastion);
            var battle = Create(first);
            Confirm(battle);
            var moves = new[] { new BattleMoveRequest(first.Id, 10m) };
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, moves).IsSuccess, Is.True);
            generator.ApplyDamage(generator.CurrentDurability);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, moves).FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(Local(battle, first).LastPhaseResult.ActionPhase, Is.EqualTo(1));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(generator.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
        }

        [Test]
        public void CoordinatedMovementAndChargingUseTheSamePhasePowerReserve()
        {
            var first = CreateBastion(FirstId);
            InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            var bank = InstallBank(first.Bastion, 3);
            Assert.That(bank.TryGetEnergyAccumulator("main", out var accumulator), Is.True);
            var battle = Create(first);
            Confirm(battle);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, new[] { new BattleMoveRequest(first.Id, 10m) }).IsSuccess, Is.True);
            var budget = first.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1);
            Assert.That(budget.PowerDistribution.GrossPowerGeneration, Is.EqualTo(40));
            Assert.That(budget.InitialPowerReserve, Is.EqualTo(32));
            Assert.That(budget.ChargingSpentEnergyUnits, Is.EqualTo(32));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(32));
            Assert.That(budget.IsClosed, Is.True);
        }

        [Test]
        public void ExistingPhaseBudgetIsReusedWithoutRegeneratingSpentEnergy()
        {
            var first = CreateBastion(FirstId);
            InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            var bank = InstallBank(first.Bastion, 3);
            Assert.That(bank.TryGetEnergyAccumulator("main", out var accumulator), Is.True);
            var battle = Create(first);
            Confirm(battle);
            var budget = Local(battle, first).GetCurrentPhaseGridEnergyBudget();
            Assert.That(budget.TrySpendForDirectGrid(12), Is.True);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, new[] { new BattleMoveRequest(first.Id, 10m) }).IsSuccess, Is.True);
            Assert.That(first.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            Assert.That(budget.ChargingSpentEnergyUnits, Is.EqualTo(20));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(20));
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(32));
        }

        [Test]
        public void RejectedMovementPreservesRetainedBudgetAndSuccessfulRetryClosesItOnce()
        {
            var first = CreateBastion(FirstId);
            var engine = InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            var bank = InstallBank(first.Bastion, 3);
            Assert.That(bank.TryGetEnergyAccumulator("main", out var accumulator), Is.True);
            var battle = Create(first);
            Confirm(battle);
            var local = Local(battle, first);
            var time = battle.CurrentTime;
            var budget = local.GetCurrentPhaseGridEnergyBudget();
            var distribution = budget.PowerDistribution;
            Assert.That(budget.TrySpendForDirectGrid(12), Is.True);
            var remaining = budget.RemainingEnergyUnits;
            engine.SetPowerMode(ModulePowerMode.Offline);
            var moves = new[] { new BattleMoveRequest(first.Id, 10m) };
            Assert.That(battle.TryResolvePhase(time, moves).FailureReason,
                Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(battle.CurrentTime, Is.SameAs(time));
            Assert.That(local.GetCurrentPhaseGridEnergyBudget(), Is.SameAs(budget));
            Assert.That(budget.PowerDistribution, Is.SameAs(distribution));
            Assert.That(budget.IsClosed, Is.False);
            Assert.That(budget.RemainingEnergyUnits, Is.EqualTo(remaining));
            Assert.That(accumulator.StoredEnergyUnits, Is.Zero);

            engine.SetPowerMode(ModulePowerMode.Active);
            Assert.That(battle.TryResolvePhase(time, moves).IsSuccess, Is.True);
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(budget.TotalSpentEnergyUnits, Is.EqualTo(32));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(20));
            Assert.Throws<InvalidOperationException>(() => battle.TryResolvePhase(time, moves));
            Assert.That(accumulator.StoredEnergyUnits, Is.EqualTo(20));
            Assert.That(first.Bastion.GetOrCreatePhaseGridEnergyBudget(1, 1, 1), Is.SameAs(budget));
            var next = local.GetCurrentPhaseGridEnergyBudget();
            Assert.That(next, Is.Not.SameAs(budget));
            Assert.That(next.ActionPhase, Is.EqualTo(2));
            Assert.That(next.TotalSpentEnergyUnits, Is.Zero);
        }

        [Test]
        public void NewPowerRequestCannotIncreaseAlreadyFrozenGrant()
        {
            var first = CreateBastion(FirstId);
            var engine = InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            engine.SetPowerMode(ModulePowerMode.Offline);
            var battle = Create(first);
            Confirm(battle);
            var budget = Local(battle, first).GetCurrentPhaseGridEnergyBudget();
            engine.SetPowerMode(ModulePowerMode.Active);
            var moves = new[] { new BattleMoveRequest(first.Id, 10m) };
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, moves).FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(budget.IsClosed, Is.True);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, moves).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
        }

        [Test]
        public void ManualShutdownAfterBudgetOpeningDoesNotReviveEngine()
        {
            var first = CreateBastion(FirstId);
            var engine = InstallEngine(first.Bastion);
            InstallGenerator(first.Bastion);
            var battle = Create(first);
            Confirm(battle);
            var budget = Local(battle, first).GetCurrentPhaseGridEnergyBudget();
            engine.SetPowerMode(ModulePowerMode.Offline);
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, new[] { new BattleMoveRequest(first.Id, 10m) }).FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(budget.InitialPowerReserve, Is.EqualTo(34));
        }

        private static BrigadeWorkProfileCatalog Profiles() => InitialBrigadeWorkProfiles.CreateCatalog();

        private static BattleTurnCoordinator Create(params BattleParticipant[] participants)
        {
            return new BattleTurnCoordinator(new BattleSpace(participants), Profiles());
        }

        private static BattleParticipant CreateBastion(Guid id, int width = 4)
        {
            var bastion = new Bastion(id, "Bastion", width, 1);
            return BattleParticipant.FromBastion(bastion, SideId, default, new BattleGeometry(width * 10m, 10m, BattleFacing.Right))
                .WithMovementLimits(new BattleMovementLimits(100m, 40m, 0m));
        }

        private static BattleParticipant CreateVehicle()
        {
            return new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Vehicle", new BattlePosition(500m, 0m),
                new BattleGeometry(5m, 2m, BattleFacing.Left)).WithMovementLimits(new BattleMovementLimits(50m, 20m, 0m));
        }

        private static ModuleInstance InstallEngine(Bastion bastion)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            placement.Module.SetPowerMode(ModulePowerMode.Active);
            var crew = new Brigade(1, BrigadeType.Mechanic, 3, 3, experience: 50);
            Assert.That(bastion.TryAddBrigade(crew), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(crew.Id, placement.Module.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(crew.Id).IsSuccess, Is.True);
            return placement.Module;
        }

        private static ModuleInstance InstallGenerator(Bastion bastion)
        {
            return InstallActive(bastion, ModuleDefinitionIds.StandardGeneratorRoom, 1);
        }

        private static ModuleInstance InstallActive(Bastion bastion, string definitionId, int x)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(definitionId);
            var placed = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(placed.IsSuccess, Is.True);
            placed.Module.SetPowerMode(ModulePowerMode.Active);
            return placed.Module;
        }

        private static ModuleInstance InstallBank(Bastion bastion, int x)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.bank", "test.bank", source.Category, source.Type,
                new GridSize(1, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, 2, 2, 0,
                source.CrewRequirement, new IModuleFeatureDefinition[] { new EnergyAccumulatorFeatureDefinition("main", 500, 100, 100) });
            var placed = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(placed.IsSuccess, Is.True);
            return placed.Module;
        }

        private static void InstallCompetingLoads(Bastion bastion)
        {
            InstallActive(bastion, ModuleDefinitionIds.StandardRepairBay, 3);
            InstallActive(bastion, ModuleDefinitionIds.StandardRepairBay, 5);
            InstallActive(bastion, ModuleDefinitionIds.StandardRepairBay, 7);
        }

        private static BastionTurnSession Local(BattleTurnCoordinator battle, BattleParticipant participant)
        {
            Assert.That(battle.TryGetLocalSession(participant.Id, out var session), Is.True);
            return session;
        }

        private static void Confirm(BattleTurnCoordinator battle)
        {
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out var failed), Is.True);
            Assert.That(failed, Is.Null);
        }

        private static void AssertAligned(BattleTurnCoordinator battle, params BattleParticipant[] participants)
        {
            foreach (BattleParticipant participant in participants)
            {
                var cycle = Local(battle, participant).Cycle;
                Assert.That(cycle.TurnNumber, Is.EqualTo(battle.CurrentTime.TurnNumber));
                Assert.That(cycle.Stage, Is.EqualTo(battle.CurrentTime.Stage));
                Assert.That(cycle.CurrentActionPhase, Is.EqualTo(battle.CurrentTime.CurrentActionPhase));
                Assert.That(cycle.ActionPhaseCount, Is.EqualTo(battle.CurrentTime.ActionPhaseCount));
            }
        }
    }
}
