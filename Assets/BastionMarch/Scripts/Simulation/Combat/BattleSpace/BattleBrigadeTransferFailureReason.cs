namespace BastionMarch.Simulation.Combat
{
    public enum BattleBrigadeTransferFailureReason
    {
        None,
        OwnerNotFound,
        BrigadeNotFound,
        BrigadeAlreadyExternal,
        BrigadeDisbanded,
        InvalidArrival,
        SourceModuleMismatch,
        BrigadeReserved,
        ActiveRoute,
        ExternalBindingMismatch,
        BrigadeStillAlive,
        ModuleNotFound,
        ModuleUnavailable,
        DuplicateBrigade,
        DuplicateExternalParticipant,
        AccessRequired,
        OwnerGeometryMissing,
        InvalidAccessPoint,
        AccessCoordinateOverflow,
        AccessOutOfRange
    }
}
