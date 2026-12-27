using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class BattleIntelStructurePresentationTests
    {
        [Test]
        public void PrebattleAndBattlePlanAgeRemainIndependentOfCurrentContact()
        {
            Guid side = Guid.NewGuid(), target = Guid.NewGuid(), scanned = Guid.NewGuid(), lastKnown = Guid.NewGuid();
            var plan = new BattleIntelStructurePlan(2, 2, 3m, 2m, default,
                new[] { new BattleIntelModuleFootprint(default, new GridSize(1, 2), "known.shaft") },
                Array.Empty<GridPosition>(), Array.Empty<GridPosition>());
            var reports = new[]
            {
                BattleIntelStructureObservation.FromPrebattleReconnaissance(target, plan, 10L),
                BattleIntelStructureObservation.FromBattle(scanned, plan, BattleIntelStructureSource.TacticalScanner, 1, 2),
                BattleIntelStructureObservation.FromBattle(lastKnown, plan, BattleIntelStructureSource.Boarding, 1, 1)
            };
            var contact = new BattleIntelContact(target, new BattlePosition(50m, 0m), 1, 2, new BattleGeometry(6m, 4m, BattleFacing.Left));
            var intel = new BattleIntelSnapshot(side, 1, 2, new[] { contact }, Array.Empty<BattleIntelAreaObservation>(),
                Array.Empty<BattleIntelThreatObservation>(), Array.Empty<BattleIntelCombatEventObservation>(), reports);
            var visible = BattleIntelPresentationState.Capture(side, intel);

            Assert.That(visible.TryGetStructure(target, out var before), Is.True);
            Assert.That(before.Plan, Is.SameAs(plan));
            Assert.That(before.Freshness, Is.EqualTo(BattleStructureFreshness.Prebattle));
            Assert.That(before.StrategicObservationTick, Is.EqualTo(10L));
            Assert.That(before.ObservedTurnNumber, Is.Null);
            Assert.That(visible.Contacts.Single().Freshness, Is.EqualTo(BattleContactFreshness.CurrentAtSnapshot));
            Assert.That(visible.TryGetStructure(scanned, out var current), Is.True);
            Assert.That(current.Freshness, Is.EqualTo(BattleStructureFreshness.CurrentAtSnapshot));
            Assert.That(visible.TryGetStructure(lastKnown, out var previous), Is.True);
            Assert.That(previous.Freshness, Is.EqualTo(BattleStructureFreshness.LastKnown));
            Assert.That(visible.TryGetContact(scanned, out _), Is.False);
            Assert.That(visible.EstimateAim(BattleAimTarget.AtParticipant(scanned, default)).Status,
                Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(before.Plan.GetCellKnowledge(new GridPosition(1, 1)), Is.EqualTo(BattleIntelStructuralCellKnowledge.Unknown));
            Assert.Throws<NotSupportedException>(() => ((IList<ObservedBattleStructureState>)visible.Structures).Clear());
            Assert.Throws<ArgumentException>(() => BattleIntelPresentationState.Capture(Guid.NewGuid(), intel));
        }

        [TestCase(TechnicalBattleScenarioKind.BastionDuel, 9, 4)]
        [TestCase(TechnicalBattleScenarioKind.AssaultBase, 7, 3)]
        public void TechnicalScenarioDisclosesOnlyExplicitPartialOrFullStructure(TechnicalBattleScenarioKind kind, int width, int decks)
        {
            foreach (var mode in new[] { TechnicalBattleIntelMode.KnownContact, TechnicalBattleIntelMode.Unobserved,
                TechnicalBattleIntelMode.SuspectedArea })
            {
                var oldMode = TechnicalBattleScenario.Create(kind, mode).Capture();
                Assert.That(oldMode.Intel.Structures, Is.Empty);
            }

            var partial = TechnicalBattleScenario.Create(kind, TechnicalBattleIntelMode.KnownPartialStructure).Capture();
            var partialReport = partial.Intel.Structures.Single();
            Assert.That(partialReport.ParticipantId, Is.EqualTo(partial.Intel.Contacts.Single().ParticipantId));
            Assert.That(partialReport.Plan.Width, Is.EqualTo(width));
            Assert.That(partialReport.Plan.DeckCount, Is.EqualTo(decks));
            Assert.That(partialReport.Plan.HasCompleteCellCoverage, Is.False);
            Assert.That(partialReport.Plan.Modules.Count, Is.EqualTo(1));
            Assert.That(partialReport.Plan.EmptyCompartments.Count, Is.LessThanOrEqualTo(1));
            Assert.That(partialReport.Plan.OutsideHullCells, Is.Empty);

            var full = TechnicalBattleScenario.Create(kind, TechnicalBattleIntelMode.KnownFullStructure).Capture();
            var report = full.Intel.Structures.Single();
            Assert.That(report.ParticipantId, Is.EqualTo(full.Intel.Contacts.Single().ParticipantId));
            Assert.That(report.Source, Is.EqualTo(BattleIntelStructureSource.ScenarioDisclosure));
            Assert.That(report.Plan.HasCompleteCellCoverage, Is.True);
            Assert.That(report.Plan.KnownCellCount, Is.EqualTo((long)width * decks));
            Assert.That(report.Plan.Modules.Count, Is.GreaterThan(partialReport.Plan.Modules.Count));
            Assert.That(report.Plan.Modules.All(module => module.DefinitionId != null), Is.True);
            Assert.That(full.Owned.TryGetBastion(report.ParticipantId, out _), Is.False);
            Assert.That(full.OwnGridLayouts.Count, Is.EqualTo(1));
            Assert.That(full.Owned.ExternalRoster.Participants.Count, Is.EqualTo(1));
        }
    }
}
