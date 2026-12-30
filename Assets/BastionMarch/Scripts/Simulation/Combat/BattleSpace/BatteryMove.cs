using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One committed linear sweep on the dry side of a quarry.
    /// Both speeds and coordinates are signed in world space.</summary>
    public readonly struct BatteryMove
    {
        public decimal From { get; }
        public decimal To { get; }
        public decimal Speed { get; }
        public decimal Travel => To-From;
        public MarchOrder Course { get; }
        public int Fuel { get; }
        public MarchRestriction Restriction { get; }

        internal BatteryMove(decimal start, decimal end, decimal speed, MarchOrder course, int fuel,
            MarchRestriction restriction)
        {
            From=start;
            To=end;
            Speed=speed;
            Course=course;
            Fuel=fuel;
            Restriction=restriction;
        }

        internal static BatteryMove Stationary(decimal center) =>
            new(center,center,0,MarchOrder.Hold,0,MarchRestriction.None);
    }

    public sealed partial class GunneryBattery
    {
        // 24 units for half of the vehicle and twelve for a safe shoulder.
        public const int StandOff = 36;
        private FirstMarchReadiness _stations;
        public BatteryMove Motion { get; private set; }
        public decimal Speed => Motion.Speed;
        public int Fuel => Equipment.FuelUnits;
        public decimal MinimumX => !Mobile ? Origin : East ? RangeIntel.GapEast+StandOff : StandOff;
        public decimal MaximumX => !Mobile ? Origin : East ? Extent-StandOff : RangeIntel.GapWest-StandOff;

        public BatteryMove PreviewMove(MarchOrder order)
        {
            if (order < MarchOrder.Hold || order > MarchOrder.Reverse)
                throw new ArgumentOutOfRangeException(nameof(order));
            if (!Mobile) return BatteryMove.Stationary(Center);

            const decimal brake = 2.4m;
            int sign = (East ? -1 : 1)*(order == MarchOrder.Reverse ? -1 : 1);
            bool going = order != MarchOrder.Hold;
            bool approach = order == MarchOrder.Forward;
            decimal room = sign > 0 ? MaximumX-Center : Center-MinimumX;
            MarchRestriction reason = !going ? MarchRestriction.None :
                room<=0 ? (approach ? MarchRestriction.Terrain : MarchRestriction.Boundary) :
                !_stations.HasFuel || Fuel<_stations.FuelPerPhase ? MarchRestriction.Fuel :
                !_stations.CanMarch ? MarchRestriction.Stations : MarchRestriction.None;
            decimal speed = Math.Abs(Speed);
            bool motor = going && reason==MarchRestriction.None && sign*Speed>=0;
            decimal next = Math.Sign(Speed)*Math.Max(0,speed-brake);

            if (motor)
            {
                decimal thrust = _stations.AvailableHorsePower*FirstMarchBattery.KilogramsPerHorsePower /
                    Equipment.LoadedMassKg;
                decimal limit = Layout.Crew.SlowOnly ? FirstMarchScenario.WithdrawalSpeed :
                    ConvoyMobility.Cruise(Equipment.Chassis)*(approach ? 1m : .56m);
                decimal target = Math.Min(limit, speed + Math.Max(.25m,1.12m*thrust));
                // Reserve the entire stopping distance. As in FirstMarch,
                // braking and reversing never happen in the same step.
                for (int n=0; n*brake<target; n++)
                    target = Math.Max(0, Math.Min(target,(room-speed/2)/(n+1)+brake*n/2));
                if (target<speed && target<limit) motor = false;
                next = sign*target;
            }

            decimal end = Center+(Speed+next)/2;
            if (end<=MinimumX+.000001m || end>=MaximumX-.000001m)
            {
                end = end<=MinimumX+.000001m ? MinimumX : MaximumX;
                next = 0;
                if (going && end!=Center) reason = end==(East ? MinimumX : MaximumX)
                    ? MarchRestriction.Terrain : MarchRestriction.Boundary;
            }
            return new BatteryMove(Center,end,next,order,motor && end!=Center ? _stations.FuelPerPhase : 0,reason);
        }

        internal void Move(BatteryMove step)
        {
            if (step.From!=Center || step.Fuel>0 && !Equipment.TryConsumeFuel(step.Fuel))
                throw new InvalidOperationException("Artillery movement lost its fuel reservation.");
            Center=step.To;
            Motion=step;
        }

        internal decimal Dispersion(decimal x, BatteryMove motion, RangeWeather weather)
        {
            decimal spread = GunneryRange.Spread(Center,x);
            if (!Mobile) return spread;
            decimal vibration = Math.Abs(motion.Travel)/ConvoyMobility.Cruise(Equipment.Chassis);
            var post = Equipment.TurretPost;
            decimal wear = 1m-(decimal)post.CurrentDurability/post.Definition.MaxDurability;
            return spread*GunneryWeather.Dispersion(weather)*(1m+vibration+wear);
        }
    }
}
