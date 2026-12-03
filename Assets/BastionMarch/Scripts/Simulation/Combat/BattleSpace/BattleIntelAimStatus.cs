namespace BastionMarch.Simulation.Combat
{
    public enum BattleIntelAimStatus
    {
        UnknownContact,
        GeometryUnknown,
        PointOutsideKnownEnvelope,
        CoordinateOverflow,
        WorldIntent,
        CurrentObservation,
        LastKnownObservation
    }
}
