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

    /// <summary>One instantaneous beam proposal and its phase impact outcome.</summary>
    public sealed class BattleInstantBeamStep
    {
        public BattleFireExecutionRecord Launch { get; }
        public BattleInstantBeamStatus Status { get; }
        public BattleDeliverySegment Segment { get; }
        public BattleDeliveryImpactResolution ImpactResolution { get; }

        private BattleInstantBeamStep(BattleFireExecutionRecord launch, BattleInstantBeamStatus status,
            BattleDeliverySegment segment = null, BattleDeliveryImpactResolution impactResolution = null)
        {
            Launch = launch;
            Status = status;
            Segment = segment;
            ImpactResolution = impactResolution;
        }

        internal BattleInstantBeamStep WithImpactResolution(BattleDeliveryImpactResolution impact)
        {
            if (Segment == null || impact == null || !ReferenceEquals(impact.Order.Geometry.Segment, Segment))
                throw new ArgumentException("Impact must belong to this beam's segment.", nameof(impact));
            if (ImpactResolution != null)
                throw new InvalidOperationException("Beam impact was already assigned.");
            return new BattleInstantBeamStep(Launch, Status, Segment, impact);
        }

        internal static BattleInstantBeamStep Resolve(BattleFireExecutionRecord launch, int? individualIndex = null)
        {
            if (launch == null)
                throw new ArgumentNullException(nameof(launch));

            var profile = launch.Action.DeliveryProfile;
            if (profile == null)
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.DeliveryProfileMissing);
            if (profile.Mode != WeaponDeliveryMode.InstantBeam)
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.UnsupportedDeliveryMode);
            var direction = launch.AimDirectionFor(individualIndex);
            if (direction == null)
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.AimDirectionMissing);

            var origin = launch.Spatial.LaunchPosition.Value;
            BattleDeliverySegment.GetDirectionComponents(direction.ActualDegrees, out var x, out var y);
            try
            {
                var end = BattleDeliverySegment.PositionAt(origin, x, y, profile.MaximumRange);
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.Resolved,
                    new BattleDeliverySegment(launch, origin, end, true,
                        impactBefore: BattleDeliveryImpactState.FromLaunch(launch, individualIndex)));
            }
            catch (OverflowException)
            {
                return new BattleInstantBeamStep(launch, BattleInstantBeamStatus.CoordinateOverflow);
            }
        }
    }
}
