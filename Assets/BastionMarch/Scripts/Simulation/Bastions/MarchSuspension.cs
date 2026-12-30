using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>Prototype hull heights in the same units as the surveyed route.
    /// The travel reserve protects the closest support on irregular ground.</summary>
    public static class MarchSuspension
    {
        public const decimal HatchClearance = 1.5m;

        public static decimal Stroke(MarchChassis type) => type switch
        {
            MarchChassis.Tracked => .44m,
            MarchChassis.Wheeled => .40m,
            MarchChassis.Walking => .82m,
            MarchChassis.Gravity => .78m,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        public static decimal Minimum(MarchChassis type) => type switch
        {
            MarchChassis.Tracked => 2.08m,
            MarchChassis.Wheeled => 2.28m,
            MarchChassis.Walking => 2.55m,
            MarchChassis.Gravity => 1.37m,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        public static decimal Height(MarchChassis type, bool moving) =>
            ConvoyMobility.Clearance(type) - (moving ? 0 : Stroke(type));

        public static decimal Drop(MarchChassis type, MarchPose pose, decimal rear, ConvoyRoute route)
        {
            if (route == ConvoyRoute.Rift && rear >= ConvoySurvey.BeginBoost && rear <= ConvoySurvey.EndBoost)
                return 0;
            // Keep a small margin for contact displaced horizontally by pitch.
            decimal free = ConvoyMobility.Clearance(type) - pose.SuspensionTravel - Math.Abs(pose.Grade);
            return Math.Clamp(free - Minimum(type), 0, Stroke(type));
        }
    }
}
