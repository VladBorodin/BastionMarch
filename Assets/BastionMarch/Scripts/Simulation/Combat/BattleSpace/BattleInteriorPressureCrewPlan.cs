using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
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
    public abstract class BattleInteriorCrewOutcomeProfile
    {
        public long UnitsPerOutcome { get; }
        public CrewImpactOutcomeKind ShelteredOutcome { get; }
        public CrewImpactOutcomeKind ExposedOutcome { get; }
        public CrewCasualtyMoraleProfile MoraleProfile { get; }

        protected BattleInteriorCrewOutcomeProfile(long unitsPerOutcome,
            CrewImpactOutcomeKind shelteredOutcome, CrewImpactOutcomeKind exposedOutcome,
            CrewCasualtyMoraleProfile moraleProfile = null)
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
            MoraleProfile = moraleProfile;
        }

        internal static CrewCasualtyCounts Counts(int count, CrewImpactOutcomeKind kind) =>
            new CrewCasualtyCounts(kind == CrewImpactOutcomeKind.Light ? count : 0,
                kind == CrewImpactOutcomeKind.Severe ? count : 0,
                kind == CrewImpactOutcomeKind.Fatal ? count : 0);
    }

    public sealed class BattleInteriorPressureCrewProfile : BattleInteriorCrewOutcomeProfile
    {
        public BattleInteriorPressureCrewProfile(long unitsPerOutcome,
            CrewImpactOutcomeKind shelteredOutcome, CrewImpactOutcomeKind exposedOutcome,
            CrewCasualtyMoraleProfile moraleProfile = null)
            : base(unitsPerOutcome, shelteredOutcome, exposedOutcome, moraleProfile) { }
    }

    public sealed class BattleInteriorFragmentCrewProfile : BattleInteriorCrewOutcomeProfile
    {
        public BattleInteriorFragmentCrewProfile(long unitsPerOutcome,
            CrewImpactOutcomeKind shelteredOutcome, CrewImpactOutcomeKind exposedOutcome,
            CrewCasualtyMoraleProfile moraleProfile = null)
            : base(unitsPerOutcome, shelteredOutcome, exposedOutcome, moraleProfile) { }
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

            // Avoid an index allocation when a single scan is sufficient.
            var equipmentBySource = shares.Count > 1 && equipment.Count > 1
                ? BattleInteriorEquipmentEffectIndex.Build(equipment, item => item.Source)
                : null;
            var results = new List<BattleInteriorPressureCrewPlan>();
            foreach (var source in shares)
            {
                // Match the exact delivery assessment, never a global remainder.
                var effect = equipmentBySource == null
                    ? equipment.SingleOrDefault(item => ReferenceEquals(item.Source, source))
                    : equipmentBySource[source].SingleOrDefault();
                long available = source.AvailableUnits - (effect?.AppliedUnits ?? 0L);
                if (!BattleInteriorCrewOutcomePlanner.TryAssess(participant, source.Share, available, profile,
                    out var allocation, out long reserved, out var assessments))
                    continue;
                results.Add(new BattleInteriorPressureCrewPlan(source, allocation, available, reserved, assessments));
            }
            return results.ToArray();
        }
    }

    // A phase-local lookup for a single equipment channel. Preserve the old
    // SingleOrDefault semantics: absent keys return no effect; duplicate effects
    // for a queried source are rejected, not silently merged or overwritten.
    internal static class BattleInteriorEquipmentEffectIndex
    {
        internal static ILookup<TSource, TEffect> Build<TSource, TEffect>(
            IReadOnlyList<TEffect> equipment, Func<TEffect, TSource> sourceOf)
            where TSource : class
        {
            return equipment.ToLookup(sourceOf, ReferenceComparer<TSource>.Instance);
        }

        private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
        {
            internal static readonly ReferenceComparer<T> Instance = new ReferenceComparer<T>();

            public bool Equals(T x, T y) => ReferenceEquals(x, y);
            public int GetHashCode(T obj) => obj == null ? 0 :
                System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }

    // Shared game outcome allocation. The channel-specific caller owns delivery
    // evidence and determines the exact unused budget before invoking this method.
    internal static class BattleInteriorCrewOutcomePlanner
    {
        internal static bool TryAssess(BattleParticipant participant, BattleInteriorAreaShare share,
            long available, BattleInteriorCrewOutcomeProfile profile, out CrewCasualtyAllocation allocation,
            out long reserved, out CrewBrigadeInjuryAssessment[] assessments)
        {
            allocation = null;
            reserved = 0L;
            assessments = Array.Empty<CrewBrigadeInjuryAssessment>();
            if (available <= 0L || !share.ModuleId.HasValue || share.ParticipantId != participant.Id ||
                !participant.Bastion.TryGetModule(share.ModuleId.Value, out var module) ||
                !module.Position.Equals(share.Anchor) ||
                module.Definition.Size.Width != share.Size.Width ||
                module.Definition.Size.Height != share.Size.Height)
                return false;

            AssessConfirmedModule(participant, module.Id, available, profile, out allocation,
                out reserved, out assessments);
            return true;
        }

        // The channel caller must confirm delivery, module identity and geometry.
        internal static void AssessConfirmedModule(BattleParticipant participant, Guid moduleId,
            long available, BattleInteriorCrewOutcomeProfile profile, out CrewCasualtyAllocation allocation,
            out long reserved, out CrewBrigadeInjuryAssessment[] assessments)
        {
            var shelter = CrewShelterAssessment.Assess(participant.Bastion, moduleId);
            int count = (int)Math.Min((long)shelter.OccupyingPersonnel, available / profile.UnitsPerOutcome);
            var remaining = new[] { shelter.PotentiallyShelteredPersonnel, shelter.PersonnelBeyondShelterCapacity };
            var counts = CrewCasualtyAllocation.AllocateCategory(remaining, count);
            allocation = CrewCasualtyAllocation.Assess(shelter,
                BattleInteriorCrewOutcomeProfile.Counts(counts[0], profile.ShelteredOutcome),
                BattleInteriorCrewOutcomeProfile.Counts(counts[1], profile.ExposedOutcome));
            assessments = allocation.BrigadeShares.Where(item => item.Total > 0L).Select(item =>
            {
                if (!participant.Bastion.TryGetBrigade(item.BrigadeId, out var brigade))
                    throw new InvalidOperationException("Crew changed during impact planning.");
                return CrewBrigadeInjuryAssessment.Assess(brigade, item, profile.MoraleProfile);
            }).ToArray();
            reserved = count * profile.UnitsPerOutcome;
        }
    }

    // Only the owning battle session calls this. Validate the entire batch
    // before changing any brigade. Historical assessments are not replay tokens.
    internal static class BattleCrewInjuryCommitter
    {
        internal static void Apply(Bastion bastion,
            IEnumerable<CrewBrigadeInjuryAssessment> assessments, object authority)
        {
            if (!bastion.HasCrewInjuryAuthority(authority))
                throw new InvalidOperationException("Use the owning battle session to apply injury assessments.");

            var seen = new HashSet<Guid>();
            var pending = new List<(Brigade Brigade, CrewBrigadeInjuryAssessment Assessment)>();
            foreach (var assessment in assessments)
            {
                if (assessment == null || !seen.Add(assessment.BrigadeId) ||
                    !bastion.TryGetBrigade(assessment.BrigadeId, out var brigade))
                    throw new InvalidOperationException("Crew changed during impact application.");
                brigade.ValidateInjuryAssessment(assessment, authority);
                pending.Add((brigade, assessment));
            }

            // No callbacks or other mutations between validation and commit.
            foreach (var item in pending)
                item.Brigade.ApplyInjuryAssessment(item.Assessment, authority);
        }
    }
}
