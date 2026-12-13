using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Crew
{
    /// <summary>Explicit abstract game outcome counts, not a physical damage
    /// model. Categories are disjoint within this allocation.</summary>
    public sealed class CrewCasualtyCounts
    {
        public int Light { get; }
        public int Severe { get; }
        public int Fatal { get; }
        public long Total => (long)Light + Severe + Fatal;

        public CrewCasualtyCounts(int light, int severe, int fatal)
        {
            if (light < 0)
                throw new ArgumentOutOfRangeException(nameof(light));
            if (severe < 0)
                throw new ArgumentOutOfRangeException(nameof(severe));
            if (fatal < 0)
                throw new ArgumentOutOfRangeException(nameof(fatal));
            Light = light;
            Severe = severe;
            Fatal = fatal;
        }
    }

    public sealed class CrewBrigadeCasualtyShare
    {
        public CrewShelterBrigadeShare Source { get; }
        public Guid BrigadeId => Source.BrigadeId;
        public CrewCasualtyCounts Sheltered { get; }
        public CrewCasualtyCounts Exposed { get; }
        public long Total => Sheltered.Total + Exposed.Total;

        internal CrewBrigadeCasualtyShare(CrewShelterBrigadeShare source,
            CrewCasualtyCounts sheltered, CrewCasualtyCounts exposed)
        {
            Source = source;
            Sheltered = sheltered;
            Exposed = exposed;
        }
    }

    /// <summary>Read-only distribution of caller-supplied game outcomes across
    /// the two disjoint shelter pools. No brigade state is changed. Existing
    /// injury categories and their transitions are resolved separately.</summary>
    public sealed class CrewCasualtyAllocation
    {
        public CrewShelterAssessment Shelter { get; }
        public CrewCasualtyCounts ShelteredBudget { get; }
        public CrewCasualtyCounts ExposedBudget { get; }
        public IReadOnlyList<CrewBrigadeCasualtyShare> BrigadeShares { get; }

        private CrewCasualtyAllocation(CrewShelterAssessment shelter,
            CrewCasualtyCounts sheltered, CrewCasualtyCounts exposed,
            CrewBrigadeCasualtyShare[] shares)
        {
            Shelter = shelter;
            ShelteredBudget = sheltered;
            ExposedBudget = exposed;
            BrigadeShares = Array.AsReadOnly(shares);
        }

        public static CrewCasualtyAllocation Assess(CrewShelterAssessment shelter,
            CrewCasualtyCounts sheltered, CrewCasualtyCounts exposed)
        {
            if (shelter == null)
                throw new ArgumentNullException(nameof(shelter));
            if (sheltered == null)
                throw new ArgumentNullException(nameof(sheltered));
            if (exposed == null)
                throw new ArgumentNullException(nameof(exposed));
            if (sheltered.Total > shelter.PotentiallyShelteredPersonnel)
                throw new ArgumentException("Sheltered outcomes exceed the shelter pool.", nameof(sheltered));
            if (exposed.Total > shelter.PersonnelBeyondShelterCapacity)
                throw new ArgumentException("Exposed outcomes exceed the exposed pool.", nameof(exposed));

            var sources = shelter.BrigadeShares;
            var shelteredShares = AllocatePool(sources.Select(item => item.PotentiallyShelteredPersonnel).ToArray(),
                sheltered);
            var exposedShares = AllocatePool(sources.Select(item => item.PersonnelBeyondShelterCapacity).ToArray(),
                exposed);
            var shares = sources.Select((source, i) => new CrewBrigadeCasualtyShare(source,
                shelteredShares[i], exposedShares[i])).ToArray();
            return new CrewCasualtyAllocation(shelter, sheltered, exposed, shares);
        }

        private static CrewCasualtyCounts[] AllocatePool(int[] remaining, CrewCasualtyCounts budget)
        {
            // Fixed prototype order for supplied outcome categories, not a
            // targeting or severity rule. Each allocation consumes capacity.
            var fatal = AllocateCategory(remaining, budget.Fatal);
            var severe = AllocateCategory(remaining, budget.Severe);
            var light = AllocateCategory(remaining, budget.Light);
            return remaining.Select((_, i) => new CrewCasualtyCounts(light[i], severe[i], fatal[i])).ToArray();
        }

        private static int[] AllocateCategory(int[] remaining, int count)
        {
            var result = new int[remaining.Length];
            if (count == 0)
                return result;

            int total = remaining.Sum();
            var remainders = new long[remaining.Length];
            int unallocated = count;
            for (int i = 0; i < remaining.Length; i++)
            {
                long product = (long)count * remaining[i];
                result[i] = (int)(product / total);
                remainders[i] = product % total;
                unallocated -= result[i];
            }

            // The input snapshot is already ordered by stable brigade ID.
            foreach (int i in Enumerable.Range(0, remaining.Length)
                .Where(index => result[index] < remaining[index])
                .OrderByDescending(index => remainders[index])
                .ThenBy(index => index)
                .Take(unallocated))
                result[i]++;

            for (int i = 0; i < remaining.Length; i++)
                remaining[i] -= result[i];
            return result;
        }
    }
}
