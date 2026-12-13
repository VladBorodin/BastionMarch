using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.Combat
{
    public enum CrewImpactOutcomeKind
    {
        Light,
        Severe,
        Fatal
    }

    /// <summary>Explicit prototype game rules, not physical quantities or
    /// medical probabilities. No default mapping is assigned to old weapons.</summary>
    public sealed class BattleInteriorPressureCrewProfile
    {
        public long UnitsPerOutcome { get; }
        public CrewImpactOutcomeKind ShelteredOutcome { get; }
        public CrewImpactOutcomeKind ExposedOutcome { get; }

        public BattleInteriorPressureCrewProfile(long unitsPerOutcome,
            CrewImpactOutcomeKind shelteredOutcome, CrewImpactOutcomeKind exposedOutcome)
        {
            if (unitsPerOutcome <= 0L)
                throw new ArgumentOutOfRangeException(nameof(unitsPerOutcome));
            if (!Enum.IsDefined(typeof(CrewImpactOutcomeKind), shelteredOutcome))
                throw new ArgumentOutOfRangeException(nameof(shelteredOutcome));
            if (!Enum.IsDefined(typeof(CrewImpactOutcomeKind), exposedOutcome))
                throw new ArgumentOutOfRangeException(nameof(exposedOutcome));
            if ((int)shelteredOutcome > (int)exposedOutcome)
                throw new ArgumentException("Shelter cannot worsen the configured outcome.", nameof(shelteredOutcome));
            UnitsPerOutcome = unitsPerOutcome;
            ShelteredOutcome = shelteredOutcome;
            ExposedOutcome = exposedOutcome;
        }

        internal static CrewCasualtyCounts Counts(int count, CrewImpactOutcomeKind kind) =>
            new CrewCasualtyCounts(kind == CrewImpactOutcomeKind.Light ? count : 0,
                kind == CrewImpactOutcomeKind.Severe ? count : 0,
                kind == CrewImpactOutcomeKind.Fatal ? count : 0);
    }

    /// <summary>One read-only plan from the residual of one delivered share.
    /// No injury or morale mutation is performed by this planning step.</summary>
    public sealed class BattleInteriorPressureCrewPlan
    {
        public BattleInteriorPressureShareAssessment Source { get; }
        public CrewCasualtyAllocation Allocation { get; }
        public long AvailableUnits { get; }
        public long ReservedUnits { get; }
        public long UnreservedUnits => AvailableUnits - ReservedUnits;
        public IReadOnlyList<CrewBrigadeInjuryAssessment> InjuryAssessments { get; }

        internal BattleInteriorPressureCrewPlan(BattleInteriorPressureShareAssessment source,
            CrewCasualtyAllocation allocation, long available, long reserved,
            CrewBrigadeInjuryAssessment[] assessments)
        {
            Source = source;
            Allocation = allocation;
            AvailableUnits = available;
            ReservedUnits = reserved;
            InjuryAssessments = Array.AsReadOnly(assessments);
        }
    }

    internal static class BattleInteriorPressureCrewPlanner
    {
        internal static BattleInteriorPressureCrewPlan[] Assess(BattleParticipant participant,
            BattleInteriorAreaPlan plan, IReadOnlyList<BattleInteriorPressureShareAssessment> shares,
            IReadOnlyList<BattleInteriorPressureModuleEffectResolution> equipment)
        {
            var profile = plan.Effect.Launch.Action.ImpactProfile.PressureCrewProfile;
            if (profile == null)
                return Array.Empty<BattleInteriorPressureCrewPlan>();

            var results = new List<BattleInteriorPressureCrewPlan>();
            foreach (var source in shares)
            {
                var share = source.Share;
                if (source.AvailableUnits == 0L || !share.ModuleId.HasValue ||
                    share.ParticipantId != participant.Id ||
                    !participant.Bastion.TryGetModule(share.ModuleId.Value, out var module) ||
                    !module.Position.Equals(share.Anchor) ||
                    module.Definition.Size.Width != share.Size.Width ||
                    module.Definition.Size.Height != share.Size.Height)
                    continue;

                // Match the exact delivery assessment, never a global remainder.
                var effect = equipment.SingleOrDefault(item => ReferenceEquals(item.Source, source));
                long available = source.AvailableUnits - (effect?.AppliedUnits ?? 0L);
                if (available == 0L)
                    continue;

                // Snapshot after this event's equipment effects, including loss
                // of credited shelter when a module was destroyed.
                var shelter = CrewShelterAssessment.Assess(participant.Bastion, module.Id);
                int count = (int)Math.Min((long)shelter.OccupyingPersonnel, available / profile.UnitsPerOutcome);
                // Proportional division of a single count, not separate budgets
                // for each pool. In an exact tie the sheltered pool comes first.
                var remaining = new[] { shelter.PotentiallyShelteredPersonnel, shelter.PersonnelBeyondShelterCapacity };
                var counts = CrewCasualtyAllocation.AllocateCategory(remaining, count);
                var allocation = CrewCasualtyAllocation.Assess(shelter,
                    BattleInteriorPressureCrewProfile.Counts(counts[0], profile.ShelteredOutcome),
                    BattleInteriorPressureCrewProfile.Counts(counts[1], profile.ExposedOutcome));
                var assessments = allocation.BrigadeShares.Where(item => item.Total > 0L).Select(item =>
                {
                    if (!participant.Bastion.TryGetBrigade(item.BrigadeId, out var brigade))
                        throw new InvalidOperationException("Crew changed during pressure planning.");
                    return CrewBrigadeInjuryAssessment.Assess(brigade, item);
                }).ToArray();
                results.Add(new BattleInteriorPressureCrewPlan(source, allocation, available,
                    count * profile.UnitsPerOutcome, assessments));
            }
            return results.ToArray();
        }
    }
}
