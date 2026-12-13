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

    /// <summary>Immutable aggregate injury transition for one brigade. Outcomes
    /// refer to distinct living people in the pre-event composition.</summary>
    public sealed class CrewBrigadeInjuryAssessment
    {
        public Guid BrigadeId { get; }
        public CrewCasualtyCounts Outcomes { get; }
        public int HealthyBefore { get; }
        public int LightBefore { get; }
        public int SevereBefore { get; }
        public int HealthyAfter { get; }
        public int LightAfter { get; }
        public int SevereAfter { get; }
        public int LivingAfter => HealthyAfter + LightAfter + SevereAfter;
        public int NewLightWounds { get; }
        public int NewSevereWounds { get; }
        public int WorsenedLightWounds { get; }
        public int FatalHealthy { get; }
        public int FatalLight { get; }
        public int FatalSevere { get; }
        public int UnchangedInjuryOutcomes => Outcomes.Light + Outcomes.Severe -
            NewLightWounds - NewSevereWounds - WorsenedLightWounds;

        private CrewBrigadeInjuryAssessment(Brigade brigade, CrewCasualtyCounts outcomes)
        {
            BrigadeId = brigade.Id;
            Outcomes = outcomes;
            HealthyBefore = brigade.HealthyPersonnel;
            LightBefore = brigade.LightlyWoundedPersonnel;
            SevereBefore = brigade.SeverelyWoundedPersonnel;
            var remaining = new[] { HealthyBefore, LightBefore, SevereBefore };
            // Same deterministic allocation as the compartment outcome planner.
            // The input order is a provisional tie rule, not individual selection.
            var fatal = CrewCasualtyAllocation.AllocateCategory(remaining, outcomes.Fatal);
            var severe = CrewCasualtyAllocation.AllocateCategory(remaining, outcomes.Severe);
            var light = CrewCasualtyAllocation.AllocateCategory(remaining, outcomes.Light);
            FatalHealthy = fatal[0];
            FatalLight = fatal[1];
            FatalSevere = fatal[2];
            NewLightWounds = light[0];
            NewSevereWounds = severe[0];
            WorsenedLightWounds = severe[1];
            HealthyAfter = remaining[0];
            LightAfter = LightBefore - FatalLight - WorsenedLightWounds + NewLightWounds;
            SevereAfter = SevereBefore - FatalSevere + NewSevereWounds + WorsenedLightWounds;
        }

        public static CrewBrigadeInjuryAssessment Assess(Brigade brigade, CrewCasualtyCounts outcomes)
        {
            if (brigade == null)
                throw new ArgumentNullException(nameof(brigade));
            if (outcomes == null)
                throw new ArgumentNullException(nameof(outcomes));
            if (outcomes.Total > brigade.CurrentPersonnel)
                throw new ArgumentException("Outcomes exceed the living composition.", nameof(outcomes));
            return new CrewBrigadeInjuryAssessment(brigade, outcomes);
        }

        public static CrewBrigadeInjuryAssessment Assess(Brigade brigade, CrewBrigadeCasualtyShare share)
        {
            if (brigade == null)
                throw new ArgumentNullException(nameof(brigade));
            if (share == null)
                throw new ArgumentNullException(nameof(share));
            if (share.BrigadeId != brigade.Id || share.Source.OccupyingPersonnel != brigade.CurrentPersonnel)
                throw new ArgumentException("Casualty share does not match the brigade composition.", nameof(share));
            return Assess(brigade, new CrewCasualtyCounts(share.Sheltered.Light + share.Exposed.Light,
                share.Sheltered.Severe + share.Exposed.Severe, share.Sheltered.Fatal + share.Exposed.Fatal));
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

        internal static int[] AllocateCategory(int[] remaining, int count)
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

            // The caller supplies a stable ordering (brigade IDs or injury categories).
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
