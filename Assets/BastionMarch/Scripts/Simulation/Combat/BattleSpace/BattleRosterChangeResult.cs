using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Result of preparing roster changes, without publishing them.</summary>
    public sealed class BattleRosterChangeResult
    {
        public BattleSpace Space { get; }
        public BattleRosterFailureReason FailureReason { get; }
        public Guid? FailedParticipantId { get; }
        public bool IsSuccess => FailureReason == BattleRosterFailureReason.None;

        private BattleRosterChangeResult(BattleSpace space, BattleRosterFailureReason failureReason, Guid? failedParticipantId)
        {
            Space = space;
            FailureReason = failureReason;
            FailedParticipantId = failedParticipantId;
        }

        internal static BattleRosterChangeResult Approved(BattleSpace space)
        {
            return new BattleRosterChangeResult(space, BattleRosterFailureReason.None, null);
        }

        internal static BattleRosterChangeResult Rejected(BattleSpace space, BattleRosterFailureReason reason, Guid? participantId = null)
        {
            return new BattleRosterChangeResult(space, reason, participantId);
        }
    }
}
