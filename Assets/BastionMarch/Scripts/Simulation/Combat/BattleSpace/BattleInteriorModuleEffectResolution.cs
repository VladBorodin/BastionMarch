using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Committed equipment durability change from one previously
    /// reserved, reached game share. The share remains historical protection
    /// evidence; only the unused portion is available after this application.</summary>
    public sealed class BattleInteriorModuleEffectResolution
    {
        public BattleInteriorAreaShareResolution Source { get; }
        public Guid ModuleId => Source.Share.ModuleId.Value;
        public int DurabilityBefore { get; }
        public int DurabilityAfter { get; }
        public long AppliedUnits => (long)DurabilityBefore - DurabilityAfter;
        public long RemainingUnits => Source.AvailableUnits - AppliedUnits;

        internal BattleInteriorModuleEffectResolution(BattleInteriorAreaShareResolution source,
            int before, int after)
        {
            Source = source;
            DurabilityBefore = before;
            DurabilityAfter = after;
        }
    }

    /// <summary>One opt-in equipment effect from the fragment share reserved
    /// for the confirmed origin. No access to other volumes is implied.</summary>
    public sealed class BattleOriginFragmentModuleEffectResolution
    {
        public BattleInteriorAreaShare Source { get; }
        public Guid ModuleId => Source.ModuleId.Value;
        public long ReservedUnits { get; }
        public int DurabilityBefore { get; }
        public int DurabilityAfter { get; }
        public long AppliedUnits => (long)DurabilityBefore - DurabilityAfter;
        public long RemainingUnits => ReservedUnits - AppliedUnits;

        internal BattleOriginFragmentModuleEffectResolution(BattleInteriorAreaShare source,
            long reservedUnits, int before, int after)
        {
            Source = source;
            ReservedUnits = reservedUnits;
            DurabilityBefore = before;
            DurabilityAfter = after;
        }
    }

    /// <summary>Committed equipment effect from one delivered abstract pressure share.
    /// The original delivery assessment remains immutable historical evidence.</summary>
    public sealed class BattleInteriorPressureModuleEffectResolution
    {
        public BattleInteriorPressureShareAssessment Source { get; }
        public Guid ModuleId => Source.Share.ModuleId.Value;
        public int DurabilityBefore { get; }
        public int DurabilityAfter { get; }
        public long AppliedUnits => (long)DurabilityBefore - DurabilityAfter;
        public long RemainingUnits => Source.AvailableUnits - AppliedUnits;

        internal BattleInteriorPressureModuleEffectResolution(BattleInteriorPressureShareAssessment source,
            int before, int after)
        {
            Source = source;
            DurabilityBefore = before;
            DurabilityAfter = after;
        }
    }

    // Called only by the existing phase-owned interior event resolver.
    // Structural, fragment and pressure effects use separate explicit game budgets.
    internal static class BattleInteriorModuleEffectResolver
    {
        internal static BattleInteriorPressureModuleEffectResolution[] ResolvePressure(
            BattleParticipant participant, BattleInteriorAreaPlan plan,
            IReadOnlyList<BattleInteriorPressureShareAssessment> shares)
        {
            if (!plan.Effect.Launch.Action.ImpactProfile.AppliesInteriorPressureModuleEffect)
                return Array.Empty<BattleInteriorPressureModuleEffectResolution>();

            var results = new List<BattleInteriorPressureModuleEffectResolution>();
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

                int before = module.CurrentDurability;
                int applied = (int)Math.Min(source.AvailableUnits, (long)before);
                if (applied > 0)
                    module.ApplyDamage(applied);
                results.Add(new BattleInteriorPressureModuleEffectResolution(source, before, module.CurrentDurability));
            }
            return results.ToArray();
        }

        internal static BattleOriginFragmentModuleEffectResolution ResolveOriginFragments(
            BattleParticipant participant, BattleInteriorAreaPlan plan, BattleInteriorAreaShare origin)
        {
            var profile = plan.Effect.Launch.Action.ImpactProfile;
            if (!profile.AppliesOriginFragmentModuleEffect || !origin.IsOrigin ||
                plan.Status != BattleInteriorAreaPlanStatus.Planned || plan.Shares.Count == 0)
                return null;

            // Use the existing provisional equal-share policy. Other shares,
            // integer remainder and unapplied origin units remain pending.
            long reserved = profile.InteriorEffectBudget.FragmentUnits / plan.Shares.Count;
            if (reserved == 0L || !origin.ModuleId.HasValue || origin.ParticipantId != participant.Id ||
                !participant.Bastion.TryGetModule(origin.ModuleId.Value, out var module) ||
                !module.Position.Equals(origin.Anchor) ||
                module.Definition.Size.Width != origin.Size.Width ||
                module.Definition.Size.Height != origin.Size.Height)
                return null;

            int before = module.CurrentDurability;
            int applied = (int)Math.Min(reserved, (long)before);
            if (applied > 0)
                module.ApplyDamage(applied);
            return new BattleOriginFragmentModuleEffectResolution(origin, reserved, before, module.CurrentDurability);
        }

        internal static BattleInteriorModuleEffectResolution[] Resolve(BattleParticipant participant,
            BattleInteriorAreaPlan plan, IReadOnlyList<BattleInteriorAreaShareResolution> shares)
        {
            if (plan.Effect.InteriorEffectBudget == null)
                return Array.Empty<BattleInteriorModuleEffectResolution>();

            var results = new List<BattleInteriorModuleEffectResolution>();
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

                int before = module.CurrentDurability;
                int applied = (int)Math.Min(source.AvailableUnits, (long)before);
                if (applied > 0)
                    module.ApplyDamage(applied);
                results.Add(new BattleInteriorModuleEffectResolution(source, before, module.CurrentDurability));
            }
            return results.ToArray();
        }
    }
}
