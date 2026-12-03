namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Spatial estimate from disclosed observations only, not a trajectory or hit prediction.
    /// Success means that coordinates are available, not that the intended attack is possible.
    /// </summary>
    public sealed class BattleIntelAimEstimate
    {
        public BattleIntelAimStatus Status { get; }
        public BattlePosition? BattlePoint { get; }
        public BattleBounds? BattleArea { get; }
        public BattleIntelContact Observation { get; }
        public bool IsSuccess => Status == BattleIntelAimStatus.WorldIntent ||
            Status == BattleIntelAimStatus.CurrentObservation || Status == BattleIntelAimStatus.LastKnownObservation;

        internal BattleIntelAimEstimate(BattleIntelAimStatus status, BattlePosition? point = null,
            BattleBounds? area = null, BattleIntelContact observation = null)
        {
            Status = status;
            BattlePoint = point;
            BattleArea = area;
            Observation = observation;
        }
    }
}
