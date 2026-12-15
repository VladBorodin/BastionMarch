using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Read-only plan from the unused fragment budget of one confirmed
    /// volume. Origin and neighbor evidence are deliberately kept distinct.</summary>
    public sealed class BattleInteriorFragmentCrewPlan
    {
        public BattleInteriorAreaShare Source { get; }
        public BattleOriginFragmentModuleEffectResolution OriginEffect { get; }
        public BattleInteriorAreaShareResolution NeighborProtection { get; }
        public BattleInteriorModuleEffectResolution NeighborEquipmentEffect { get; }
        public CrewCasualtyAllocation Allocation { get; }
        public long AvailableUnits { get; }
        public long ReservedUnits { get; }
        public long UnreservedUnits => AvailableUnits - ReservedUnits;
        public IReadOnlyList<CrewBrigadeInjuryAssessment> InjuryAssessments { get; }

        internal BattleInteriorFragmentCrewPlan(BattleInteriorAreaShare source,
            BattleOriginFragmentModuleEffectResolution originEffect,
            BattleInteriorAreaShareResolution neighborProtection,
            BattleInteriorModuleEffectResolution neighborEquipmentEffect,
            CrewCasualtyAllocation allocation, long available, long reserved,
            CrewBrigadeInjuryAssessment[] assessments)
        {
            Source = source;
            OriginEffect = originEffect;
            NeighborProtection = neighborProtection;
            NeighborEquipmentEffect = neighborEquipmentEffect;
            Allocation = allocation;
            AvailableUnits = available;
            ReservedUnits = reserved;
            InjuryAssessments = Array.AsReadOnly(assessments);
        }
    }

    internal static class BattleInteriorFragmentCrewPlanner
    {
        internal static BattleInteriorFragmentCrewPlan[] Assess(BattleParticipant participant,
            BattleInteriorAreaPlan plan, BattleOriginFragmentModuleEffectResolution origin,
            IReadOnlyList<BattleInteriorAreaShareResolution> neighbors,
            IReadOnlyList<BattleInteriorModuleEffectResolution> equipment)
        {
            var profile = plan.Effect.Launch.Action.ImpactProfile.FragmentCrewProfile;
            if (profile == null)
                return Array.Empty<BattleInteriorFragmentCrewPlan>();

            var results = new List<BattleInteriorFragmentCrewPlan>();
            if (origin != null)
                Add(origin.Source, origin.RemainingUnits, origin, null, null);
            // Origin accounting is independent of the neighbor equipment lookup.
            var equipmentBySource = neighbors.Count > 1 && equipment.Count > 1
                ? BattleInteriorEquipmentEffectIndex.Build(equipment, item => item.Source)
                : null;
            foreach (var source in neighbors)
            {
                var effect = equipmentBySource == null
                    ? equipment.SingleOrDefault(item => ReferenceEquals(item.Source, source))
                    : equipmentBySource[source].SingleOrDefault();
                Add(source.Share, source.AvailableUnits - (effect?.AppliedUnits ?? 0L), null, source, effect);
            }
            return results.ToArray();

            void Add(BattleInteriorAreaShare share, long available,
                BattleOriginFragmentModuleEffectResolution originEffect,
                BattleInteriorAreaShareResolution neighborProtection,
                BattleInteriorModuleEffectResolution neighborEquipment)
            {
                if (!BattleInteriorCrewOutcomePlanner.TryAssess(participant, share, available, profile,
                    out var allocation, out long reserved, out var assessments))
                    return;
                results.Add(new BattleInteriorFragmentCrewPlan(share, originEffect, neighborProtection,
                    neighborEquipment, allocation, available, reserved, assessments));
            }
        }
    }
}
