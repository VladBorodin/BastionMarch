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
