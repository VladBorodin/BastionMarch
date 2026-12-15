using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Read-only spatial preflight. Success does not imply readiness, resources,
    /// tactical legality or a shot. The resolved points are frozen values.
    /// </summary>
    public sealed class BattleFireOrderAssessment
    {
        public BattleFireOrder Order { get; }
        public BattleFireOrderFailureReason FailureReason { get; }
        public bool IsSuccess => FailureReason == BattleFireOrderFailureReason.None;
        public BattlePosition? LaunchPosition { get; }
        public BattleAimResolution ResolvedAim { get; }

        // The exact nominal point used for tactical reachability. For an area,
        // this is the nearest point selected during assessment, not an impact.
        // Null for a rejected assessment.
        public BattlePosition? NominalAimPoint { get; }
        public string WeaponTypeId { get; }
        public WeaponDeliveryMode? DeliveryMode { get; }
        // Captured at spatial approval; a later projectile step must not
        // resolve a different installed port or attachment as its origin.
        public BastionWeaponExteriorConnection LaunchConnection { get; }

        private BattleFireOrderAssessment(BattleFireOrder order, BattleFireOrderFailureReason failureReason,
            BattlePosition? launchPosition, BattleAimResolution resolvedAim, string weaponTypeId,
            WeaponDeliveryMode? deliveryMode, BattlePosition? nominalAimPoint,
            BastionWeaponExteriorConnection launchConnection = null)
        {
            Order = order;
            FailureReason = failureReason;
            LaunchPosition = launchPosition;
            ResolvedAim = resolvedAim;
            NominalAimPoint = nominalAimPoint;
            WeaponTypeId = weaponTypeId;
            DeliveryMode = deliveryMode;
            LaunchConnection = launchConnection;
        }

        // The preflight must retain the live link until execution. Only the
        // committed history detaches it; the other order values are immutable.
        internal BattleFireOrderAssessment CaptureHistory()
        {
            var resources = Order.Resources;
            if (resources.CapacitorLink == null)
                return this;

            var recordedResources = new Resources.WeaponActionResourceRequest(
                resources.RequestId, resources.WeaponModuleId, resources.MountKey,
                resources.RequestedRounds, resources.CapacitorLink.CaptureHistory(), resources.BrigadeId);
            var recordedOrder = new BattleFireOrder(Order.SourceParticipantId, recordedResources,
                Order.Target, Order.TurnNumber, Order.ActionPhase, Order.LocalLaunchPoint);
            return new BattleFireOrderAssessment(recordedOrder, FailureReason, LaunchPosition,
                ResolvedAim, WeaponTypeId, DeliveryMode, NominalAimPoint, LaunchConnection);
        }

        internal static BattleFireOrderAssessment Approved(BattleFireOrder order, BattlePosition launchPosition,
            BattleAimResolution aim, WeaponMountState mount, BattlePosition nominalAimPoint,
            BastionWeaponExteriorConnection launchConnection = null)
        {
            return new BattleFireOrderAssessment(order, BattleFireOrderFailureReason.None, launchPosition, aim,
                mount.Definition.WeaponTypeId, mount.Definition.DeliveryMode, nominalAimPoint, launchConnection);
        }

        internal static BattleFireOrderAssessment Rejected(BattleFireOrder order, BattleFireOrderFailureReason reason,
            BattleAimResolution aim = null)
        {
            return new BattleFireOrderAssessment(order, reason, null, aim, null, null, null);
        }
    }
}
