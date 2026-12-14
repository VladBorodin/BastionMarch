using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BastionBattleGridMappingTests
    {
        [Test]
        public void GridUsesExplicitCellScaleAndOrigin()
        {
            var mapping = CreateMapping(new Bastion("Test", 4, 3));

            AssertBounds(mapping.LocalGridBounds, 2m, 1m, 12m, 10m);
            AssertBounds(mapping.GetCellLocalBounds(new GridPosition(1, 2)), 4.5m, 7m, 7m, 10m);
        }

        [Test]
        public void GridCanExactlyFitEnvelope()
        {
            var bastion = new Bastion("Test", 4, 3);
            var participant = CreateParticipant(bastion, BattleFacing.Right);
            var mapping = new BastionBattleGridMapping(participant, 4m, 4m, default);

            AssertBounds(mapping.LocalGridBounds, 0m, 0m, 16m, 12m);
        }

        [TestCase(BattleFacing.Right)]
        [TestCase(BattleFacing.Left)]
        public void FullEnvelopeCoverageDistinguishesPartialAndOffsetGrid(BattleFacing facing)
        {
            var participant = CreateParticipant(new Bastion("Test", 4, 3), facing);
            var full = new BastionBattleGridMapping(participant, 4m, 4m, default);
            var partial = new BastionBattleGridMapping(participant, 3m, 4m, default);
            // Ends at the envelope maximum, but does not start at its minimum.
            var offset = new BastionBattleGridMapping(participant, 3m, 4m, new BattlePosition(4m, 0m));
            var space = new BattleSpace(new[] { participant });

            Assert.That(full.Rebind(space).CoversEntireEnvelope, Is.True);
            Assert.That(partial.Rebind(space).CoversEntireEnvelope, Is.False);
            Assert.That(offset.Rebind(space).CoversEntireEnvelope, Is.False);
        }

        [Test]
        public void MappingRejectsMissingBastionOrGeometry()
        {
            var standalone = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Vehicle", default,
                new BattleGeometry(16m, 12m, BattleFacing.Right));
            var withoutGeometry = BattleParticipant.FromBastion(new Bastion("Test", 4, 3), Guid.NewGuid(), default);

            Assert.Throws<ArgumentNullException>(() => new BastionBattleGridMapping(null, 1m, 1m, default));
            Assert.Throws<ArgumentException>(() => new BastionBattleGridMapping(standalone, 1m, 1m, default));
            Assert.Throws<ArgumentException>(() => new BastionBattleGridMapping(withoutGeometry, 1m, 1m, default));
        }

        [Test]
        public void MappingRejectsNonPositiveCellDimensions()
        {
            var participant = CreateParticipant(new Bastion("Test", 4, 3), BattleFacing.Right);

            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionBattleGridMapping(participant, 0m, 1m, default));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BastionBattleGridMapping(participant, 1m, -1m, default));
        }

        [Test]
        public void MappingRejectsGridOutsideEnvelope()
        {
            var participant = CreateParticipant(new Bastion("Test", 4, 3), BattleFacing.Right);

            Assert.Throws<ArgumentException>(() => new BastionBattleGridMapping(participant, 5m, 1m, default));
            Assert.Throws<ArgumentException>(() => new BastionBattleGridMapping(participant, 1m, 5m, default));
            Assert.Throws<ArgumentException>(() => new BastionBattleGridMapping(participant, 1m, 1m, new BattlePosition(-1m, 0m)));
            Assert.Throws<ArgumentException>(() => new BastionBattleGridMapping(participant, 4m, 4m, new BattlePosition(1m, 0m)));
        }

        [Test]
        public void CellOutsideGridIsRejected()
        {
            var mapping = CreateMapping(new Bastion("Test", 4, 3));

            Assert.Throws<ArgumentOutOfRangeException>(() => mapping.GetCellLocalBounds(new GridPosition(-1, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => mapping.GetCellLocalBounds(new GridPosition(4, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => mapping.GetCellLocalBounds(new GridPosition(0, 3)));
        }

        [Test]
        public void ModuleOccupiesEntireMultiCellRegion()
        {
            var bastion = new Bastion("Test", 4, 3);
            var module = Install(bastion, new GridPosition(1, 1), large: true);
            var mapping = CreateMapping(bastion);

            Assert.That(mapping.TryGetModuleLocalBounds(module.Id, out var bounds), Is.True);
            AssertBounds(bounds, 4.5m, 4m, 9.5m, 10m);
        }

        [TestCase(BattleFacing.Right, 96.5, 101.5)]
        [TestCase(BattleFacing.Left, 98.5, 103.5)]
        public void WorldBoundsRespectFacingAndStayOrdered(BattleFacing facing, double minX, double maxX)
        {
            var bastion = new Bastion("Test", 4, 3);
            var module = Install(bastion, new GridPosition(1, 1), large: true);
            var mapping = CreateMapping(bastion, facing);

            Assert.That(mapping.TryGetModuleBattleBounds(module.Id, out var bounds), Is.True);
            AssertBounds(bounds, (decimal)minX, 24m, (decimal)maxX, 30m);
        }

        [Test]
        public void ModuleRemovalIsReflectedWithoutCachedCopies()
        {
            var bastion = new Bastion("Test", 4, 3);
            var mapping = CreateMapping(bastion);
            var module = Install(bastion, new GridPosition(1, 1));

            Assert.That(mapping.TryGetModuleLocalBounds(module.Id, out _), Is.True);
            Assert.That(bastion.TryRemoveModule(module.Id, out _), Is.True);
            Assert.That(mapping.TryGetModuleLocalBounds(module.Id, out _), Is.False);
            Assert.That(mapping.TryGetModuleBattleBounds(module.Id, out _), Is.False);
        }

        [Test]
        public void DestroyedModuleRetainsItsSpatialRegionUntilRemoved()
        {
            var bastion = new Bastion("Test", 4, 3);
            var module = Install(bastion, new GridPosition(1, 1));
            var mapping = CreateMapping(bastion);
            module.ApplyDamage(module.CurrentDurability);

            Assert.That(module.TechnicalState, Is.EqualTo(ModuleTechnicalState.Destroyed));
            Assert.That(mapping.TryGetModuleLocalBounds(module.Id, out var bounds), Is.True);
            AssertBounds(bounds, 4.5m, 4m, 7m, 7m);
        }

        [Test]
        public void CrewRegionFollowsActualCompartment()
        {
            var bastion = new Bastion("Test", 4, 3);
            var first = Install(bastion, new GridPosition(0, 0));
            var second = Install(bastion, new GridPosition(2, 1));
            var brigade = AddBrigade(bastion);
            var mapping = CreateMapping(bastion);

            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, first.Id).IsSuccess, Is.True);
            Assert.That(mapping.TryGetBrigadeBattleBounds(brigade.Id, out var bounds), Is.True);
            AssertBounds(bounds, 94m, 21m, 96.5m, 24m);
            Assert.That(bastion.TryUndeployBrigade(brigade.Id).IsSuccess, Is.True);
            Assert.That(mapping.TryGetBrigadeBattleBounds(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, second.Id).IsSuccess, Is.True);
            Assert.That(mapping.TryGetBrigadeBattleBounds(brigade.Id, out bounds), Is.True);
            AssertBounds(bounds, 99m, 24m, 101.5m, 27m);
        }

        [Test]
        public void DisbandedCrewHasNoActiveRegion()
        {
            var bastion = new Bastion("Test", 4, 3);
            var module = Install(bastion, new GridPosition(0, 0));
            var brigade = AddBrigade(bastion);
            var mapping = CreateMapping(bastion);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess, Is.True);
            brigade.ApplyCasualties(brigade.CurrentPersonnel);

            Assert.That(mapping.TryGetBrigadeBattleBounds(brigade.Id, out _), Is.False);
        }

        [Test]
        public void UnknownOrUndeployedCrewHasNoRegion()
        {
            var bastion = new Bastion("Test", 4, 3);
            var brigade = AddBrigade(bastion);
            var mapping = CreateMapping(bastion);

            Assert.That(mapping.TryGetBrigadeBattleBounds(brigade.Id, out _), Is.False);
            Assert.That(mapping.TryGetBrigadeBattleBounds(Guid.NewGuid(), out _), Is.False);
        }

        [Test]
        public void BoundsIncludeBoundaryAndRejectDegenerateRectangles()
        {
            var bounds = new BattleBounds(new BattlePosition(1m, 2m), new BattlePosition(3m, 4m));
            Assert.That(bounds.Contains(new BattlePosition(3m, 4m)), Is.True);
            Assert.That(bounds.Contains(new BattlePosition(3.1m, 4m)), Is.False);
            Assert.Throws<ArgumentException>(() => new BattleBounds(default, default));
        }

        private static BattleParticipant CreateParticipant(Bastion bastion, BattleFacing facing)
        {
            return BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(100m, 20m),
                new BattleGeometry(16m, 12m, facing));
        }

        private static BastionBattleGridMapping CreateMapping(Bastion bastion, BattleFacing facing = BattleFacing.Right)
        {
            return new BastionBattleGridMapping(CreateParticipant(bastion, facing), 2.5m, 3m, new BattlePosition(2m, 1m));
        }

        private static ModuleInstance Install(Bastion bastion, GridPosition position, bool large = false)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(
                large ? ModuleDefinitionIds.LargeMachineRoom : ModuleDefinitionIds.SmallMachineRoom);
            var placement = bastion.TryInstallModule(definition, position);
            Assert.That(placement.IsSuccess, Is.True);
            return placement.Module;
        }

        private static Brigade AddBrigade(Bastion bastion)
        {
            var brigade = new Brigade(1, BrigadeType.Assault, 6, 6);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            return brigade;
        }

        private static void AssertBounds(BattleBounds bounds, decimal minX, decimal minY, decimal maxX, decimal maxY)
        {
            Assert.That(bounds.Min, Is.EqualTo(new BattlePosition(minX, minY)));
            Assert.That(bounds.Max, Is.EqualTo(new BattlePosition(maxX, maxY)));
        }
    }
}
