using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Only the disclosed semantic report, not a true delivery/impact result.
    /// An impact report does not imply penetration, damage or casualties.
    /// </summary>
    public enum BattleIntelCombatEventKind
    {
        Unclassified,
        LaunchObserved,
        ImpactObserved,
        DetonationObserved,
        ProtectionContactReported,
        InterceptionReported,
        DamageReported
    }

    /// <summary>
    /// A side-local event disclosure with stable report identity, separately
    /// recorded observation and optional disclosed occurrence phase. No
    /// authoritative launch, participant, module, damage or casualty data.
    /// </summary>
    public sealed class BattleIntelCombatEventObservation
    {
        public Guid EventId { get; }
        public BattleIntelCombatEventKind Kind { get; }
        public BattleIntelCombatLocation Location { get; }
        public int ObservedTurnNumber { get; }
        public int ObservedActionPhase { get; }
        public BattleIntelCombatSource Source { get; }
        public int? OccurredTurnNumber { get; }
        public int? OccurredActionPhase { get; }

        public BattleIntelCombatEventObservation(Guid eventId, BattleIntelCombatEventKind kind,
            BattleIntelCombatLocation location, int observedTurnNumber, int observedActionPhase,
            BattleIntelCombatSource source = BattleIntelCombatSource.Unspecified,
            int? occurredTurnNumber = null, int? occurredActionPhase = null)
        {
            if (eventId == Guid.Empty)
                throw new ArgumentException("Combat event report id cannot be empty.", nameof(eventId));
            if (!Enum.IsDefined(typeof(BattleIntelCombatEventKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (observedTurnNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(observedTurnNumber));
            if (observedActionPhase < 1)
                throw new ArgumentOutOfRangeException(nameof(observedActionPhase));
            if (!Enum.IsDefined(typeof(BattleIntelCombatSource), source))
                throw new ArgumentOutOfRangeException(nameof(source));
            if (occurredTurnNumber.HasValue != occurredActionPhase.HasValue)
                throw new ArgumentException("Occurrence turn and phase must both be disclosed or both be unknown.", nameof(occurredTurnNumber));
            if (occurredTurnNumber.HasValue)
            {
                if (occurredTurnNumber.Value < 1)
                    throw new ArgumentOutOfRangeException(nameof(occurredTurnNumber));
                if (occurredActionPhase.Value < 1)
                    throw new ArgumentOutOfRangeException(nameof(occurredActionPhase));
                if (occurredTurnNumber.Value > observedTurnNumber ||
                    (occurredTurnNumber.Value == observedTurnNumber && occurredActionPhase.Value > observedActionPhase))
                    throw new ArgumentException("Occurrence cannot be later than observation.", nameof(occurredTurnNumber));
            }

            EventId = eventId;
            Kind = kind;
            Location = location;
            ObservedTurnNumber = observedTurnNumber;
            ObservedActionPhase = observedActionPhase;
            Source = source;
            OccurredTurnNumber = occurredTurnNumber;
            OccurredActionPhase = occurredActionPhase;
        }
    }
}
