using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Conservative game-state adapter for one existing partition.
    /// The caller supplies its explicitly configured isolation rule; integrity
    /// and passage state alone never grant isolation. This is not a physical
    /// protection assessment or authorization to transfer an effect.</summary>
    public static class BattlePartitionIsolationQuery
    {
        public static BattleInteriorIsolationState Assess(Bastion bastion, GridBoundarySegment boundary,
            BattleInteriorIsolationState declaredState = BattleInteriorIsolationState.Unknown)
        {
            if (bastion == null)
                throw new ArgumentNullException(nameof(bastion));
            if (!Enum.IsDefined(typeof(BattleInteriorIsolationState), declaredState))
                throw new ArgumentOutOfRangeException(nameof(declaredState));

            var snapshot = BastionArmorBreachQuery.AssessPartition(bastion, boundary);
            if (snapshot.Status == BastionArmorBreachStatus.BoundaryUnavailable)
                return BattleInteriorIsolationState.Unknown;
            if (declaredState != BattleInteriorIsolationState.Isolated)
                return declaredState;

            // Explicitly lost isolation is distinct from incomplete evidence.
            if (snapshot.IsBreached)
                return BattleInteriorIsolationState.NotIsolated;
            if (snapshot.HasOpening)
            {
                if (!BastionPartitionOpeningTopology.TryGet(bastion, boundary, out var opening))
                    return BattleInteriorIsolationState.Unknown;
                if (opening.State == ModulePassageState.Open || opening.State == ModulePassageState.Destroyed)
                    return BattleInteriorIsolationState.NotIsolated;
                if (opening.Cover == null || !opening.Cover.IsIntact ||
                    (opening.State != ModulePassageState.Closed && opening.State != ModulePassageState.Locked))
                    return BattleInteriorIsolationState.Unknown;
            }

            // First slice: no partial-integrity threshold has been agreed.
            return snapshot.Status == BastionArmorBreachStatus.Intact
                ? BattleInteriorIsolationState.Isolated : BattleInteriorIsolationState.Unknown;
        }
    }
}
