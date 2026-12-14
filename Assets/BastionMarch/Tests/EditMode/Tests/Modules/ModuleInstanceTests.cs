using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Modules
{
    [TestFixture]
    public sealed class ModuleInstanceTests
    {
        private ModuleDefinition _definition;
        private ModuleInstance _instance;

        [SetUp]
        public void SetUp()
        {
            _definition = InitialModuleDefinitions
                .CreateCatalog()
                .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            _instance = new ModuleInstance(
                _definition,
                new GridPosition(x: 0, deck: 0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BrigadeMembershipViewRejectsExternalMutation(bool working)
        {
            var view = working ? _instance.WorkingBrigadeIds : _instance.OccupyingBrigadeIds;
            var id = Guid.NewGuid();
            Assert.That(view is ISet<Guid>, Is.False);
            Assert.That(view, Is.SameAs(working ? _instance.WorkingBrigadeIds : _instance.OccupyingBrigadeIds));
            var collection = (ICollection<Guid>)view;
            Assert.That(collection.IsReadOnly, Is.True);
            Assert.Throws<NotSupportedException>(() => collection.Add(id));
            Assert.Throws<NotSupportedException>(() => collection.Remove(id));
            Assert.Throws<NotSupportedException>(() => collection.Clear());
            Assert.That(view, Is.Empty);
        }

        [Test]
        public void NewModuleStartsFullyOperational()
        {
            Assert.That(
                _instance.CurrentDurability,
                Is.EqualTo(_definition.MaxDurability));

            Assert.That(
                _instance.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Operational));

            Assert.That(
                _instance.ControlState,
                Is.EqualTo(ModuleControlState.Friendly));
        }

        [Test]
        public void DamageChangesTechnicalStateAtDefinitionThresholds()
        {
            _instance.ApplyDamage(40);

            Assert.That(_instance.CurrentDurability, Is.EqualTo(60));

            Assert.That(
                _instance.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Damaged));

            _instance.ApplyDamage(35);

            Assert.That(_instance.CurrentDurability, Is.EqualTo(25));

            Assert.That(
                _instance.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Critical));

            _instance.ApplyDamage(25);

            Assert.That(_instance.CurrentDurability, Is.Zero);

            Assert.That(
                _instance.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Destroyed));
        }

        [Test]
        public void DamageCannotReduceDurabilityBelowZero()
        {
            _instance.ApplyDamage(1_000);

            Assert.That(_instance.CurrentDurability, Is.Zero);

            Assert.That(
                _instance.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Destroyed));
        }

        [Test]
        public void RepairCannotExceedMaximumDurability()
        {
            _instance.ApplyDamage(70);
            _instance.RestoreDurability(1_000);

            Assert.That(
                _instance.CurrentDurability,
                Is.EqualTo(_definition.MaxDurability));

            Assert.That(
                _instance.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Operational));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RepairAtMaximumBoundaryDoesNotOverflow(bool excessive)
        {
            _instance.ApplyDamage(_definition.MaxDurability - 1);
            Assert.That(_instance.CurrentDurability, Is.EqualTo(1));

            _instance.RestoreDurability(excessive ? int.MaxValue : _definition.MaxDurability - 1);
            Assert.That(_instance.CurrentDurability, Is.EqualTo(_definition.MaxDurability));
            Assert.That(_instance.TechnicalState, Is.EqualTo(ModuleTechnicalState.Operational));

            _instance.ApplyDamage(_definition.MaxDurability - _definition.CriticalDurabilityThreshold);
            Assert.That(_instance.CurrentDurability, Is.EqualTo(_definition.CriticalDurabilityThreshold));
            Assert.That(_instance.TechnicalState, Is.EqualTo(ModuleTechnicalState.Critical));
        }

        [Test]
        public void ZeroAndNegativeRepairPreserveDurabilityAndState()
        {
            _instance.ApplyDamage(_definition.MaxDurability);
            _instance.RestoreDurability(0);
            Assert.That(_instance.CurrentDurability, Is.Zero);
            Assert.That(_instance.TechnicalState, Is.EqualTo(ModuleTechnicalState.Destroyed));
            Assert.Throws<ArgumentOutOfRangeException>(() => _instance.RestoreDurability(-1));
            Assert.That(_instance.CurrentDurability, Is.Zero);
            Assert.That(_instance.TechnicalState, Is.EqualTo(ModuleTechnicalState.Destroyed));

            _instance.RestoreDurability(_definition.CriticalDurabilityThreshold);
            Assert.That(_instance.CurrentDurability, Is.EqualTo(_definition.CriticalDurabilityThreshold));
            Assert.That(_instance.TechnicalState, Is.EqualTo(ModuleTechnicalState.Critical));
            _instance.RestoreDurability(0);
            Assert.That(_instance.CurrentDurability, Is.EqualTo(_definition.CriticalDurabilityThreshold));
            Assert.That(_instance.TechnicalState, Is.EqualTo(ModuleTechnicalState.Critical));
        }

        [Test]
        public void ControlStateIsIndependentFromTechnicalState()
        {
            _instance.SetControlState(ModuleControlState.Occupied);
            _instance.ApplyDamage(1_000);

            Assert.That(
                _instance.ControlState,
                Is.EqualTo(ModuleControlState.Occupied));

            Assert.That(
                _instance.TechnicalState,
                Is.EqualTo(ModuleTechnicalState.Destroyed));
        }

        [Test]
        public void NewModuleUsesProvidedPosition()
        {
            Assert.That(_instance.Position.X, Is.Zero);
            Assert.That(_instance.Position.Deck, Is.Zero);
        }
    }
}