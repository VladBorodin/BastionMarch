using System;
using System.Collections.Generic;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Shared phase preflight; no movement, reservations or shots are committed.</summary>
    public sealed class BattleFirePhaseResult
    {
        public BattleMovementResult PreparedMovement { get; }
        public BattleFirePhaseFailureReason FailureReason { get; }
        public bool IsReady => FailureReason == BattleFirePhaseFailureReason.None;
        public Guid? FailedSourceId { get; }
        public Guid? FailedOrderId { get; }
        public BattleFireReadinessResult ReadinessFailure { get; }
        public IReadOnlyList<BattleFireOrderAssessment> Orders { get; }
        public IReadOnlyList<BattleFireReadinessResult> FailedOrders { get; }

        internal BattleFirePhaseResult(
            BattleMovementResult movement,
            BattleFirePhaseFailureReason reason,
            Guid? failedSourceId = null,
            Guid? failedOrderId = null,
            BattleFireReadinessResult readinessFailure = null,
            BattleFireOrderAssessment[] orders = null,
            BattleFireReadinessResult[] failedOrders = null)
        {
            PreparedMovement = movement;
            FailureReason = reason;
            FailedSourceId = failedSourceId;
            FailedOrderId = failedOrderId ?? readinessFailure?.FailedOrderId;
            ReadinessFailure = readinessFailure;

            Orders = Array.AsReadOnly(
                orders == null
                    ? Array.Empty<BattleFireOrderAssessment>()
                    : (BattleFireOrderAssessment[])orders.Clone());

            FailedOrders = Array.AsReadOnly(
                failedOrders == null
                    ? Array.Empty<BattleFireReadinessResult>()
                    : (BattleFireReadinessResult[])failedOrders.Clone());
        }
    }
}
