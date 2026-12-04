using System;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Read-only preflight report, not a reservation or executable authorization.</summary>
    public sealed class BattleFireReadinessResult
    {
        public BattleFireReadinessFailureReason FailureReason { get; }
        public bool IsReady => FailureReason == BattleFireReadinessFailureReason.None;
        public Guid? FailedOrderId { get; }
        public BattleFireOrderAssessment SpatialFailure { get; }
        public WeaponActionCrewFailureReason CrewFailureReason { get; }
        public WeaponActionResourceBatchFailureReason ResourceBatchFailureReason { get; }
        public CombatResourceBatchFailureReason ResourceSpendFailureReason { get; }
        public WeaponDirectGridAllocationFailureReason DirectGridFailureReason { get; }
        public WeaponActionResourceAssessment ResourceFailure { get; }
        public IReadOnlyList<BattleFireOrderAssessment> Orders { get; }

        internal BattleFireReadinessResult(BattleFireReadinessFailureReason reason,
            Guid? failedOrderId = null, BattleFireOrderAssessment spatialFailure = null,
            WeaponActionCrewFailureReason crewFailure = WeaponActionCrewFailureReason.None,
            WeaponActionResourceBatch resources = null, BattleFireOrderAssessment[] orders = null)
        {
            FailureReason = reason;
            FailedOrderId = failedOrderId ?? resources?.FailedRequestId;
            SpatialFailure = spatialFailure;
            CrewFailureReason = crewFailure;
            ResourceBatchFailureReason = resources?.FailureReason ?? WeaponActionResourceBatchFailureReason.None;
            ResourceSpendFailureReason = resources?.ResourceBatchFailureReason ?? CombatResourceBatchFailureReason.None;
            DirectGridFailureReason = resources?.DirectGridFailureReason ?? WeaponDirectGridAllocationFailureReason.None;
            ResourceFailure = resources?.FailedActionAssessment;
            Orders = Array.AsReadOnly(orders ?? Array.Empty<BattleFireOrderAssessment>());
        }
    }
}
