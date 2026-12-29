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
        public int? Plane { get; }

        private BattleAimResolution(BattleAimFailureReason failureReason, BattlePosition? point, BattleBounds? area, int? plane)
        {
            FailureReason = failureReason;
            BattlePoint = point;
            BattleArea = area;
            Plane = plane;
        }

        internal static BattleAimResolution AtPoint(BattlePosition point, int plane)
        {
            return new BattleAimResolution(BattleAimFailureReason.None, point, null, plane);
        }

        internal static BattleAimResolution AtArea(BattleBounds area, int plane)
        {
            return new BattleAimResolution(BattleAimFailureReason.None, null, area, plane);
        }

        internal static BattleAimResolution Rejected(BattleAimFailureReason reason)
        {
            return new BattleAimResolution(reason, null, null, null);
        }
    }
}
