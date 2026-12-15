using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionTests
    {
        private ModuleDefinitionCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog =
                InitialModuleDefinitions.CreateCatalog();
        }

        [Test]
        public void EmptyDesignQueriesReturnZeroTotals()
        {
            var bastion = new Bastion("Empty design", 2, 1);
            var stats = bastion.CalculateDesignStatistics();
            Assert.That((stats.ModuleCount, stats.OccupiedCellCount), Is.EqualTo((0, 0)));
            Assert.That((stats.TotalMassKg, stats.TotalCost, stats.TotalMaxDurability), Is.EqualTo((0L, 0L, 0L)));
            Assert.That((stats.TotalIdlePowerConsumption, stats.TotalActivePowerConsumption, stats.TotalHeatGeneration),
                Is.EqualTo((0L, 0L, 0L)));
            Assert.That((stats.MinimumPersonnel, stats.OptimalPersonnel, stats.MaximumUsefulPersonnel), Is.EqualTo((0, 0, 0)));
            Assert.That(stats.TotalHorsePower, Is.Zero);
            var capacity = bastion.CalculateCrewCapacity();
            Assert.That((capacity.TotalBerths, capacity.NominalAccommodationCapacity, capacity.EmergencyAccommodationCapacity,
                capacity.VentilationPersonnelCapacity, capacity.NominalSupportedPersonnel, capacity.EmergencySupportedPersonnel),
                Is.EqualTo((0, 0, 0, 0, 0, 0)));
            var requirements = bastion.CalculateCrewRequirements();
            Assert.That(requirements.ByWorkType, Is.Empty);
            Assert.That((requirements.MinimumPersonnel, requirements.OptimalPersonnel, requirements.MaximumUsefulPersonnel),
                Is.EqualTo((0, 0, 0)));
        }

        [Test]
        public void DesignQueriesCountEveryInstalledDefinitionAndFeatureDespiteOperationalChanges()
        {
            var bastion = new Bastion("Repeated design", 2, 1);
            var source = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.design.multi", source.NameLocalizationKey,
                source.Category, source.Type, new GridSize(1, 1), 11, 13, 100, 60, 25, 2, 5, 7,
                new CrewRequirement(new[]
                {
                    new ModuleWorkRequirement(WorkType.General, 1, 2, 3),
                    new ModuleWorkRequirement(WorkType.Mechanical, 2, 3, 4)
                }), new IModuleFeatureDefinition[]
                {
                    new PropulsionFeatureDefinition(17, 0, 0),
                    new PropulsionFeatureDefinition(19, 0, 0),
                    new PowerGenerationFeatureDefinition(23, 0),
                    new PowerGenerationFeatureDefinition(29, 0),
                    new CrewAccommodationFeatureDefinition(3, 4, 5),
                    new CrewAccommodationFeatureDefinition(2, 3, 4),
                    new VentilationFeatureDefinition(6, 0, 0),
                    new VentilationFeatureDefinition(2, 0, 0)
                });
            var first = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var second = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(first.IsSuccess && second.IsSuccess, Is.True);

            void AssertDesign()
            {
                var stats = bastion.CalculateDesignStatistics();
                Assert.That((stats.ModuleCount, stats.OccupiedCellCount), Is.EqualTo((2, 2)));
                Assert.That((stats.TotalMassKg, stats.TotalCost, stats.TotalMaxDurability), Is.EqualTo((22L, 26L, 200L)));
                Assert.That((stats.TotalIdlePowerConsumption, stats.TotalActivePowerConsumption, stats.TotalHeatGeneration),
                    Is.EqualTo((4L, 10L, 14L)));
                Assert.That((stats.MinimumPersonnel, stats.OptimalPersonnel, stats.MaximumUsefulPersonnel), Is.EqualTo((6, 10, 14)));
                Assert.That(stats.TotalHorsePower, Is.EqualTo(72L));
                var power = bastion.CalculateDesignPowerBalance();
                Assert.That((power.TotalPowerGeneration, power.TotalIdlePowerDemand, power.TotalActivePowerDemand),
                    Is.EqualTo((104L, 4L, 10L)));
                Assert.That((power.IdlePowerReserve, power.ActivePowerReserve), Is.EqualTo((100L, 94L)));
                Assert.That(power.CanSustainIdleLoad && power.CanSustainFullLoad, Is.True);
                var capacity = bastion.CalculateCrewCapacity();
                Assert.That((capacity.TotalBerths, capacity.NominalAccommodationCapacity, capacity.EmergencyAccommodationCapacity,
                    capacity.VentilationPersonnelCapacity, capacity.NominalSupportedPersonnel, capacity.EmergencySupportedPersonnel),
                    Is.EqualTo((10, 14, 18, 16, 14, 16)));
                var requirements = bastion.CalculateCrewRequirements();
                Assert.That(requirements.ByWorkType.Count, Is.EqualTo(2));
                Assert.That((requirements.MinimumPersonnel, requirements.OptimalPersonnel, requirements.MaximumUsefulPersonnel),
                    Is.EqualTo((6, 10, 14)));
                var general = requirements.Get(WorkType.General);
                var mechanical = requirements.Get(WorkType.Mechanical);
                Assert.That((general.MinimumPersonnel, general.OptimalPersonnel, general.MaximumUsefulPersonnel), Is.EqualTo((2, 4, 6)));
                Assert.That((mechanical.MinimumPersonnel, mechanical.OptimalPersonnel, mechanical.MaximumUsefulPersonnel), Is.EqualTo((4, 6, 8)));
            }

            AssertDesign();
            first.Module.SetPowerMode(ModulePowerMode.Offline);
            second.Module.ApplyDamage(second.Module.CurrentDurability);
            var firstMode = first.Module.EffectivePowerMode;
            var secondMode = second.Module.EffectivePowerMode;
            AssertDesign();
            Assert.That(first.Module.RequestedPowerMode, Is.EqualTo(ModulePowerMode.Offline));
            Assert.That(first.Module.EffectivePowerMode, Is.EqualTo(firstMode));
            Assert.That(second.Module.EffectivePowerMode, Is.EqualTo(secondMode));
            Assert.That(second.Module.CurrentDurability, Is.Zero);
        }

        [TestCase(1073741823, false)]
        [TestCase(1073741824, true)]
        public void DesignStatisticsValidateRepeatedDefinitionCrewTotals(int personnel, bool overflow)
        {
            var bastion = new Bastion("Design totals", 2, 1);
            var source = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.design.boundary", source.NameLocalizationKey,
                source.Category, source.Type, new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0,
                new CrewRequirement(personnel, personnel, personnel), null);
            var first = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var second = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(first.IsSuccess && second.IsSuccess, Is.True);

            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (overflow)
                    Assert.Throws<OverflowException>(() => bastion.CalculateDesignStatistics());
                else
                {
                    var statistics = bastion.CalculateDesignStatistics();
                    Assert.That(statistics.OccupiedCellCount, Is.EqualTo(2));
                    Assert.That(statistics.MinimumPersonnel, Is.EqualTo(personnel * 2));
                    Assert.That(statistics.OptimalPersonnel, Is.EqualTo(personnel * 2));
                    Assert.That(statistics.MaximumUsefulPersonnel, Is.EqualTo(personnel * 2));
                }
                Assert.That(bastion.ModuleCount, Is.EqualTo(2));
                Assert.That(bastion.TryGetModuleAt(new GridPosition(0, 0), out var retained), Is.True);
                Assert.That(retained, Is.SameAs(first.Module));
                Assert.That(bastion.TryGetModule(second.Module.Id, out retained), Is.True);
                Assert.That(retained, Is.SameAs(second.Module));
            }
        }

        [Test]
        public void ConstructorCreatesBastionWithProvidedIdentity()
        {
            Guid id = Guid.NewGuid();

            var bastion = new Bastion(
                id,
                name: "Испытательный бастион",
                width: 8,
                deckCount: 4);

            Assert.That(bastion.Id, Is.EqualTo(id));

            Assert.That(
                bastion.Name,
                Is.EqualTo("Испытательный бастион"));

            Assert.That(bastion.Width, Is.EqualTo(8));
            Assert.That(bastion.DeckCount, Is.EqualTo(4));
            Assert.That(bastion.ModuleCount, Is.Zero);
        }

        [Test]
        public void ConstructorRejectsEmptyIdentity()
        {
            Assert.Throws<ArgumentException>(
                () => new Bastion(
                    Guid.Empty,
                    name: "Некорректный бастион",
                    width: 8,
                    deckCount: 4));
        }

        [Test]
        public void ConstructorRejectsEmptyName()
        {
            Assert.Throws<ArgumentException>(
                () => new Bastion(
                    name: " ",
                    width: 8,
                    deckCount: 4));
        }

        [Test]
        public void InstallsAndRemovesModuleThroughAggregate()
        {
            var bastion = new Bastion(
                name: "Испытательный бастион",
                width: 8,
                deckCount: 4);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds.SmallMachineRoom);

            ModulePlacementResult placement =
                bastion.TryInstallModule(
                    definition,
                    new GridPosition(0, 0));

            Assert.That(placement.IsSuccess, Is.True);
            Assert.That(bastion.ModuleCount, Is.EqualTo(1));

            bool removed =
                bastion.TryRemoveModule(
                    placement.Module.Id,
                    out ModuleInstance removedModule);

            Assert.That(removed, Is.True);
            Assert.That(removedModule, Is.SameAs(placement.Module));
            Assert.That(bastion.ModuleCount, Is.Zero);
        }

        [Test]
        public void CalculatesCombinedDesignStatistics()
        {
            var bastion = new Bastion(
                name: "Расчётный образец",
                width: 8,
                deckCount: 4);

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.SmallMachineRoom),
                new GridPosition(0, 0));

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.LargeMachineRoom),
                new GridPosition(1, 0));

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardRepairBay),
                new GridPosition(3, 0));

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardAmmoStorage),
                new GridPosition(5, 0));

            BastionDesignStatistics statistics =
                bastion.CalculateDesignStatistics();

            Assert.That(statistics.ModuleCount, Is.EqualTo(4));
            Assert.That(statistics.OccupiedCellCount, Is.EqualTo(9));

            Assert.That(
                statistics.TotalMassKg,
                Is.EqualTo(124_000));

            Assert.That(
                statistics.TotalCost,
                Is.EqualTo(8_200));

            Assert.That(
                statistics.TotalMaxDurability,
                Is.EqualTo(650));

            Assert.That(
                statistics.TotalIdlePowerConsumption,
                Is.EqualTo(7));

            Assert.That(
                statistics.TotalActivePowerConsumption,
                Is.EqualTo(27));

            Assert.That(
                statistics.TotalHeatGeneration,
                Is.EqualTo(60));

            Assert.That(
                statistics.MinimumPersonnel,
                Is.EqualTo(10));

            Assert.That(
                statistics.OptimalPersonnel,
                Is.EqualTo(20));

            Assert.That(
                statistics.MaximumUsefulPersonnel,
                Is.EqualTo(31));

            Assert.That(
                statistics.TotalHorsePower,
                Is.EqualTo(6_600));
        }

        [Test]
        public void DesignStatisticsDoNotDependOnCurrentDamage()
        {
            var bastion = new Bastion(
                name: "Повреждённый образец",
                width: 4,
                deckCount: 2);

            ModulePlacementResult placement =
                bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds.SmallMachineRoom),
                    new GridPosition(0, 0));

            placement.Module.ApplyDamage(1_000);

            BastionDesignStatistics statistics =
                bastion.CalculateDesignStatistics();

            Assert.That(
                placement.Module.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Destroyed));

            Assert.That(
                statistics.TotalMassKg,
                Is.EqualTo(18_000));

            Assert.That(
                statistics.TotalHorsePower,
                Is.EqualTo(1_200));
        }
    }
}