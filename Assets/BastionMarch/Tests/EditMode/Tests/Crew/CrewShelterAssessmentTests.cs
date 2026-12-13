using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Crew
{
    [TestFixture]
    public sealed class CrewShelterAssessmentTests
    {
        [TestCase(0)]
        [TestCase(-1)]
        public void ShelterRequiresPositiveCapacity(int capacity)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CrewShelterFeatureDefinition(capacity));
        }

        [Test]
        public void DuplicateShelterProfilesAreRejected()
        {
            Assert.Throws<ArgumentException>(() => Definition(new CrewShelterFeatureDefinition(2),
                new CrewShelterFeatureDefinition(3)));
        }

        [TestCase(0, 0, 6)]
        [TestCase(4, 4, 2)]
        [TestCase(8, 6, 0)]
        public void ShelterCapacityIsSharedByAllLivingOccupants(int capacity, int sheltered, int excess)
        {
            var bastion = new Bastion("shelter-test", 8, 3);
            var module = Install(bastion, capacity);
            var workers = Deploy(bastion, module, 1);
            var idle = Deploy(bastion, module, 2);
            bastion.TryStartBrigadeWork(workers.Id);
            idle.ApplyWounds(0, 3);
            var result = CrewShelterAssessment.Assess(bastion, module.Id);
            Assert.That(result.ModuleId, Is.EqualTo(module.Id));
            Assert.That(result.OccupyingPersonnel, Is.EqualTo(6));
            Assert.That(result.DefinedShelterCapacity, Is.EqualTo(capacity));
            Assert.That(result.AvailableShelterCapacity, Is.EqualTo(capacity));
            Assert.That(result.PotentiallyShelteredPersonnel, Is.EqualTo(sheltered));
            Assert.That(result.PersonnelBeyondShelterCapacity, Is.EqualTo(excess));
            Assert.That(result.BrigadeShares.Count, Is.EqualTo(2));
            Assert.That(result.BrigadeShares.Sum(item => item.OccupyingPersonnel), Is.EqualTo(6));
            Assert.That(result.BrigadeShares.Sum(item => item.PotentiallyShelteredPersonnel), Is.EqualTo(sheltered));
            Assert.That(result.BrigadeShares.Sum(item => item.PersonnelBeyondShelterCapacity), Is.EqualTo(excess));
            Assert.That(result.BrigadeShares.Single(item => item.BrigadeId == idle.Id).OccupyingPersonnel, Is.EqualTo(3));
            Assert.That(idle.SeverelyWoundedPersonnel, Is.EqualTo(3));
            Assert.That(workers.CurrentPersonnel, Is.EqualTo(3));
        }

        [Test]
        public void EmptyModuleDoesNotReserveShelterForNonexistentPersonnel()
        {
            var bastion = new Bastion("shelter-test", 8, 3);
            var module = Install(bastion, 4);
            var result = CrewShelterAssessment.Assess(bastion, module.Id);
            Assert.That(result.BrigadeShares, Is.Empty);
            Assert.That(result.AvailableShelterCapacity, Is.EqualTo(4));
            Assert.That(result.PotentiallyShelteredPersonnel, Is.Zero);
            Assert.That(result.PersonnelBeyondShelterCapacity, Is.Zero);
        }

        [Test]
        public void DestructionRemovesCreditedCapacityWithoutChangingEarlierSnapshot()
        {
            var bastion = new Bastion("shelter-test", 8, 3);
            var module = Install(bastion, 4);
            Deploy(bastion, module, 1);
            var before = CrewShelterAssessment.Assess(bastion, module.Id);
            module.ApplyDamage(module.CurrentDurability);
            var after = CrewShelterAssessment.Assess(bastion, module.Id);
            Assert.That(before.PotentiallyShelteredPersonnel, Is.EqualTo(3));
            Assert.That(after.DefinedShelterCapacity, Is.EqualTo(4));
            Assert.That(after.AvailableShelterCapacity, Is.Zero);
            Assert.That(after.PotentiallyShelteredPersonnel, Is.Zero);
            Assert.That(after.OccupyingPersonnel, Is.EqualTo(3));
            Assert.That(after.PersonnelBeyondShelterCapacity, Is.EqualTo(3));
            Assert.That(before.BrigadeShares.Single().PotentiallyShelteredPersonnel, Is.EqualTo(3));
            Assert.That(after.BrigadeShares.Single().PotentiallyShelteredPersonnel, Is.Zero);
        }

        [Test]
        public void MissingModuleIsNotAnEmptyCompartment()
        {
            var bastion = new Bastion("shelter-test", 8, 3);
            Assert.Throws<KeyNotFoundException>(() => CrewShelterAssessment.Assess(bastion, Guid.NewGuid()));
            Assert.Throws<ArgumentNullException>(() => CrewShelterAssessment.Assess(null, Guid.NewGuid()));
        }

        [TestCase(0, 0, 0, 0)]
        [TestCase(5, 1, 2, 2)]
        [TestCase(6, 2, 2, 2)]
        [TestCase(12, 3, 4, 5)]
        [TestCase(int.MaxValue, 3, 4, 5)]
        public void ShelterSharesPreserveTotalAndRespectLargestRemainders(int capacity,
            int firstShare, int secondShare, int thirdShare)
        {
            var bastion = new Bastion("shelter-shares", 8, 3);
            var module = Install(bastion, capacity);
            var first = Deploy(bastion, module, 1, 3, new Guid("00000000-0000-0000-0000-000000000001"));
            var second = Deploy(bastion, module, 2, 4, new Guid("00000000-0000-0000-0000-000000000002"));
            var third = Deploy(bastion, module, 3, 5, new Guid("00000000-0000-0000-0000-000000000003"));
            var result = CrewShelterAssessment.Assess(bastion, module.Id);
            Assert.That(result.BrigadeShares.Select(item => item.BrigadeId),
                Is.EqualTo(new[] { first.Id, second.Id, third.Id }));
            Assert.That(result.BrigadeShares.Select(item => item.PotentiallyShelteredPersonnel),
                Is.EqualTo(new[] { firstShare, secondShare, thirdShare }));
            Assert.That(result.BrigadeShares.Sum(item => item.PotentiallyShelteredPersonnel),
                Is.EqualTo(result.PotentiallyShelteredPersonnel));
            Assert.That(result.BrigadeShares.Sum(item => item.PersonnelBeyondShelterCapacity),
                Is.EqualTo(result.PersonnelBeyondShelterCapacity));
            Assert.That(result.BrigadeShares.All(item => item.PotentiallyShelteredPersonnel >= 0 &&
                item.PersonnelBeyondShelterCapacity >= 0), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EqualRemainderTieIsIndependentOfDeploymentOrder(bool reverse)
        {
            var bastion = new Bastion("shelter-tie", 8, 3);
            var module = Install(bastion, 1);
            var low = new Guid("00000000-0000-0000-0000-000000000001");
            var high = new Guid("00000000-0000-0000-0000-000000000002");
            Deploy(bastion, module, 1, 3, reverse ? high : low);
            Deploy(bastion, module, 2, 3, reverse ? low : high);
            var result = CrewShelterAssessment.Assess(bastion, module.Id);
            Assert.That(result.BrigadeShares.Select(item => item.BrigadeId), Is.EqualTo(new[] { low, high }));
            Assert.That(result.BrigadeShares.Select(item => item.PotentiallyShelteredPersonnel), Is.EqualTo(new[] { 1, 0 }));
        }

        [Test]
        public void SharesAreImmutableAndExcludeAbsentOrDisbandedBrigades()
        {
            var bastion = new Bastion("shelter-snapshot", 8, 3);
            var module = Install(bastion, 3);
            var first = Deploy(bastion, module, 1);
            var second = Deploy(bastion, module, 2);
            Assert.That(bastion.TryAddBrigade(new Brigade(3, BrigadeType.Mechanic, 3, 3)), Is.True);
            var before = CrewShelterAssessment.Assess(bastion, module.Id);
            first.ApplyCasualties(3);
            second.ApplyWounds(0, 3);
            var after = CrewShelterAssessment.Assess(bastion, module.Id);
            Assert.That(before.BrigadeShares.Count, Is.EqualTo(2));
            Assert.That(before.BrigadeShares.Sum(item => item.OccupyingPersonnel), Is.EqualTo(6));
            Assert.That(after.BrigadeShares.Single().BrigadeId, Is.EqualTo(second.Id));
            Assert.That(after.BrigadeShares.Single().PotentiallyShelteredPersonnel, Is.EqualTo(3));
            Assert.Throws<NotSupportedException>(() => ((IList<CrewShelterBrigadeShare>)before.BrigadeShares).Clear());
            Assert.That(second.SeverelyWoundedPersonnel, Is.EqualTo(3));
        }

        [TestCase(-1, 0, 0)]
        [TestCase(0, -1, 0)]
        [TestCase(0, 0, -1)]
        public void CasualtyCountsRejectNegativeCategories(int light, int severe, int fatal)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CrewCasualtyCounts(light, severe, fatal));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CasualtyAllocationConservesBothPoolsAndIsIndependentOfDeploymentOrder(bool reverse)
        {
            var bastion = new Bastion("casualty-allocation", 8, 3);
            var module = Install(bastion, 5);
            var ids = new[] { new Guid("00000000-0000-0000-0000-000000000001"),
                new Guid("00000000-0000-0000-0000-000000000002"),
                new Guid("00000000-0000-0000-0000-000000000003") };
            var brigades = new Brigade[3];
            foreach (int i in reverse ? new[] { 2, 1, 0 } : new[] { 0, 1, 2 })
                brigades[i] = Deploy(bastion, module, i + 1, i + 3, ids[i]);
            brigades[1].ApplyWounds(1, 1);
            var shelter = CrewShelterAssessment.Assess(bastion, module.Id);
            var sheltered = new CrewCasualtyCounts(2, 1, 0);
            var exposed = new CrewCasualtyCounts(2, 1, 2);
            var result = CrewCasualtyAllocation.Assess(shelter, sheltered, exposed);

            Assert.That(result.Shelter, Is.SameAs(shelter));
            Assert.That(result.ShelteredBudget, Is.SameAs(sheltered));
            Assert.That(result.ExposedBudget, Is.SameAs(exposed));
            Assert.That(result.BrigadeShares.Select(item => item.BrigadeId), Is.EqualTo(ids));
            Assert.That(result.BrigadeShares.Select(item => item.Sheltered.Light), Is.EqualTo(new[] { 1, 0, 1 }));
            Assert.That(result.BrigadeShares.Select(item => item.Sheltered.Severe), Is.EqualTo(new[] { 0, 1, 0 }));
            Assert.That(result.BrigadeShares.Select(item => item.Sheltered.Fatal), Is.EqualTo(new[] { 0, 0, 0 }));
            Assert.That(result.BrigadeShares.Select(item => item.Exposed.Light), Is.EqualTo(new[] { 1, 0, 1 }));
            Assert.That(result.BrigadeShares.Select(item => item.Exposed.Severe), Is.EqualTo(new[] { 0, 1, 0 }));
            Assert.That(result.BrigadeShares.Select(item => item.Exposed.Fatal), Is.EqualTo(new[] { 1, 0, 1 }));
            Assert.That(result.BrigadeShares.Sum(item => item.Total), Is.EqualTo(sheltered.Total + exposed.Total));
            Assert.That(result.BrigadeShares.All(item => item.Sheltered.Total <= item.Source.PotentiallyShelteredPersonnel &&
                item.Exposed.Total <= item.Source.PersonnelBeyondShelterCapacity), Is.True);
            Assert.That(brigades.Select(item => item.CurrentPersonnel), Is.EqualTo(new[] { 3, 4, 5 }));
            Assert.That(brigades[1].LightlyWoundedPersonnel, Is.EqualTo(1));
            Assert.That(brigades[1].SeverelyWoundedPersonnel, Is.EqualTo(1));
            Assert.Throws<NotSupportedException>(() => ((IList<CrewBrigadeCasualtyShare>)result.BrigadeShares).Clear());
            brigades[0].ApplyCasualties(3);
            Assert.That(result.BrigadeShares[0].Source.OccupyingPersonnel, Is.EqualTo(3));
        }

        [TestCase(0)]
        [TestCase(3)]
        [TestCase(6)]
        public void FullPoolAllocationNeverCountsAnOccupantTwice(int capacity)
        {
            var bastion = new Bastion("casualty-full", 8, 3);
            var module = Install(bastion, capacity);
            Deploy(bastion, module, 1);
            Deploy(bastion, module, 2);
            var shelter = CrewShelterAssessment.Assess(bastion, module.Id);
            int exposed = 6 - capacity;
            var result = CrewCasualtyAllocation.Assess(shelter,
                new CrewCasualtyCounts(capacity / 3, capacity / 3, capacity / 3),
                new CrewCasualtyCounts(exposed / 3, exposed / 3, exposed / 3));
            Assert.That(result.BrigadeShares.All(item => item.Total == item.Source.OccupyingPersonnel), Is.True);
            Assert.That(result.BrigadeShares.Sum(item => item.Sheltered.Total), Is.EqualTo(capacity));
            Assert.That(result.BrigadeShares.Sum(item => item.Exposed.Total), Is.EqualTo(exposed));
        }

        [Test]
        public void AllocationRejectsImpossiblePoolsIncludingOverflowSizedCounts()
        {
            var bastion = new Bastion("casualty-invalid", 8, 3);
            var module = Install(bastion, 1);
            var brigade = Deploy(bastion, module, 1);
            var shelter = CrewShelterAssessment.Assess(bastion, module.Id);
            var zero = new CrewCasualtyCounts(0, 0, 0);
            Assert.Throws<ArgumentException>(() => CrewCasualtyAllocation.Assess(shelter,
                new CrewCasualtyCounts(1, 1, 0), zero));
            Assert.Throws<ArgumentException>(() => CrewCasualtyAllocation.Assess(shelter, zero,
                new CrewCasualtyCounts(int.MaxValue, int.MaxValue, int.MaxValue)));
            Assert.Throws<ArgumentNullException>(() => CrewCasualtyAllocation.Assess(null, zero, zero));
            Assert.Throws<ArgumentNullException>(() => CrewCasualtyAllocation.Assess(shelter, null, zero));
            Assert.Throws<ArgumentNullException>(() => CrewCasualtyAllocation.Assess(shelter, zero, null));
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(3));
        }

        [Test]
        public void ZeroOutcomeBudgetWorksForEmptyAndOccupiedCompartment()
        {
            var bastion = new Bastion("casualty-zero", 8, 3);
            var module = Install(bastion, 2);
            var zero = new CrewCasualtyCounts(0, 0, 0);
            var empty = CrewCasualtyAllocation.Assess(CrewShelterAssessment.Assess(bastion, module.Id), zero, zero);
            Assert.That(empty.BrigadeShares, Is.Empty);
            var brigade = Deploy(bastion, module, 1);
            var occupied = CrewCasualtyAllocation.Assess(CrewShelterAssessment.Assess(bastion, module.Id), zero, zero);
            Assert.That(occupied.BrigadeShares.Single().Total, Is.Zero);
            Assert.That(brigade.CurrentPersonnel, Is.EqualTo(3));
        }

        private static ModuleDefinition Definition(params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.StandardRepairBay);
            return new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.MassKg, source.Cost, source.MaxDurability, source.DamagedDurabilityThreshold,
                source.CriticalDurabilityThreshold, source.IdlePowerConsumption, source.ActivePowerConsumption,
                source.HeatGeneration, source.CrewRequirement, features);
        }

        private static ModuleInstance Install(Bastion bastion, int capacity)
        {
            var definition = capacity == 0 ? Definition() : Definition(new CrewShelterFeatureDefinition(capacity));
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            return placement.Module;
        }

        private static Brigade Deploy(Bastion bastion, ModuleInstance module, int number,
            int personnel = 3, Guid? id = null)
        {
            var brigade = new Brigade(id ?? Guid.NewGuid(), number, BrigadeType.Mechanic,
                personnel, Math.Max(3, personnel));
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess, Is.True);
            return brigade;
        }
    }
}
