namespace BastionMarch.Simulation.Combat.Resources
{
    public enum CombatResourceBatchFailureReason
    {
        None,
        EmptyBatch,
        DuplicateRequestId,
        MagazineContested,
        PackageDefinitionMismatch,
        PackageNotCompatible,
        InsufficientPackages,
        InsufficientRounds,
        DischargeLimitExceeded,
        InsufficientEnergy,
        StateChanged,
        AlreadyCommitted
    }
}
