namespace BastionMarch.Simulation.Combat
{
    public enum BattleFirePhaseFailureReason
    {
        None,
        MovementRejected,
        DuplicateSource,
        DuplicateOrder,
        SourceNotManaged,
        TransferConflict,
        ReadinessRejected,
        PhasePowerRejected,
        ConfirmedPlanMismatch
    }
}
