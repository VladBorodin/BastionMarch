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
        public string WeaponTypeId { get; }
        public WeaponDeliveryMode? DeliveryMode { get; }

        private BattleFireOrderAssessment(BattleFireOrder order, BattleFireOrderFailureReason failureReason,
            BattlePosition? launchPosition, BattleAimResolution resolvedAim, string weaponTypeId, WeaponDeliveryMode? deliveryMode)
        {
            Order = order;
            FailureReason = failureReason;
            LaunchPosition = launchPosition;
            ResolvedAim = resolvedAim;
            WeaponTypeId = weaponTypeId;
            DeliveryMode = deliveryMode;
        }

        internal static BattleFireOrderAssessment Approved(BattleFireOrder order, BattlePosition launchPosition,
            BattleAimResolution aim, WeaponMountState mount)
        {
            return new BattleFireOrderAssessment(order, BattleFireOrderFailureReason.None, launchPosition, aim,
                mount.Definition.WeaponTypeId, mount.Definition.DeliveryMode);
        }

        internal static BattleFireOrderAssessment Rejected(BattleFireOrder order, BattleFireOrderFailureReason reason,
            BattleAimResolution aim = null)
        {
            return new BattleFireOrderAssessment(order, reason, null, aim, null, null);
        }
    }
}
