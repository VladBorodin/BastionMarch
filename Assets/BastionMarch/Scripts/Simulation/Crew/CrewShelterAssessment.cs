using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Crew
{
    /// <summary>Read-only aggregate capacity snapshot for all living personnel
    /// present in a module, independent of work assignment. The potentially
    /// sheltered count is an upper bound, not an assignment or damage result.</summary>
    public sealed class CrewShelterAssessment
    {
        public Guid ModuleId { get; }
        public int OccupyingPersonnel { get; }
        public int DefinedShelterCapacity { get; }
        public int AvailableShelterCapacity { get; }
        public int PotentiallyShelteredPersonnel => Math.Min(OccupyingPersonnel, AvailableShelterCapacity);
        public int PersonnelBeyondShelterCapacity => OccupyingPersonnel - PotentiallyShelteredPersonnel;

        private CrewShelterAssessment(Guid moduleId, int occupyingPersonnel,
            int definedCapacity, int availableCapacity)
        {
            ModuleId = moduleId;
            OccupyingPersonnel = occupyingPersonnel;
            DefinedShelterCapacity = definedCapacity;
            AvailableShelterCapacity = availableCapacity;
        }

        public static CrewShelterAssessment Assess(Bastion bastion, Guid moduleId)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (!bastion.TryGetModule(moduleId, out var module))
                throw new KeyNotFoundException($"Module '{moduleId}' was not found.");

            int occupants = bastion.CalculateModuleStaffing(moduleId).TotalOccupyingPersonnel;
            int defined = module.Definition.TryGetFeature<CrewShelterFeatureDefinition>(out var shelter)
                ? shelter.PersonnelCapacity : 0;
            // Provisional game rule: a destroyed module offers no credited
            // shelter. Other technical states do not imply a capacity change.
            int available = module.TechnicalState == ModuleTechnicalState.Destroyed ? 0 : defined;
            return new CrewShelterAssessment(module.Id, occupants, defined, available);
        }
    }
}
