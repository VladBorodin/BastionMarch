namespace BastionMarch.Simulation.Combat
{
    public enum BattleMovementFailureReason
    {
        None,
        ActionPhaseNotActive,
        DuplicateParticipant,
        ParticipantNotFound,
        MovementNotConfigured,
        MovementLimitExceeded,
        CoordinateOverflow
    }
}
