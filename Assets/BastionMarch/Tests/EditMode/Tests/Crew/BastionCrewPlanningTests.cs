using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Crew
{
    [TestFixture]
    public sealed class BastionCrewPlanningTests
    {
        private ModuleDefinitionCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog =
                InitialModuleDefinitions.CreateCatalog();
        }

        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(3, false)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        [TestCase(3, true)]
        public void CrewCapacityRejectsUnrepresentableTotals(int secondCapacity, bool accommodation)
        {
            var bastion = CreateBastion();
            IModuleFeatureDefinition Feature(int amount) => accommodation
                ? (IModuleFeatureDefinition)new CrewAccommodationFeatureDefinition(amount, amount, amount)
                : new VentilationFeatureDefinition(amount, 0, 0);
            var first = bastion.TryInstallModule(CreateBoundaryModule(new CrewRequirement(0, 0, 0),
                Feature(int.MaxValue - 2)), new GridPosition(0, 0));
            var second = bastion.TryInstallModule(CreateBoundaryModule(new CrewRequirement(0, 0, 0),
                Feature(secondCapacity)), new GridPosition(1, 0));
            Assert.That(first.IsSuccess && second.IsSuccess, Is.True);

            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (secondCapacity == 3)
                    Assert.Throws<OverflowException>(() => bastion.CalculateCrewCapacity());
                else
                {
                    var capacity = bastion.CalculateCrewCapacity();
                    int expected = int.MaxValue - 2 + secondCapacity;
                    Assert.That(capacity.TotalBerths, Is.EqualTo(accommodation ? expected : 0));
                    Assert.That(capacity.NominalAccommodationCapacity, Is.EqualTo(accommodation ? expected : 0));
                    Assert.That(capacity.EmergencyAccommodationCapacity, Is.EqualTo(accommodation ? expected : 0));
                    Assert.That(capacity.VentilationPersonnelCapacity, Is.EqualTo(accommodation ? 0 : expected));
                }
                Assert.That(bastion.ModuleCount, Is.EqualTo(2));
                Assert.That(bastion.TryGetModuleAt(new GridPosition(0, 0), out var retained), Is.True);
                Assert.That(retained, Is.SameAs(first.Module));
                Assert.That(bastion.TryGetModule(second.Module.Id, out retained), Is.True);
                Assert.That(retained, Is.SameAs(second.Module));
            }
        }

        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(3, false)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        [TestCase(3, true)]
        public void CrewRequirementsValidateTotalsAcrossWorkTypes(int secondCount, bool differentType)
        {
            var bastion = CreateBastion();
            CrewRequirement Requirement(WorkType type, int count) => new CrewRequirement(new[]
            {
                new ModuleWorkRequirement(type, count, count, count)
            });
            var first = bastion.TryInstallModule(CreateBoundaryModule(Requirement(WorkType.General, int.MaxValue - 2)),
                new GridPosition(0, 0));
            var second = bastion.TryInstallModule(CreateBoundaryModule(Requirement(
                differentType ? WorkType.Mechanical : WorkType.General, secondCount)), new GridPosition(1, 0));
            Assert.That(first.IsSuccess && second.IsSuccess, Is.True);

            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (secondCount == 3)
                    Assert.Throws<OverflowException>(() => bastion.CalculateCrewRequirements());
                else
                {
                    var requirements = bastion.CalculateCrewRequirements();
                    int expected = int.MaxValue - 2 + secondCount;
                    Assert.That(requirements.MinimumPersonnel, Is.EqualTo(expected));
                    Assert.That(requirements.OptimalPersonnel, Is.EqualTo(expected));
                    Assert.That(requirements.MaximumUsefulPersonnel, Is.EqualTo(expected));
                    Assert.That(requirements.Get(WorkType.General).MaximumUsefulPersonnel,
                        Is.EqualTo(differentType ? int.MaxValue - 2 : expected));
                    Assert.That(requirements.Get(WorkType.Mechanical).MaximumUsefulPersonnel,
                        Is.EqualTo(differentType ? secondCount : 0));
                }
                Assert.That(bastion.ModuleCount, Is.EqualTo(2));
                Assert.That(bastion.TryGetModuleAt(new GridPosition(0, 0), out var retained), Is.True);
                Assert.That(retained, Is.SameAs(first.Module));
                Assert.That(bastion.TryGetModule(second.Module.Id, out retained), Is.True);
                Assert.That(retained, Is.SameAs(second.Module));
            }
        }

        private ModuleDefinition CreateBoundaryModule(CrewRequirement requirement,
            params IModuleFeatureDefinition[] features)
        {
            var source = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            return new ModuleDefinition("test.crew.boundary", source.NameLocalizationKey, source.Category,
                source.Type, new GridSize(1, 1), 0, 0, 100, 60, 25, 0, 0, 0, requirement, features);
        }

        [Test]
        public void RequirementsAreAggregatedByWorkType()
        {
            var bastion = CreateBastion();

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.SmallMachineRoom),
                new GridPosition(0, 0));

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardRepairBay),
                new GridPosition(1, 0));

            BastionCrewRequirements requirements =
                bastion.CalculateCrewRequirements();

            WorkRequirementSummary mechanical =
                requirements.Get(WorkType.Mechanical);

            WorkRequirementSummary general =
                requirements.Get(WorkType.General);

            Assert.That(
                mechanical.MinimumPersonnel,
                Is.EqualTo(4));

            Assert.That(
                mechanical.OptimalPersonnel,
                Is.EqualTo(7));

            Assert.That(
                mechanical.MaximumUsefulPersonnel,
                Is.EqualTo(10));

            Assert.That(
                general.MinimumPersonnel,
                Is.EqualTo(1));

            Assert.That(
                general.OptimalPersonnel,
                Is.EqualTo(2));

            Assert.That(
                general.MaximumUsefulPersonnel,
                Is.EqualTo(3));

            Assert.That(
                requirements.MinimumPersonnel,
                Is.EqualTo(5));

            Assert.That(
                requirements.OptimalPersonnel,
                Is.EqualTo(9));

            Assert.That(
                requirements.MaximumUsefulPersonnel,
                Is.EqualTo(13));
        }

        [Test]
        public void CrewQuartersProvideBerthsAndAccommodation()
        {
            var bastion = CreateBastion();

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardCrewQuarters),
                new GridPosition(0, 0));

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardVentilation),
                new GridPosition(2, 0));

            BastionCrewCapacity capacity =
                bastion.CalculateCrewCapacity();

            Assert.That(capacity.TotalBerths, Is.EqualTo(8));

            Assert.That(
                capacity.NominalAccommodationCapacity,
                Is.EqualTo(12));

            Assert.That(
                capacity.EmergencyAccommodationCapacity,
                Is.EqualTo(18));

            Assert.That(
                capacity.VentilationPersonnelCapacity,
                Is.EqualTo(24));

            Assert.That(
                capacity.NominalSupportedPersonnel,
                Is.EqualTo(12));

            Assert.That(
                capacity.EmergencySupportedPersonnel,
                Is.EqualTo(18));
        }

        [Test]
        public void VentilationCanLimitMultipleCrewQuarters()
        {
            var bastion = CreateBastion();

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardCrewQuarters),
                new GridPosition(0, 0));

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardCrewQuarters),
                new GridPosition(2, 0));

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardVentilation),
                new GridPosition(4, 0));

            BastionCrewCapacity capacity =
                bastion.CalculateCrewCapacity();

            Assert.That(
                capacity.NominalAccommodationCapacity,
                Is.EqualTo(24));

            Assert.That(
                capacity.EmergencyAccommodationCapacity,
                Is.EqualTo(36));

            Assert.That(
                capacity.VentilationPersonnelCapacity,
                Is.EqualTo(24));

            Assert.That(
                capacity.NominalSupportedPersonnel,
                Is.EqualTo(24));

            Assert.That(
                capacity.EmergencySupportedPersonnel,
                Is.EqualTo(24));
        }

        [Test]
        public void AccommodationWithoutVentilationSupportsNoCrew()
        {
            var bastion = CreateBastion();

            bastion.TryInstallModule(
                _catalog.GetRequired(
                    ModuleDefinitionIds.StandardCrewQuarters),
                new GridPosition(0, 0));

            BastionCrewCapacity capacity =
                bastion.CalculateCrewCapacity();

            Assert.That(
                capacity.NominalAccommodationCapacity,
                Is.EqualTo(12));

            Assert.That(
                capacity.VentilationPersonnelCapacity,
                Is.Zero);

            Assert.That(
                capacity.NominalSupportedPersonnel,
                Is.Zero);
        }

        [Test]
        public void RosterSummaryCountsPeopleByBrigadeType()
        {
            var bastion = CreateBastion();

            bastion.TryAddBrigade(
                new Brigade(
                    number: 1,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 6,
                    maximumPersonnel: 6));

            bastion.TryAddBrigade(
                new Brigade(
                    number: 2,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 4,
                    maximumPersonnel: 6));

            bastion.TryAddBrigade(
                new Brigade(
                    number: 1,
                    type: BrigadeType.Recruit,
                    currentPersonnel: 8,
                    maximumPersonnel: 8));

            BastionCrewRosterSummary summary =
                bastion.CalculateCrewRosterSummary();

            Assert.That(
                summary.ActiveBrigadeCount,
                Is.EqualTo(3));

            Assert.That(
                summary.TotalPersonnel,
                Is.EqualTo(18));

            BrigadeTypePersonnelSummary mechanics =
                System.Linq.Enumerable.Single(
                    summary.ByType,
                    item =>
                        item.BrigadeType ==
                        BrigadeType.Mechanic);

            Assert.That(
                mechanics.BrigadeCount,
                Is.EqualTo(2));

            Assert.That(
                mechanics.Personnel,
                Is.EqualTo(10));
        }

        private static Bastion CreateBastion()
        {
            return new Bastion(
                name: "Экипажный образец",
                width: 12,
                deckCount: 3);
        }
    }
}