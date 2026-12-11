using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleShieldGeometryQueryTests
    {
        private static BattleParticipant Create(BattleFacing facing, out ModuleInstance module,
            ShieldCoverageMode mode = ShieldCoverageMode.Local, GridDirection? direction = GridDirection.Up)
        {
            var bastion = new Bastion("Shield geometry", 4, 4);
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.shield.geometry", "test.shield.geometry.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[] {
                    new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100, 10, 1, 3, 1),
                        true, new GridPosition(0, 0), 2, 10) });
            var placement = bastion.TryInstallModule(definition, new GridPosition(1, 2));
            Assert.That(placement.IsSuccess, Is.True);
            module = placement.Module;
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            if (mode != ShieldCoverageMode.Unconfigured)
                Assert.That(session.TryRequestShieldConfiguration(module.Id, mode, direction), Is.True);
            return BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(100m, 20m),
                new BattleGeometry(40m, 40m, facing));
        }

        [TestCase(BattleFacing.Right, 80, 110, 90)]
        [TestCase(BattleFacing.Left, 120, 90, 110)]
        public void LocalRoofIsOneMirroredSegmentAndCellSeamIsNotAFieldEdge(BattleFacing facing,
            int startX, int endX, int seamX)
        {
            var participant = Create(facing, out var module);
            var before = module.Shield;
            var result = BattleShieldGeometryQuery.Assess(participant, module.Id,
                new BattlePosition(seamX, 75m), new BattlePosition(seamX, 55m));
            Assert.That(result.Status, Is.EqualTo(BattleShieldGeometryStatus.Captured));
            Assert.That(result.Boundaries.Count, Is.EqualTo(1));
            Assert.That(result.Boundaries[0].Start, Is.EqualTo(new BattlePosition(startX, 65m)));
            Assert.That(result.Boundaries[0].End, Is.EqualTo(new BattlePosition(endX, 65m)));
            Assert.That(result.Contacts.Count, Is.EqualTo(1));
            Assert.That(result.Contacts[0].Contact.Kind, Is.EqualTo(BattleBoundaryContactKind.Crossing));
            Assert.That(result.Contacts[0].Contact.EntryFraction, Is.EqualTo(0.5m));
            Assert.That(result.Shield, Is.SameAs(before));
            Assert.That(module.Shield, Is.SameAs(before));
            Assert.That(before.IsFieldActive(true), Is.False);
        }

        [Test]
        public void LocalFieldDoesNotExtendBeyondItsThreeCells()
        {
            var participant = Create(BattleFacing.Right, out var module);
            var miss = BattleShieldGeometryQuery.Assess(participant, module.Id,
                new BattlePosition(115m, 75m), new BattlePosition(115m, 55m));
            Assert.That(miss.Status, Is.EqualTo(BattleShieldGeometryStatus.Captured));
            Assert.That(miss.Contacts, Is.Empty);
            var edge = BattleShieldGeometryQuery.Assess(participant, module.Id,
                new BattlePosition(110m, 75m), new BattlePosition(110m, 55m));
            Assert.That(edge.Contacts.Single().Contact.Kind, Is.EqualTo(BattleBoundaryContactKind.Touch));
        }

        [Test]
        public void GlobalFieldHasFourBoundariesAndContactsFollowTrajectoryOrder()
        {
            var participant = Create(BattleFacing.Right, out var module, ShieldCoverageMode.Global, null);
            var result = BattleShieldGeometryQuery.Assess(participant, module.Id,
                new BattlePosition(50m, 40m), new BattlePosition(150m, 40m));
            Assert.That(result.Boundaries.Count, Is.EqualTo(4));
            Assert.That(result.Contacts.Select(c => c.Contact.EntryFraction), Is.EqualTo(new[] { 0.25m, 0.75m }));
            Assert.That(result.Contacts.Select(c => c.Contact.Kind), Is.All.EqualTo(BattleBoundaryContactKind.Crossing));
            Assert.That(result.Shield, Is.SameAs(module.Shield));
        }

        [Test]
        public void UnconfiguredAndMissingModuleAreNotCapturedMisses()
        {
            var participant = Create(BattleFacing.Right, out var module, ShieldCoverageMode.Unconfigured, null);
            Assert.That(BattleShieldGeometryQuery.Assess(participant, module.Id, default, default).Status,
                Is.EqualTo(BattleShieldGeometryStatus.Unconfigured));
            Assert.That(BattleShieldGeometryQuery.Assess(participant, Guid.NewGuid(), default, default).Status,
                Is.EqualTo(BattleShieldGeometryStatus.ModuleUnavailable));
        }
    }
}
