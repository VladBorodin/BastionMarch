namespace BastionMarch.Simulation.Turns.Planning
{
    public enum WeaponPreparationPlanningFailureReason
    {
        None,
        PlanningNotActive,
        ActionPhaseOutOfRange,
        BrigadeNotParticipant,
        BrigadePhaseReserved,
        WeaponPreparationRejected,
        PlanRegistrationFailed
    }
}
