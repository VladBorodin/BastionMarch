using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>Supported targeting intentions, independent of delivery and impact.</summary>
    [Flags]
    public enum WeaponAimModes
    {
        Point = 1,
        Area = 2,
        PointAndArea = Point | Area
    }
}
