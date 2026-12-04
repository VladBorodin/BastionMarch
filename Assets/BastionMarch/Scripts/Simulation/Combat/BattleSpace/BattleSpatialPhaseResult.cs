namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Outcome of a coordinated spatial phase. Space is the actual published roster.
    /// PreparedMovement and RosterChange describe preflight, not independent commits.
    /// RosterChange is null when movement or brigade transfer preflight fails.
    /// </summary>
    public sealed class BattleSpatialPhaseResult
    {
        public BattleSpace Space { get; }
        public BattleMovementResult PreparedMovement { get; }
        public BattleRosterChangeResult RosterChange { get; }
        public BattleBrigadeTransferFailureReason TransferFailureReason { get; }
        public bool IsSuccess => PreparedMovement.IsSuccess && RosterChange != null && RosterChange.IsSuccess &&
            TransferFailureReason == BattleBrigadeTransferFailureReason.None;

        internal BattleSpatialPhaseResult(BattleSpace space, BattleMovementResult preparedMovement,
            BattleRosterChangeResult rosterChange, BattleBrigadeTransferFailureReason transferFailureReason = BattleBrigadeTransferFailureReason.None)
        {
            Space = space;
            PreparedMovement = preparedMovement;
            RosterChange = rosterChange;
            TransferFailureReason = transferFailureReason;
        }
    }
}
