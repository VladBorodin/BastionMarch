using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Resolves the firing origin and intended target from the same authoritative
    /// spatial snapshot. Configured weapons use their structural launch anchors;
    /// legacy weapons retain the explicit module-local intention point.
    /// No readiness, crew, resource or impact mutations are performed here.
    /// </summary>
    public static class BattleFireOrderAssessor
    {
        public static BattleFireOrderAssessment Assess(BattleSpace space, BattleTimeSnapshot time,
            BattleFireOrder order, BastionBattleGridMapping mapping)
        {
            if (space == null)
                throw new ArgumentNullException(nameof(space));

            if (time == null)
                throw new ArgumentNullException(nameof(time));

            if (order == null)
                throw new ArgumentNullException(nameof(order));

            if (mapping == null)
                throw new ArgumentNullException(nameof(mapping));

            BattleFireOrderAssessment Reject(BattleFireOrderFailureReason reason)
            {
                return BattleFireOrderAssessment.Rejected(order, reason);
            }

            if (time.Stage != TurnStage.ActionResolution || time.TurnNumber != order.TurnNumber ||
                time.CurrentActionPhase != order.ActionPhase)
                return Reject(BattleFireOrderFailureReason.WrongPhase);

            if (!space.TryGetParticipant(order.SourceParticipantId, out BattleParticipant source))
                return Reject(BattleFireOrderFailureReason.SourceParticipantNotFound);

            if (source.Bastion == null)
                return Reject(BattleFireOrderFailureReason.SourceNotBastion);

            if (!source.HasGeometry)
                return Reject(BattleFireOrderFailureReason.SourceGeometryMissing);

            if (mapping.Participant.Id != source.Id || !ReferenceEquals(mapping.Participant.Bastion, source.Bastion) ||
                mapping.Participant.SideId != source.SideId)
                return Reject(BattleFireOrderFailureReason.SourceMappingMismatch);

            if (!source.Bastion.TryGetModule(order.Resources.WeaponModuleId, out var module))
                return Reject(BattleFireOrderFailureReason.SourceModuleNotFound);

            if (!module.TryGetWeaponMount(order.Resources.MountKey, out WeaponMountState mount))
                return Reject(BattleFireOrderFailureReason.MountNotFound);

            BattlePosition launchPosition;
            BattleWeaponLaunchPositionResult configuredLaunch = null;
            try
            {
                BastionBattleGridMapping currentMapping = mapping.Rebind(space);
                if (!currentMapping.TryGetModuleLocalBounds(module.Id, out BattleBounds bounds))
                    return Reject(BattleFireOrderFailureReason.SourceModuleNotFound);

                if (HasConfiguredExteriorSocket(module, order.Resources.MountKey))
                {
                    // The new geometry maps the whole grid to the envelope.
                    // Do not mix it with an offset or partially scaled legacy grid.
                    if (currentMapping.LocalGridBounds.Min != default(BattlePosition) ||
                        currentMapping.LocalGridBounds.Max != new BattlePosition(source.Geometry.Width, source.Geometry.Height))
                        return Reject(BattleFireOrderFailureReason.SourceMappingInvalid);

                    configuredLaunch = BattleWeaponLaunchPositionQuery.Assess(source, module.Id, order.Resources.MountKey);
                    if (configuredLaunch.Status == BattleWeaponLaunchPositionStatus.ConnectionUnavailable)
                        return Reject(BattleFireOrderFailureReason.WeaponExteriorConnectionUnavailable);
                    if (configuredLaunch.Status != BattleWeaponLaunchPositionStatus.Resolved)
                        return Reject(BattleFireOrderFailureReason.WeaponLaunchAnchorUnavailable);
                    launchPosition = configuredLaunch.Position.Value;
                }
                else
                {
                    if (!bounds.Contains(order.LocalLaunchPoint))
                        return Reject(BattleFireOrderFailureReason.LaunchPointOutsideModule);
                    launchPosition = source.ToBattlePosition(order.LocalLaunchPoint);
                }
            }
            catch (OverflowException)
            {
                return Reject(BattleFireOrderFailureReason.CoordinateOverflow);
            }
            catch (ArgumentException)
            {
                return Reject(BattleFireOrderFailureReason.SourceMappingInvalid);
            }

            if (!mount.Definition.SupportsAimKind(order.Target.Kind))
                return Reject(BattleFireOrderFailureReason.UnsupportedAimKind);

            BattleAimResolution aim = order.Target.Resolve(space);
            if (!aim.IsSuccess)
                return BattleFireOrderAssessment.Rejected(order, BattleFireOrderFailureReason.TargetUnresolved, aim);

            BattlePosition point = BattleAimGeometry.SelectNominalPoint(launchPosition, aim.BattlePoint, aim.BattleArea);
            WeaponDeliveryProfile delivery = ResolveAvailableDelivery(mount, order);
            if (delivery != null && launchPosition.DistanceTo(point) > (double)delivery.MaximumRange)
                return BattleFireOrderAssessment.Rejected(order, BattleFireOrderFailureReason.TargetOutOfRange, aim);

            var sector = mount.Definition.AimSector;
            if (sector != null && !sector.ContainsDirection(launchPosition, point, source.Geometry.Facing))
                return BattleFireOrderAssessment.Rejected(order, BattleFireOrderFailureReason.TargetOutsideAimSector, aim);

            if (configuredLaunch != null)
            {
                var failure = AssessConfiguredPath(source, module.Id, mount.Definition.DeliveryMode,
                    configuredLaunch, launchPosition, point);
                if (failure != BattleFireOrderFailureReason.None)
                    return BattleFireOrderAssessment.Rejected(order, failure, aim);
            }

            return BattleFireOrderAssessment.Approved(order, launchPosition, aim, mount, point,
                configuredLaunch?.Connection);
        }

        internal static bool HasConfiguredExteriorSocket(ModuleInstance module, string mountKey) =>
            module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>()
                .Any(socket => string.Equals(socket.WeaponMountKey, mountKey, StringComparison.Ordinal));

        private static BattleFireOrderFailureReason AssessConfiguredPath(BattleParticipant source, Guid moduleId,
            WeaponDeliveryMode mode, BattleWeaponLaunchPositionResult launch, BattlePosition start, BattlePosition end)
        {
            // A straight nominal segment is not a ballistic or guided path.
            if (mode != WeaponDeliveryMode.DirectProjectile && mode != WeaponDeliveryMode.InstantBeam)
                return BattleFireOrderFailureReason.WeaponPathUnsupported;
            try
            {
                var connection = launch.Connection;
                // Geometry alone does not certify that the port cover is open.
                // Preserve legacy unconfigured ports; explicit closed covers
                // reject the order through the existing recoverable path failure.
                if (connection.Opening != null &&
                    source.Bastion.TryGetExteriorOpeningProtection(connection.Opening.Id, out var protection) &&
                    protection.Status == BastionExteriorOpeningProtectionStatus.Closed)
                    return BattleFireOrderFailureReason.WeaponPathObstructed;

                bool clear = connection.Opening != null
                    ? BattleWeaponPortPathQuery.Assess(source, moduleId, connection.Opening.Id, start, end) ==
                        BattleWeaponPortPathStatus.ClearGeometry
                    : BattleExteriorWeaponPathQuery.Assess(source, moduleId, connection.Attachment.Id, start, end) ==
                        BattleExteriorWeaponPathStatus.ClearGeometry;
                return clear ? BattleFireOrderFailureReason.None : BattleFireOrderFailureReason.WeaponPathObstructed;
            }
            catch (ArithmeticException)
            {
                return BattleFireOrderFailureReason.WeaponPathGeometryInvalid;
            }
            catch (ArgumentException)
            {
                return BattleFireOrderFailureReason.WeaponPathGeometryInvalid;
            }
        }

        private static WeaponDeliveryProfile ResolveAvailableDelivery(WeaponMountState mount, BattleFireOrder order)
        {
            var magazine = mount.Magazine;
            if (magazine == null)
                return mount.Definition.DeliveryProfile;

            int rounds = order.Resources.RequestedRounds ?? magazine.Definition.DefaultRoundsPerAction;
            // Leave unavailable or incompatible ammunition to resource readiness.
            if (!magazine.CanSupplyRounds(rounds))
                return null;

            var profile = magazine.InstalledPackage.Ammunition.DeliveryProfile;
            if (profile != null && profile.Mode != mount.Definition.DeliveryMode)
                return null;

            return profile ?? mount.Definition.DeliveryProfile;
        }

    }
}
