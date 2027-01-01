namespace BastionMarch.Simulation.Combat
{
    /// <summary>Equipment selected at the battery for one complete patrol sortie.</summary>
    public enum EngineerMission
    {
        Scout,
        BridgeLayer,
        Foot,
        Carrier
    }

    internal static class EngineerMissionRules
    {
        internal static decimal Speed(this EngineerMission mission, bool tactical = false) => tactical ? mission switch
        {
            EngineerMission.Foot => 2.4m,
            EngineerMission.BridgeLayer => 15m,
            EngineerMission.Carrier => 17m,
            _ => 23m
        } : mission switch
        {
            EngineerMission.Foot => 3m,
            EngineerMission.Carrier => 75m,
            _ => RangeIntel.PatrolSpeed
        };

        // Human teams fit each of the same three deck sections in two phases.
        internal static int RequiredWork(this EngineerMission mission) => mission switch
        {
            EngineerMission.Scout => 0,
            EngineerMission.BridgeLayer => RangeIntel.BridgePhases,
            _ => 2 * RangeIntel.BridgePhases
        };
    }
}
