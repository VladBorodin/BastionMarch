using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;

namespace BastionMarch.Simulation.Crew
{
    /// <summary>Immutable proportional share of a compartment's available
    /// shelter. Does not select individual people or guarantee protection.</summary>
    public sealed class CrewShelterBrigadeShare
    {
        public Guid BrigadeId { get; }
        public int OccupyingPersonnel { get; }
        public int PotentiallyShelteredPersonnel { get; }
        public int PersonnelBeyondShelterCapacity => OccupyingPersonnel - PotentiallyShelteredPersonnel;

        internal CrewShelterBrigadeShare(Guid brigadeId, int occupyingPersonnel, int shelteredPersonnel)
        {
            BrigadeId = brigadeId;
            OccupyingPersonnel = occupyingPersonnel;
            PotentiallyShelteredPersonnel = shelteredPersonnel;
        }
    }

    /// <summary>Read-only aggregate capacity snapshot for all living personnel
    /// present in a module, independent of work assignment. The potentially
    /// sheltered count is an upper bound, not a physical assignment or damage result.</summary>
    public sealed class CrewShelterAssessment
    {
        public Guid ModuleId { get; }
        public int OccupyingPersonnel { get; }
        public int DefinedShelterCapacity { get; }
        public int AvailableShelterCapacity { get; }
        public int PotentiallyShelteredPersonnel => Math.Min(OccupyingPersonnel, AvailableShelterCapacity);
        public int PersonnelBeyondShelterCapacity => OccupyingPersonnel - PotentiallyShelteredPersonnel;

        public IReadOnlyList<CrewShelterBrigadeShare> BrigadeShares { get; }

        private CrewShelterAssessment(Guid moduleId, int occupyingPersonnel,
            int definedCapacity, int availableCapacity, CrewShelterBrigadeShare[] brigadeShares)
        {
            ModuleId = moduleId;
            OccupyingPersonnel = occupyingPersonnel;
            DefinedShelterCapacity = definedCapacity;
            AvailableShelterCapacity = availableCapacity;
            BrigadeShares = Array.AsReadOnly(brigadeShares);
        }

        public static CrewShelterAssessment Assess(Bastion bastion, Guid moduleId)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (!bastion.TryGetModule(moduleId, out var module))
                throw new KeyNotFoundException($"Module '{moduleId}' was not found.");

            // Snapshot the actual living occupants, not their work assignments.
            var brigades = module.OccupyingBrigadeIds
                .Select(id => bastion.TryGetBrigade(id, out var brigade) ? brigade : null)
                .Where(brigade => brigade != null && !brigade.IsDisbanded)
                .OrderBy(brigade => brigade.Id)
                .Select(brigade => (Id: brigade.Id, Personnel: brigade.CurrentPersonnel))
                .ToArray();
            int occupants = brigades.Sum(item => item.Personnel);
            int defined = module.Definition.TryGetFeature<CrewShelterFeatureDefinition>(out var shelter)
                ? shelter.PersonnelCapacity : 0;
            // Provisional game rule: a destroyed module offers no credited
            // shelter. Other technical states do not imply a capacity change.
            int available = module.TechnicalState == ModuleTechnicalState.Destroyed ? 0 : defined;
            int sheltered = Math.Min(occupants, available);
            var allocations = new int[brigades.Length];
            if (occupants > 0 && sheltered > 0)
            {
                // Largest remainder: integer arithmetic preserves the total
                // and avoids floating point ties. Stable IDs break equal ties.
                var remainders = new long[brigades.Length];
                int unallocated = sheltered;
                for (int i = 0; i < brigades.Length; i++)
                {
                    long product = (long)sheltered * brigades[i].Personnel;
                    allocations[i] = (int)(product / occupants);
                    remainders[i] = product % occupants;
                    unallocated -= allocations[i];
                }

                foreach (int i in Enumerable.Range(0, brigades.Length)
                    .OrderByDescending(index => remainders[index])
                    .ThenBy(index => brigades[index].Id)
                    .Take(unallocated))
                    allocations[i]++;
            }

            var shares = brigades.Select((brigade, i) => new CrewShelterBrigadeShare(
                brigade.Id, brigade.Personnel, allocations[i])).ToArray();
            return new CrewShelterAssessment(module.Id, occupants, defined, available, shares);
        }
    }
}
