namespace BastionMarch.Simulation.Combat
{
    public enum BattleFirePlanningFailureReason
    {
        None,
        WrongTurnOrPhase,
        SourceMismatch,
        DuplicateOrder,
        DuplicateMount,
        DuplicateBrigade,
        MountNotFound,
        LaunchPointOutsideModule,
        LocalOrderConflict,
        BrigadeNotInPlan,
        BrigadeReserved,
        MountReserved,
        LocalPlanRejected,
        SourceMappingConflict,
        CrewAssignmentMismatch,
        TargetUnresolved,
        InvalidResourceConfiguration,
        UnsupportedAimKind,
        WorkProfileMissing
    }
}
