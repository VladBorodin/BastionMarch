namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Resolved spatial intention, not a hit, trajectory or visibility assessment.
    /// A successful result contains exactly one point or one area in battle coordinates.
    /// </summary>
    public sealed class BattleAimResolution
    {
        public BattleAimFailureReason FailureReason { get; }
        public bool IsSuccess => FailureReason == BattleAimFailureReason.None;
        public BattlePosition? BattlePoint { get; }
        public BattleBounds? BattleArea { get; }

        private BattleAimResolution(BattleAimFailureReason failureReason, BattlePosition? point, BattleBounds? area)
        {
            FailureReason = failureReason;
            BattlePoint = point;
            BattleArea = area;
        }

        internal static BattleAimResolution AtPoint(BattlePosition point)
        {
            return new BattleAimResolution(BattleAimFailureReason.None, point, null);
        }

        internal static BattleAimResolution AtArea(BattleBounds area)
        {
            return new BattleAimResolution(BattleAimFailureReason.None, null, area);
        }

        internal static BattleAimResolution Rejected(BattleAimFailureReason reason)
        {
            return new BattleAimResolution(reason, null, null);
        }
    }
}
