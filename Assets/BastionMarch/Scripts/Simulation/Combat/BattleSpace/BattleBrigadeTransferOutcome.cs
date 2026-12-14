using System;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleBrigadeTransferOutcomeStatus
    {
        Completed,
        Cancelled
    }

    /// <summary>
    /// Immutable record of an accepted transition, independent of live brigade
    /// placement and distinct from rejection of the entire phase at preflight.
    /// </summary>
    public sealed class BattleBrigadeTransferOutcome
    {
        public BattleBrigadeTransferKind Kind { get; }
        public Guid OwnerParticipantId { get; }
        public Guid BrigadeId { get; }
        public Guid ExternalParticipantId { get; }
        public Guid? ModuleId { get; }
        public BattleBrigadeTransferOutcomeStatus Status { get; }
        public BattleBrigadeTransferFailureReason FailureReason { get; }

        internal BattleBrigadeTransferOutcome(BattleBrigadeTransferRequest request,
            BattleBrigadeTransferFailureReason failureReason = BattleBrigadeTransferFailureReason.None)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            Kind = request.Kind;
            OwnerParticipantId = request.OwnerParticipantId;
            BrigadeId = request.BrigadeId;
            ExternalParticipantId = request.ExternalParticipantId;
            ModuleId = request.ModuleId;
            FailureReason = failureReason;
            Status = failureReason == BattleBrigadeTransferFailureReason.None
                ? BattleBrigadeTransferOutcomeStatus.Completed : BattleBrigadeTransferOutcomeStatus.Cancelled;
        }
    }
}
