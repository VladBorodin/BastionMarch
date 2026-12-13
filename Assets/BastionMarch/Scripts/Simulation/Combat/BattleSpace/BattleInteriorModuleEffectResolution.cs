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

    // Called only by the existing phase-owned interior event resolver.
    // First slice uses explicit structural game units, not a physical damage
    // conversion or any inferred fragment/pressure effect.
    internal static class BattleInteriorModuleEffectResolver
    {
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
