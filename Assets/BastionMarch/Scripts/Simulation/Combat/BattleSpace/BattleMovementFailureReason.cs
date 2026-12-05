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
        CoordinateOverflow,
        PropulsionUnavailable,
        PropulsionLimitExceeded,
        ExternalBrigadeDisbanded,
        PhasePowerBudgetIncompatible,
        ConfirmedFirePlanRequired
    }
}
