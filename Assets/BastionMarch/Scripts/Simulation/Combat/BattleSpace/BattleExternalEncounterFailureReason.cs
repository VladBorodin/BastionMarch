namespace BastionMarch.Simulation.Combat
{
    public enum BattleExternalEncounterFailureReason
    {
        None,
        DuplicateExternalParticipant,
        TransferConflict,
        OwnerNotFound,
        BrigadeNotFound,
        ExternalBindingMismatch,
        BrigadeDisbanded
    }
}
