using System;

namespace BastionMarch.Simulation.Combat
{
    public enum BattleIntelStructureSource
    {
        ScenarioDisclosure,
        TacticalScanner,
        Boarding,
        PrebattleReconnaissance
    }

    /// <summary>
    /// Side-scoped through BattleIntelSnapshot. A known plan can exist without
    /// a current spatial contact. Prebattle time is an explicitly independent
    /// strategic tick; it is never passed off as an executed battle phase.
    /// </summary>
    public sealed class BattleIntelStructureObservation
    {
        public Guid ParticipantId { get; }
        public BattleIntelStructurePlan Plan { get; }
        public BattleIntelStructureSource Source { get; }
        public int? ObservedTurnNumber { get; }
        public int? ObservedActionPhase { get; }
        public long? StrategicObservationTick { get; }

        private BattleIntelStructureObservation(Guid participantId, BattleIntelStructurePlan plan,
            BattleIntelStructureSource source, int? turn, int? phase, long? strategicTick)
        {
            if (participantId == Guid.Empty)
                throw new ArgumentException("Participant id cannot be empty.", nameof(participantId));
            ParticipantId = participantId;
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Source = source;
            ObservedTurnNumber = turn;
            ObservedActionPhase = phase;
            StrategicObservationTick = strategicTick;
        }

        public static BattleIntelStructureObservation FromBattle(Guid participantId, BattleIntelStructurePlan plan,
            BattleIntelStructureSource source, int observedTurnNumber, int observedActionPhase)
        {
            if (source != BattleIntelStructureSource.ScenarioDisclosure &&
                source != BattleIntelStructureSource.TacticalScanner && source != BattleIntelStructureSource.Boarding)
                throw new ArgumentOutOfRangeException(nameof(source));
            if (observedTurnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(observedTurnNumber));
            if (observedActionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(observedActionPhase));

            return new BattleIntelStructureObservation(participantId, plan, source,
                observedTurnNumber, observedActionPhase, null);
        }

        public static BattleIntelStructureObservation FromPrebattleReconnaissance(Guid participantId,
            BattleIntelStructurePlan plan, long strategicObservationTick)
        {
            if (strategicObservationTick < 0)
                throw new ArgumentOutOfRangeException(nameof(strategicObservationTick));

            return new BattleIntelStructureObservation(participantId, plan,
                BattleIntelStructureSource.PrebattleReconnaissance, null, null, strategicObservationTick);
        }
    }
}
