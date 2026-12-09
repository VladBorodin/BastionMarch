namespace BastionMarch.Simulation.Combat
{
    public enum BattleFireOrderFailureReason
    {
        None,
        WrongPhase,
        SourceParticipantNotFound,
        SourceNotBastion,
        SourceGeometryMissing,
        SourceMappingMismatch,
        SourceMappingInvalid,
        SourceModuleNotFound,
        MountNotFound,
        LaunchPointOutsideModule,
        CoordinateOverflow,
        TargetUnresolved,
        TargetOutOfRange,
        TargetOutsideAimSector,
        UnsupportedAimKind,
        WeaponExteriorConnectionUnavailable,
        WeaponLaunchAnchorUnavailable,
        WeaponPathObstructed,
        WeaponPathUnsupported,
        WeaponPathGeometryInvalid
    }
}
