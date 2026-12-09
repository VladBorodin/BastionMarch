using System;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleInstantBeamStatus
    {
        Resolved,
        DeliveryProfileMissing,
        UnsupportedDeliveryMode,
        AimDirectionMissing,
        CoordinateOverflow
    }

    /// <summary>One instantaneous, unobstructed beam path in its launch phase.</summary>
    public sealed class BattleInstantBeamStep
    {
        public BattleFireExecutionRecord Launch { get; }
        public BattleInstantBeamStatus Status { get; }
        public BattleDeliverySegment Segment { get; }

        private BattleInstantBeamStep(BattleFireExecutionRecord launch, BattleInstantBeamStatus status,
            BattleDeliverySegment segment = null)
        {
            Launch = launch;
            Status = status;
            Segment = segment;
        }

        internal static BattleInstantBeamStep Resolve(BattleFireExecutionRecord launch)
        {
            if (launch == null)
                throw new ArgumentNullException(nameof(launch));

            var profile = launch.Action.DeliveryProfile;
            if (profile == null)
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.DeliveryProfileMissing);
            if (profile.Mode != WeaponDeliveryMode.InstantBeam)
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.UnsupportedDeliveryMode);
            if (launch.AimDirection == null)
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.AimDirectionMissing);

            var origin = launch.Spatial.LaunchPosition.Value;
            BattleDeliverySegment.GetDirectionComponents(launch.AimDirection.ActualDegrees, out var x, out var y);
            try
            {
                var end = BattleDeliverySegment.PositionAt(origin, x, y, profile.MaximumRange);
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.Resolved,
                    new BattleDeliverySegment(launch, origin, end, true));
            }
            catch (OverflowException)
            {
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.CoordinateOverflow);
            }
        }
    }
}
