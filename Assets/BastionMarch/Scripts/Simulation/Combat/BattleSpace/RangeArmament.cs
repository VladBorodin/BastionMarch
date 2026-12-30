using System;

namespace BastionMarch.Simulation.Combat
{
    // One interchangeable shell payload on the roof gun. The close-range
    // test mount shares the crew but has its own belt and capacitor.
    public enum RangeWeapon
    {
        Standard, Piercing, HighExplosive, Incendiary, Laser, ContinuousLaser, Plasma, MachineGun
    }

    public static class RangeArmament
    {
        public const decimal AxisX=40.5m, AxisY=7.65m, Barrel=5.4m;
        public const int Capacity=120, Cooling=12, Recharge=10;
        public const int Burst=6, Belt=72;
        public const decimal PlasmaSpeed=360;
        public static bool Direct(RangeWeapon weapon) => weapon>=RangeWeapon.Laser;

        public static int Reach(RangeWeapon weapon) => weapon switch
        {
            RangeWeapon.Laser or RangeWeapon.ContinuousLaser => 950,
            RangeWeapon.Plasma => 800,
            RangeWeapon.MachineGun => 670,
            >=RangeWeapon.Standard and <=RangeWeapon.Incendiary => GunneryRange.MobileLength,
            _ => throw new ArgumentOutOfRangeException(nameof(weapon))
        };

        public static int Cost(RangeWeapon weapon) => weapon switch
        {
            RangeWeapon.Laser => 30,
            RangeWeapon.ContinuousLaser => 25,
            RangeWeapon.Plasma => 30,
            _ => 0
        };

        public static int Heat(RangeWeapon weapon) => weapon switch
        {
            RangeWeapon.Laser => 36,
            RangeWeapon.ContinuousLaser => 27,
            RangeWeapon.Plasma => 48,
            RangeWeapon.MachineGun => 18,
            _ => 0
        };
    }
}
