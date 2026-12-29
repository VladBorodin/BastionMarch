using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    /// <summary>
    /// Disclosed suspected region, with no participant identity, observed
    /// center, silhouette, or internal state. Its age is relative to the
    /// intel snapshot; current does not mean exact or confirmed.
    /// </summary>
    public sealed class ObservedBattleAreaState
    {
        public Guid AreaId { get; }
        public int Plane { get; }
        public BattleBounds Bounds { get; }
        public BattleIntelAreaSource Source { get; }
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }
        public BattleContactFreshness Freshness { get; }

        internal ObservedBattleAreaState(BattleIntelAreaObservation area, int referenceTurnNumber,
            int referenceActionPhase)
        {
            AreaId = area.AreaId;
            Plane = area.Plane;
            Bounds = area.Bounds;
            Source = area.Source;
            ObservedTurnNumber = area.ObservedTurnNumber;
            ObservedActionPhase = area.ObservedActionPhase;
            Freshness = ObservedTurnNumber == referenceTurnNumber && ObservedActionPhase == referenceActionPhase
                ? BattleContactFreshness.CurrentAtSnapshot
                : BattleContactFreshness.LastKnown;
        }
    }
}
