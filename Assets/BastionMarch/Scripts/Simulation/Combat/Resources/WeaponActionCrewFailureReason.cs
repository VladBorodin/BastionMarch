namespace BastionMarch.Simulation.Combat.Resources
{
    public enum WeaponActionCrewFailureReason
    {
        None,
        CrewRequired,
        CrewNotRequired,
        BrigadeNotFound,
        BrigadeDisbanded,
        BrigadeNotDeployed,
        BrigadeInOtherModule,
        InsufficientPersonnel,
        WorkProfileMissing,
        InsufficientGunneryAffinity,
        BrigadeContestedInBatch,
        BrigadeAlreadyExecuted
    }
}