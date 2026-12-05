using System;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One committed firing action and its frozen launch geometry. No impact is implied.</summary>
    public sealed class BattleFireExecutionRecord
    {
        public BattleFireOrderAssessment Spatial { get; }
        public WeaponActionExecutionRecord Action { get; }
        public Guid SourceParticipantId => Spatial.Order.SourceParticipantId;
        public Guid OrderId => Action.RequestId;

        internal BattleFireExecutionRecord(BattleFireOrderAssessment spatial, WeaponActionExecutionRecord action)
        {
            if (spatial == null || !spatial.IsSuccess || action == null || spatial.Order.OrderId != action.RequestId ||
                spatial.Order.TurnNumber != action.TurnNumber || spatial.Order.ActionPhase != action.ActionPhase ||
                spatial.Order.Resources.WeaponModuleId != action.WeaponModuleId || spatial.Order.Resources.MountKey != action.MountKey ||
                spatial.Order.Resources.BrigadeId != action.BrigadeId)
                throw new InvalidOperationException("Fire execution does not match the prepared intention.");

            Spatial = spatial;
            Action = action;
        }
    }
}
