using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionShieldInstallationLimitTests
    {
        private static ModuleDefinition Shield(int width, int height, bool global = true)
        {
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            return new ModuleDefinition("test.shield.limit", "test.shield.limit.name", sample.Category, sample.Type,
                new GridSize(width, height), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[] {
                    new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100, 10, 1, 3, 1),
                        global, new GridPosition(0, 0), 2, 10) });
        }

        [TestCase(1, 1, 3, 4)]
        [TestCase(2, 1, 4, 3)]
        [TestCase(2, 2, 6, 2)]
        public void UniformShieldConfigurationsHaveExpectedLimit(int width, int height, int cost, int maximum)
        {
            var grid = new BastionGrid(12, 6);
            var definition = Shield(width, height);
            Assert.That(definition.ShieldInstallationCost, Is.EqualTo(cost));
            for (int i = 0; i < maximum; i++)
                Assert.That(grid.TryPlaceModule(definition, new GridPosition(i * 2, 2)).IsSuccess, Is.True);
            Assert.That(grid.ShieldInstallationUsed, Is.EqualTo(12));
            Assert.That(grid.ShieldInstallationRemaining, Is.Zero);
            var rejected = grid.TryPlaceModule(definition, new GridPosition(maximum * 2, 2));
            Assert.That(rejected.FailureReason, Is.EqualTo(ModulePlacementFailureReason.ShieldInstallationLimitExceeded));
            Assert.That(grid.ModuleCount, Is.EqualTo(maximum));
            Assert.That(grid.TryGetModuleAt(new GridPosition(maximum * 2, 2), out _), Is.False);
        }

        [Test]
        public void MixedConfigurationCountsPhysicalModulesAndRemovalReleasesLimit()
        {
            var bastion = new Bastion("Shield budget", 12, 6);
            var large = bastion.TryInstallModule(Shield(2, 2), new GridPosition(0, 0));
            var smallA = bastion.TryInstallModule(Shield(1, 1, false), new GridPosition(2, 4));
            var smallB = bastion.TryInstallModule(Shield(1, 1, false), new GridPosition(3, 4));
            Assert.That(large.IsSuccess && smallA.IsSuccess && smallB.IsSuccess, Is.True);
            Assert.That(bastion.ShieldInstallationUsed, Is.EqualTo(12));
            Assert.That(bastion.ShieldInstallationLimit, Is.EqualTo(12));
            smallA.Module.SetPowerMode(ModulePowerMode.Offline);
            smallB.Module.ApplyDamage(smallB.Module.CurrentDurability);
            Assert.That(bastion.ShieldInstallationRemaining, Is.Zero);
            Assert.That(bastion.TryInstallModule(Shield(1, 1, false), new GridPosition(4, 4)).FailureReason,
                Is.EqualTo(ModulePlacementFailureReason.ShieldInstallationLimitExceeded));
            Assert.That(bastion.TryRemoveModule(smallA.Module.Id, out _), Is.True);
            Assert.That(bastion.ShieldInstallationRemaining, Is.EqualTo(3));
            Assert.That(bastion.TryInstallModule(Shield(1, 1, false), new GridPosition(4, 4)).IsSuccess, Is.True);
            Assert.That(bastion.ShieldInstallationUsed, Is.EqualTo(12));
        }

        [Test]
        public void MediumAndLargeLeaveTwoUnitsButCannotFitAnotherShield()
        {
            var grid = new BastionGrid(12, 6);
            Assert.That(grid.TryPlaceModule(Shield(2, 2), new GridPosition(0, 0)).IsSuccess, Is.True);
            Assert.That(grid.TryPlaceModule(Shield(1, 2), new GridPosition(2, 0)).IsSuccess, Is.True);
            Assert.That(grid.ShieldInstallationRemaining, Is.EqualTo(2));
            Assert.That(grid.TryPlaceModule(Shield(1, 1), new GridPosition(4, 0)).FailureReason,
                Is.EqualTo(ModulePlacementFailureReason.ShieldInstallationLimitExceeded));
            var ordinary = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            Assert.That(ordinary.ShieldInstallationCost, Is.Zero);
            Assert.That(grid.TryPlaceModule(ordinary, new GridPosition(6, 0)).IsSuccess, Is.True);
            Assert.That(grid.ShieldInstallationUsed, Is.EqualTo(10));
        }

        [Test]
        public void UnsupportedShieldFootprintIsRejectedAtDefinition()
        {
            Assert.Throws<ArgumentException>(() => Shield(3, 1));
        }
    }
}
