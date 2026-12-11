using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ShieldModuleStateTests
    {
        private static readonly BastionHullMask Hull = new BastionHullMask(4, 4);
        private static readonly GridPosition Origin = new GridPosition(1, 2);
        private static ShieldModuleFeatureDefinition Definition(bool global = true, long capacity = 100) =>
            new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(capacity, capacity, 1, 3, 1),
                global, new GridPosition(0, 0), 2, 10);

        private static ShieldModuleState Ready(long charge)
        {
            var initial = new ShieldModuleState(Definition());
            Assert.That(initial.TryRequestConfiguration(Hull, Origin, ShieldCoverageMode.Local,
                GridDirection.Up, out var state), Is.True);
            state = state.AssessPhase(true, 100, out var spent);
            Assert.That(spent, Is.Zero);
            state = state.AssessPhase(true, 100, out spent);
            Assert.That(spent, Is.Zero);
            return state.AssessPhase(true, charge, out _);
        }

        [Test]
        public void InstalledModuleStartsUnconfiguredAndUncharged()
        {
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.shield.state", "test.shield.state.name", sample.Category, sample.Type,
                new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0, new CrewRequirement(0, 0, 0),
                new IModuleFeatureDefinition[] { Definition() });
            var grid = new BastionGrid(4, 4);
            var installed = grid.TryPlaceModule(definition, Origin);
            Assert.That(installed.IsSuccess, Is.True);
            Assert.That(installed.Module.Shield.Stage, Is.EqualTo(ShieldSetupStage.Unconfigured));
            Assert.That(installed.Module.Shield.Field.CurrentCharge, Is.Zero);
            Assert.That(installed.Module.Shield.IsFieldActive(true), Is.False);
            Assert.That(new ModuleInstance(sample, Origin).Shield, Is.Null);
        }

        [TestCase(35L, 10L)]
        [TestCase(100L, 75L)]
        [TestCase(20L, 0L)]
        public void ReconfigurationCostsQuarterOfMaximumAndDoesNotMutateOldSnapshot(long charge, long expected)
        {
            var old = Ready(charge);
            Assert.That(old.TryRequestConfiguration(Hull, Origin, ShieldCoverageMode.Local,
                GridDirection.Left, out var next), Is.True);
            Assert.That(next.Field.CurrentCharge, Is.EqualTo(expected));
            Assert.That(old.Field.CurrentCharge, Is.EqualTo(charge));
            Assert.That(next.SetupPhasesRemaining, Is.EqualTo(2));
            Assert.That(next.IsFieldActive(true), Is.False);
            next = next.AssessPhase(true, 100, out var spent);
            Assert.That(spent, Is.Zero);
            Assert.That(next.IsFieldActive(true), Is.False);
            next = next.AssessPhase(true, 100, out spent);
            Assert.That(spent, Is.Zero);
            Assert.That(next.IsFieldActive(true), Is.EqualTo(expected >= 10));
            if (expected < 10)
            {
                next = next.AssessPhase(true, 10, out spent);
                Assert.That(spent, Is.EqualTo(10));
                Assert.That(next.IsFieldActive(true), Is.True);
            }
        }

        [Test]
        public void RepeatedRequestAndPowerLossDoNotRestartOrAdvanceSetup()
        {
            var old = Ready(100);
            Assert.That(old.TryRequestConfiguration(Hull, Origin, ShieldCoverageMode.Global, null, out var next), Is.True);
            Assert.That(next.TryRequestConfiguration(Hull, Origin, ShieldCoverageMode.Global, null, out var same), Is.True);
            Assert.That(same, Is.SameAs(next));
            Assert.That(next.TryRequestConfiguration(Hull, Origin, ShieldCoverageMode.Local, GridDirection.Left, out same), Is.False);
            Assert.That(same, Is.SameAs(next));
            Assert.That(next.AssessPhase(false, 100, out var spent), Is.SameAs(next));
            Assert.That(spent, Is.Zero);
            Assert.That(next.Field.CurrentCharge, Is.EqualTo(75));
        }

        [Test]
        public void LocalOnlyCannotRequestGlobalOrUnavailableSide()
        {
            var state = new ShieldModuleState(Definition(false));
            Assert.That(state.TryRequestConfiguration(Hull, Origin, ShieldCoverageMode.Global, null, out var next), Is.False);
            Assert.That(next, Is.SameAs(state));
            Assert.That(state.TryRequestConfiguration(Hull, new GridPosition(1, 1), ShieldCoverageMode.Local,
                GridDirection.Up, out next), Is.False);
            Assert.That(next, Is.SameAs(state));
        }

        [Test]
        public void QuarterLossRoundsUpAndDoesNotOverflow()
        {
            Assert.That(Definition(capacity: 101).ReconfigurationChargeLoss, Is.EqualTo(26));
            Assert.That(Definition(capacity: long.MaxValue).ReconfigurationChargeLoss,
                Is.EqualTo(long.MaxValue / 4 + 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ShieldModuleFeatureDefinition(
                Definition().Field, true, null, 2, 10, 101));
        }
    }
}
