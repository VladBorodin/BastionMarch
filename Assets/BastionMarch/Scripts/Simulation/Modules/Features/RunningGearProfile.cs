using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Modules.Features
{
    // Design properties only. A road-speed class is not a phase movement limit.
    // Preserve the existing enum values for saved profiles.
    public enum RoadSpeedClass { Unspecified, Slow, Fast, Intermediate }
    public enum TerrainCapability { Limited, Standard, Enhanced }

    /// <summary>A drive occupies one or two internal cells and powers one external assembly.</summary>
    public sealed class RunningGearProfile
    {
        public static readonly RunningGearProfile Tracked = new RunningGearProfile(
            BastionExteriorAttachmentKind.TrackedRunningGear, 1, RoadSpeedClass.Slow, TerrainCapability.Standard);

        public static readonly RunningGearProfile Wheeled = new RunningGearProfile(
            BastionExteriorAttachmentKind.WheeledRunningGear, 1, RoadSpeedClass.Fast, TerrainCapability.Limited);

        public static readonly RunningGearProfile Walking = new RunningGearProfile(
            BastionExteriorAttachmentKind.WalkingRunningGear, 2, RoadSpeedClass.Intermediate, TerrainCapability.Enhanced);

        public static readonly RunningGearProfile Gravity = new RunningGearProfile(
            BastionExteriorAttachmentKind.GravityRunningGear, 2, RoadSpeedClass.Unspecified, TerrainCapability.Enhanced);

        public BastionExteriorAttachmentKind Kind { get; }
        public GridSize DriveSize { get; }
        public RoadSpeedClass RoadSpeed { get; }
        public TerrainCapability Terrain { get; }

        private RunningGearProfile(BastionExteriorAttachmentKind kind, int cells,
            RoadSpeedClass roadSpeed, TerrainCapability terrain)
        {
            Kind = kind;
            DriveSize = new GridSize(cells, 1);
            RoadSpeed = roadSpeed;
            Terrain = terrain;
        }
    }
}
