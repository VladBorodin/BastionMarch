using System;

namespace BastionMarch.Simulation.Combat
{
    public sealed class BattleMovementResult
    {
        public BattleSpace Space { get; }
        public BattleMovementFailureReason FailureReason { get; }
        public Guid? FailedParticipantId { get; }
        public bool IsSuccess => FailureReason == BattleMovementFailureReason.None;

        private BattleMovementResult(BattleSpace space, BattleMovementFailureReason failureReason, Guid? failedParticipantId)
        {
            Space = space;
            FailureReason = failureReason;
            FailedParticipantId = failedParticipantId;
        }

        internal static BattleMovementResult Approved(BattleSpace space)
        {
            return new BattleMovementResult(space, BattleMovementFailureReason.None, null);
        }

        internal static BattleMovementResult Rejected(BattleSpace space, BattleMovementFailureReason reason, Guid? participantId = null)
        {
            return new BattleMovementResult(space, reason, participantId);
        }
    }
}
