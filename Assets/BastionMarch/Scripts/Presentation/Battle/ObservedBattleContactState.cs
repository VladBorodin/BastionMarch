using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    public enum BattleContactFreshness
    {
        CurrentAtSnapshot,
        LastKnown
    }

    /// <summary>
    /// A disclosed spatial observation, not an actual participant, its grid,
    /// its classification, or proof of continuing visibility. Freshness is
    /// relative to the intel snapshot's reference phase, not the live clock.
    /// </summary>
    public sealed class ObservedBattleContactState
    {
        public Guid ParticipantId { get; }
        public int Plane { get; }
        public BattlePosition ObservedPosition { get; }
        public decimal? ObservedWidth { get; }
        public decimal? ObservedHeight { get; }
        public BattleFacing? ObservedFacing { get; }
        public bool HasObservedGeometry => ObservedWidth.HasValue;
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }
        public BattleContactFreshness Freshness { get; }

        internal ObservedBattleContactState(BattleIntelContact contact, int referenceTurnNumber,
            int referenceActionPhase)
        {
            ParticipantId = contact.ParticipantId;
            Plane = contact.Plane;
            ObservedPosition = contact.ObservedPosition;
            ObservedWidth = contact.ObservedGeometry?.Width;
            ObservedHeight = contact.ObservedGeometry?.Height;
            ObservedFacing = contact.ObservedGeometry?.Facing;
            ObservedTurnNumber = contact.ObservedTurnNumber;
            ObservedActionPhase = contact.ObservedActionPhase;
            Freshness = ObservedTurnNumber == referenceTurnNumber && ObservedActionPhase == referenceActionPhase
                ? BattleContactFreshness.CurrentAtSnapshot
                : BattleContactFreshness.LastKnown;
        }
    }
}
