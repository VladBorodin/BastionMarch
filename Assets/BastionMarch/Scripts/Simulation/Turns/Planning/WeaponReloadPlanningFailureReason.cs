namespace BastionMarch.Simulation.Turns.Planning
{
    public enum WeaponReloadPlanningFailureReason
    {
        None,
        PlanningNotActive,
        ActionPhaseOutOfRange,
        BrigadeNotParticipant,
        BrigadePhaseReserved,
        WeaponReloadRejected,
        PlanRegistrationFailed
    }
}
