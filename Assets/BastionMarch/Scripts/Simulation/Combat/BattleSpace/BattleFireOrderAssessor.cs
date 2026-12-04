using System;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Resolves the firing origin and intended target from the same authoritative
    /// spatial snapshot. The launch point is explicitly placed inside the source
    /// module for this prototype. Real muzzle anchors are a future extension.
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
            try
            {
                BastionBattleGridMapping currentMapping = mapping.Rebind(space);
                if (!currentMapping.TryGetModuleLocalBounds(module.Id, out BattleBounds bounds))
                    return Reject(BattleFireOrderFailureReason.SourceModuleNotFound);

                if (!bounds.Contains(order.LocalLaunchPoint))
                    return Reject(BattleFireOrderFailureReason.LaunchPointOutsideModule);

                launchPosition = source.ToBattlePosition(order.LocalLaunchPoint);
            }
            catch (OverflowException)
            {
                return Reject(BattleFireOrderFailureReason.CoordinateOverflow);
            }
            catch (ArgumentException)
            {
                return Reject(BattleFireOrderFailureReason.SourceMappingInvalid);
            }

            BattleAimResolution aim = order.Target.Resolve(space);
            if (!aim.IsSuccess)
                return BattleFireOrderAssessment.Rejected(order, BattleFireOrderFailureReason.TargetUnresolved, aim);

            return BattleFireOrderAssessment.Approved(order, launchPosition, aim, mount);
        }
    }
}
