using System;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Battle-level intention for one weapon action in a specified phase.
    /// Not a local ITurnOrder and not a reservation or authorization to fire.
    /// The resource request supplies the identity of the action and its crew.
    /// </summary>
    public sealed class BattleFireOrder
    {
        public Guid SourceParticipantId { get; }
        public WeaponActionResourceRequest Resources { get; }
        public Guid OrderId => Resources.RequestId;
        public BattleAimTarget Target { get; }
        public int TurnNumber { get; }
        public int ActionPhase { get; }
        public BattlePosition LocalLaunchPoint { get; }

        public BattleFireOrder(Guid sourceParticipantId, WeaponActionResourceRequest resources,
            BattleAimTarget target, int turnNumber, int actionPhase, BattlePosition localLaunchPoint)
        {
            if (sourceParticipantId == Guid.Empty)
                throw new ArgumentException("Source participant id cannot be empty.", nameof(sourceParticipantId));

            Resources = resources ?? throw new ArgumentNullException(nameof(resources));
            Target = target ?? throw new ArgumentNullException(nameof(target));

            if (turnNumber <= 0)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));

            if (actionPhase <= 0)
                throw new ArgumentOutOfRangeException(nameof(actionPhase));

            SourceParticipantId = sourceParticipantId;
            TurnNumber = turnNumber;
            ActionPhase = actionPhase;
            LocalLaunchPoint = localLaunchPoint;
        }
    }
}
