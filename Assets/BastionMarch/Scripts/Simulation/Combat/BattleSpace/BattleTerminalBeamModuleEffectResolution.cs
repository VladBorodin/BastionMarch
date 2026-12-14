using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.Combat
{
    public sealed class BattleTerminalBeamCrewProfile : BattleInteriorCrewOutcomeProfile
    {
        public BattleTerminalBeamCrewProfile(long unitsPerOutcome,
            CrewImpactOutcomeKind shelteredOutcome, CrewImpactOutcomeKind exposedOutcome,
            CrewCasualtyMoraleProfile moraleProfile = null)
            : base(unitsPerOutcome, shelteredOutcome, exposedOutcome, moraleProfile) { }
    }

    /// <summary>Read-only crew outcomes from the unused terminal game budget.
    /// Its owning equipment resolution provides the confirmed delivery evidence.</summary>
    public sealed class BattleTerminalBeamCrewPlan
    {
        public CrewCasualtyAllocation Allocation { get; }
        public long AvailableUnits { get; }
        public long ReservedUnits { get; }
        public long UnreservedUnits => AvailableUnits - ReservedUnits;
        public IReadOnlyList<CrewBrigadeInjuryAssessment> InjuryAssessments { get; }

        internal BattleTerminalBeamCrewPlan(CrewCasualtyAllocation allocation, long available,
            long reserved, CrewBrigadeInjuryAssessment[] assessments)
        {
            Allocation = allocation;
            AvailableUnits = available;
            ReservedUnits = reserved;
            InjuryAssessments = Array.AsReadOnly(assessments);
        }
    }

    /// <summary>One committed, opt-in game durability effect from the terminal
    /// residual of an instantaneous beam. Path entries are historical evidence,
    /// not additional spendable amounts. The beam has no continuing flight.</summary>
    public sealed class BattleTerminalBeamModuleEffectResolution
    {
        public BattleDeliveryImpactResolution Impact { get; }
        public BattleInteriorEntry Entry { get; }
        public Guid ModuleId => Entry.Volume.ModuleId.Value;
        public long ReservedUnits { get; }
        public int DurabilityBefore { get; }
        public int DurabilityAfter { get; }
        public long AppliedUnits => (long)DurabilityBefore - DurabilityAfter;
        public long RemainingUnits => ReservedUnits - AppliedUnits;
        // RemainingUnits retains the historical remainder after equipment.
        public BattleTerminalBeamCrewPlan CrewPlan { get; }
        public long PlannedCrewUnits => CrewPlan?.ReservedUnits ?? 0L;
        public long AppliedCrewUnits { get; }
        public long UnspentUnits => RemainingUnits - AppliedCrewUnits;

        internal BattleTerminalBeamModuleEffectResolution(BattleDeliveryImpactResolution impact,
            BattleInteriorEntry entry, long reservedUnits, int before, int after,
            BattleTerminalBeamCrewPlan crewPlan = null, bool crewEffectsApplied = false)
        {
            Impact = impact;
            Entry = entry;
            ReservedUnits = reservedUnits;
            DurabilityBefore = before;
            DurabilityAfter = after;
            CrewPlan = crewPlan;
            AppliedCrewUnits = crewEffectsApplied ? PlannedCrewUnits : 0L;
        }
    }

    // Only the phase owner calls this after directed and area protection.
    // First slice uses one explicit terminal game effect, not a model of
    // energy deposition along the path or of real-world beam behavior.
    internal static class BattleTerminalBeamModuleEffectResolver
    {
        internal static BattleTerminalBeamModuleEffectResolution[] Resolve(BattleSpace pose,
            IEnumerable<BattleInstantBeamStep> beams, IReadOnlyList<BattleInteriorEntryAssessment> assessments,
            Action<BattleParticipant, IEnumerable<CrewBrigadeInjuryAssessment>> commitCrewInjuries)
        {
            var results = new List<BattleTerminalBeamModuleEffectResolution>();
            var byImpact = assessments.ToLookup(item => item.Impact);
            var seen = new HashSet<BattleDeliveryImpactResolution>();
            foreach (var beam in beams)
            {
                var impact = beam.ImpactResolution;
                var path = impact?.DirectedComponents;
                if (path == null || !seen.Add(impact) || path.Status != BattleDirectedPathStatus.Completed ||
                    impact.ResolvedEndFraction != 1m || !impact.ResolvedEnd.HasValue ||
                    path.IncomingKineticUnits != 0L || path.RemainingThermalUnits <= 0L ||
                    impact.RemainingExplosiveUnits != 0L ||
                    beam.Segment?.Launch.Action.ImpactProfile?.AppliesTerminalBeamModuleEffect != true)
                    continue;

                var end = impact.ResolvedEnd.Value;
                var last = path.Entries.LastOrDefault();
                // A unique confirmed terminal volume and the final committed
                // contact are required. No effect is inferred from aim alone.
                var candidates = byImpact[impact].Where(item => item.Status == BattleInteriorEntryStatus.Assessed)
                    .SelectMany(item => item.Entries)
                    .Where(item => item.Kind == ArmorDirectedImpactKind.Thermal &&
                        ReferenceEquals(item.Boundary, last) && item.Volume.ExitFraction == 1m &&
                        StrictlyInside(item.Volume.Bounds, end)).ToArray();
                if (candidates.Length != 1)
                    continue;
                var entry = candidates[0];
                var volume = entry.Volume;
                if (!volume.ModuleId.HasValue || path.RemainingThermalUnits > entry.EnteringUnits ||
                    !pose.TryGetParticipant(volume.ParticipantId, out var participant) || participant.Bastion == null ||
                    !participant.Bastion.TryGetModule(volume.ModuleId.Value, out var module) ||
                    !module.Position.Equals(volume.Anchor) || module.Definition.Size.Width != volume.Size.Width ||
                    module.Definition.Size.Height != volume.Size.Height)
                    continue;

                long reserved = path.RemainingThermalUnits;
                int before = module.CurrentDurability;
                int applied = (int)Math.Min(reserved, (long)before);
                if (applied > 0)
                    module.ApplyDamage(applied);
                long available = reserved - applied;
                var impactProfile = beam.Segment.Launch.Action.ImpactProfile;
                var profile = impactProfile.TerminalBeamCrewProfile;
                BattleTerminalBeamCrewPlan crewPlan = null;
                if (profile != null && available > 0L)
                {
                    BattleInteriorCrewOutcomePlanner.AssessConfirmedModule(participant, module.Id,
                        available, profile, out var allocation, out long crewReserved, out var assessmentsForCrew);
                    crewPlan = new BattleTerminalBeamCrewPlan(allocation, available, crewReserved, assessmentsForCrew);
                    if (impactProfile.AppliesTerminalBeamCrewEffects)
                        commitCrewInjuries(participant, crewPlan.InjuryAssessments);
                }
                results.Add(new BattleTerminalBeamModuleEffectResolution(impact, entry, reserved,
                    before, module.CurrentDurability, crewPlan, impactProfile.AppliesTerminalBeamCrewEffects));
            }
            return results.ToArray();
        }

        private static bool StrictlyInside(BattleBounds bounds, BattlePosition point) =>
            point.X > bounds.Min.X && point.X < bounds.Max.X &&
            point.Y > bounds.Min.Y && point.Y < bounds.Max.Y;
    }
}
