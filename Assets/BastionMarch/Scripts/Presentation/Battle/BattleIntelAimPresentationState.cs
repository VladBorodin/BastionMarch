using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Coordinates of an intended aim derived from disclosed intel alone.
    /// WorldIntent is a selected point/area, not evidence of a contact.
    /// Available coordinates do not imply visibility, fire permission or a hit.
    /// </summary>
    public sealed class BattleIntelAimPresentationState
    {
        public BattleIntelAimStatus Status { get; }
        public BattlePosition? BattlePoint { get; }
        public BattleBounds? BattleArea { get; }
        public ObservedBattleContactState Observation { get; }
        public bool HasCoordinates => BattlePoint.HasValue || BattleArea.HasValue;
        public int ReferenceTurnNumber { get; }
        public int ReferenceActionPhase { get; }

        internal BattleIntelAimPresentationState(BattleIntelAimEstimate estimate,
            ObservedBattleContactState observation, int referenceTurnNumber, int referenceActionPhase)
        {
            Status = estimate.Status;
            BattlePoint = estimate.BattlePoint;
            BattleArea = estimate.BattleArea;
            Observation = observation;
            ReferenceTurnNumber = referenceTurnNumber;
            ReferenceActionPhase = referenceActionPhase;
        }
    }
}
