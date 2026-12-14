namespace BastionMarch.Simulation.Crew
{
    public enum BrigadeOperationalFailureReason
    {
        None,
        BrigadeNotFound,
        ModuleNotFound,
        BrigadeDisbanded,
        BrigadeAlreadyDeployed,
        BrigadeNotDeployed,
        BrigadeAlreadyWorking,
        BrigadeNotWorking,
        BrigadeAlreadyExternal,
        BrigadeNotExternal,
        ExternalParticipantMismatch,
        ExternalParticipantAlreadyAssigned,
        SourceModuleMismatch,
        ModuleUnavailable,
        BattleAuthorityRequired
    }
}