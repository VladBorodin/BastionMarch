namespace BastionMarch.Simulation.Combat
{
    public enum BattleRosterFailureReason
    {
        None,
        DuplicateArrival,
        DuplicateDeparture,
        ConflictingChange,
        ParticipantAlreadyPresent,
        ParticipantNotFound,
        BastionMembershipFixed,
        EmptyRoster,
        ExternalBrigadeTransferRequired
    }
}
