using System;
using System.Collections.Generic;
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
            Assert.That(idle.SeverelyWoundedPersonnel, Is.EqualTo(3));
            Assert.That(workers.CurrentPersonnel, Is.EqualTo(3));
        }

        [Test]
        public void EmptyModuleDoesNotReserveShelterForNonexistentPersonnel()
        {
            var bastion = new Bastion("shelter-test", 8, 3);
            var module = Install(bastion, 4);
            var result = CrewShelterAssessment.Assess(bastion, module.Id);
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
        }

        [Test]
        public void MissingModuleIsNotAnEmptyCompartment()
        {
            var bastion = new Bastion("shelter-test", 8, 3);
            Assert.Throws<KeyNotFoundException>(() => CrewShelterAssessment.Assess(bastion, Guid.NewGuid()));
            Assert.Throws<ArgumentNullException>(() => CrewShelterAssessment.Assess(null, Guid.NewGuid()));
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

        private static Brigade Deploy(Bastion bastion, ModuleInstance module, int number)
        {
            var brigade = new Brigade(number, BrigadeType.Mechanic, 3, 3);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess, Is.True);
            return brigade;
        }
    }
}
