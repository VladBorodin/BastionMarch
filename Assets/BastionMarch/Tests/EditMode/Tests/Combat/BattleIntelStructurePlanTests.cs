using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    public sealed class BattleIntelStructurePlanTests
    {
        private static BattleIntelStructurePlan CreatePlan(IEnumerable<BattleIntelModuleFootprint> modules = null,
            IEnumerable<GridPosition> empty = null, IEnumerable<GridPosition> outside = null) =>
            new BattleIntelStructurePlan(3, 2, 3m, 2m, new BattlePosition(1m, 2m),
                modules ?? Array.Empty<BattleIntelModuleFootprint>(), empty ?? Array.Empty<GridPosition>(),
                outside ?? Array.Empty<GridPosition>());

        [Test]
        public void PartialPlanSeparatesUnknownEmptyModuleAndOutsideHullWithoutLiveIdentity()
        {
            var module = new BattleIntelModuleFootprint(new GridPosition(0, 0), new GridSize(2, 1));
            var modules = new List<BattleIntelModuleFootprint> { module };
            var vacant = new List<GridPosition> { new GridPosition(2, 1) };
            var outside = new List<GridPosition> { new GridPosition(0, 1) };
            var plan = CreatePlan(modules, vacant, outside);
            modules.Clear();
            vacant.Clear();
            outside.Clear();

            Assert.That(plan.GetCellKnowledge(new GridPosition(0, 0)), Is.EqualTo(BattleIntelStructuralCellKnowledge.ObservedModule));
            Assert.That(plan.GetCellKnowledge(new GridPosition(2, 1)), Is.EqualTo(BattleIntelStructuralCellKnowledge.EmptyCompartment));
            Assert.That(plan.GetCellKnowledge(new GridPosition(0, 1)), Is.EqualTo(BattleIntelStructuralCellKnowledge.OutsideHull));
            Assert.That(plan.GetCellKnowledge(new GridPosition(1, 1)), Is.EqualTo(BattleIntelStructuralCellKnowledge.Unknown));
            Assert.That(plan.GetCellKnowledge(new GridPosition(2, 0)), Is.EqualTo(BattleIntelStructuralCellKnowledge.Unknown));
            Assert.That(plan.TryGetModuleAt(new GridPosition(1, 0), out var captured), Is.True);
            Assert.That(captured, Is.SameAs(module));
            Assert.That(captured.DefinitionId, Is.Null);
            Assert.That(plan.TryGetModuleAt(new GridPosition(2, 0), out _), Is.False);
            Assert.That(plan.KnownCellCount, Is.EqualTo(4L));
            Assert.That(plan.HasCompleteCellCoverage, Is.False);
            Assert.That(plan.LocalGridBounds.Min, Is.EqualTo(new BattlePosition(1m, 2m)));
            Assert.That(plan.LocalGridBounds.Max, Is.EqualTo(new BattlePosition(10m, 6m)));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.GetCellKnowledge(new GridPosition(3, 0)));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleIntelModuleFootprint>)plan.Modules).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<GridPosition>)plan.EmptyCompartments).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<GridPosition>)plan.OutsideHullCells).Clear());
        }

        [Test]
        public void CompleteCellCoverageDoesNotInventUnknownModuleDefinition()
        {
            var plan = CreatePlan(new[] { new BattleIntelModuleFootprint(new GridPosition(0, 0), new GridSize(2, 2)) },
                new[] { new GridPosition(2, 0) }, new[] { new GridPosition(2, 1) });
            Assert.That(plan.KnownCellCount, Is.EqualTo(6L));
            Assert.That(plan.HasCompleteCellCoverage, Is.True);
            Assert.That(plan.Modules.Single().DefinitionId, Is.Null);
        }

        [Test]
        public void ContradictoryOrOutOfBoundsCellReportsAreRejected()
        {
            var first = new BattleIntelModuleFootprint(new GridPosition(0, 0), new GridSize(2, 1), "known");
            var second = new BattleIntelModuleFootprint(new GridPosition(1, 0), new GridSize(1, 2));
            var overlapping = new GridPosition(0, 0);
            var unoccupied = new GridPosition(2, 1);
            Assert.Throws<ArgumentException>(() => CreatePlan(new[] { first, second }));
            Assert.Throws<ArgumentException>(() => CreatePlan(new[] { first }, new[] { overlapping }));
            Assert.Throws<ArgumentException>(() => CreatePlan(new[] { first }, outside: new[] { overlapping }));
            Assert.Throws<ArgumentException>(() => CreatePlan(empty: new[] { unoccupied }, outside: new[] { unoccupied }));
            Assert.Throws<ArgumentException>(() => CreatePlan(empty: new[] { unoccupied, unoccupied }));
            Assert.Throws<ArgumentException>(() => CreatePlan(outside: new[] { new GridPosition(3, 0) }));
            Assert.Throws<ArgumentException>(() => CreatePlan(new[]
            {
                new BattleIntelModuleFootprint(new GridPosition(2, 0), new GridSize(2, 1))
            }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleIntelModuleFootprint(default, default));
            Assert.Throws<ArgumentException>(() => new BattleIntelModuleFootprint(default, new GridSize(1, 1), " "));
        }

        [Test]
        public void StrategicReportDoesNotCreateContactOrBattleTimestamp()
        {
            Guid side = Guid.NewGuid(), target = Guid.NewGuid();
            var observation = BattleIntelStructureObservation.FromPrebattleReconnaissance(target, CreatePlan(), 42L);
            var inputs = new List<BattleIntelStructureObservation> { observation };
            var intel = WithStructures(side, inputs);
            inputs.Clear();

            Assert.That(intel.TryGetStructure(target, out var saved), Is.True);
            Assert.That(saved, Is.SameAs(observation));
            Assert.That(saved.Source, Is.EqualTo(BattleIntelStructureSource.PrebattleReconnaissance));
            Assert.That(saved.StrategicObservationTick, Is.EqualTo(42L));
            Assert.That(saved.ObservedTurnNumber, Is.Null);
            Assert.That(saved.ObservedActionPhase, Is.Null);
            Assert.That(intel.TryGetContact(target, out _), Is.False);
            Assert.That(intel.Estimate(BattleAimTarget.AtParticipant(target, default)).Status,
                Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleIntelStructureObservation>)intel.Structures).Clear());
        }

        [Test]
        public void BattleReportsRejectFutureDuplicateAndMismatchedSourceTime()
        {
            Guid side = Guid.NewGuid(), target = Guid.NewGuid();
            var plan = CreatePlan();
            var current = BattleIntelStructureObservation.FromBattle(target, plan, BattleIntelStructureSource.TacticalScanner, 1, 1);
            var future = BattleIntelStructureObservation.FromBattle(target, plan, BattleIntelStructureSource.Boarding, 1, 2);
            var prebattle = BattleIntelStructureObservation.FromPrebattleReconnaissance(target, plan, 5L);
            Assert.That(current.StrategicObservationTick, Is.Null);
            Assert.Throws<ArgumentException>(() => WithStructures(side, new[] { future }));
            Assert.Throws<ArgumentException>(() => WithStructures(side, new[] { prebattle, current }));
            Assert.Throws<ArgumentOutOfRangeException>(() => BattleIntelStructureObservation.FromBattle(
                target, plan, BattleIntelStructureSource.PrebattleReconnaissance, 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => BattleIntelStructureObservation.FromPrebattleReconnaissance(target, plan, -1L));
            Assert.That(new BattleIntelSnapshot(side, 1, 1, Array.Empty<BattleIntelContact>()).Structures, Is.Empty);
        }

        private static BattleIntelSnapshot WithStructures(Guid side, IEnumerable<BattleIntelStructureObservation> structures) =>
            new BattleIntelSnapshot(side, 1, 1, Array.Empty<BattleIntelContact>(), Array.Empty<BattleIntelAreaObservation>(),
                Array.Empty<BattleIntelThreatObservation>(), Array.Empty<BattleIntelCombatEventObservation>(), structures);
    }
}
