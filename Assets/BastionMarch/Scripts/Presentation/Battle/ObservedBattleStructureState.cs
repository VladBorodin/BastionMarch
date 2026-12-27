using System;
using BastionMarch.Simulation.Combat;

namespace BastionMarch.Presentation.Battle
{
    public enum BattleStructureFreshness
    {
        Prebattle,
        CurrentAtSnapshot,
        LastKnown
    }

    /// <summary>Disclosed structural plan, not an actual BastionPresentationState.</summary>
    public sealed class ObservedBattleStructureState
    {
        public Guid ParticipantId { get; }
        public BattleIntelStructurePlan Plan { get; }
        public BattleIntelStructureSource Source { get; }
        public int? ObservedTurnNumber { get; }
        public int? ObservedActionPhase { get; }
        public long? StrategicObservationTick { get; }
        public BattleStructureFreshness Freshness { get; }

        internal ObservedBattleStructureState(BattleIntelStructureObservation observation,
            int referenceTurnNumber, int referenceActionPhase)
        {
            ParticipantId = observation.ParticipantId;
            Plan = observation.Plan;
            Source = observation.Source;
            ObservedTurnNumber = observation.ObservedTurnNumber;
            ObservedActionPhase = observation.ObservedActionPhase;
            StrategicObservationTick = observation.StrategicObservationTick;
            Freshness = !ObservedTurnNumber.HasValue
                ? BattleStructureFreshness.Prebattle
                : ObservedTurnNumber.Value == referenceTurnNumber && ObservedActionPhase.Value == referenceActionPhase
                    ? BattleStructureFreshness.CurrentAtSnapshot
                    : BattleStructureFreshness.LastKnown;
        }
    }
}
