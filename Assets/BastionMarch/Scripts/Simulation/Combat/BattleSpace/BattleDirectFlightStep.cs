using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One phase of an unobstructed direct flight, including terminal or failed steps.</summary>
    public sealed class BattleDirectFlightStep
    {
        public BattleFireExecutionRecord Launch { get; }
        // Null for a flight that already existed at the start of the phase.
        public BattleDirectFlightCreationStatus? CreationStatus { get; }
        public BattleDirectFlightAdvanceStatus? AdvanceStatus { get; }
        public BattleDirectProjectileFlight Before { get; }
        public BattleDirectProjectileFlight After { get; }
        public BattleDeliverySegment Segment { get; }
        public bool IsActive => AdvanceStatus == BattleDirectFlightAdvanceStatus.Advanced && !After.IsExhausted;

        private BattleDirectFlightStep(BattleFireExecutionRecord launch,
            BattleDirectFlightCreationStatus? creationStatus, BattleDirectFlightAdvanceStatus? advanceStatus,
            BattleDirectProjectileFlight before, BattleDirectProjectileFlight after,
            BattleDeliverySegment segment = null)
        {
            Launch = launch;
            CreationStatus = creationStatus;
            AdvanceStatus = advanceStatus;
            Before = before;
            After = after;
            if (advanceStatus == BattleDirectFlightAdvanceStatus.Advanced)
                Segment = segment ?? new BattleDeliverySegment(launch, before.Position, after.Position,
                    creationStatus == BattleDirectFlightCreationStatus.Created, before.PortExitHistory, before.RemainingImpact);
        }

        internal BattleDirectFlightStep WithSourceContacts(BattleSourceContactResult contacts)
        {
            if (Segment == null || contacts == null || !ReferenceEquals(contacts.Segment, Segment))
                throw new ArgumentException("Contacts must belong to this step's segment.", nameof(contacts));
            var after = After.WithPortExitHistory(contacts.PortExitHistoryAfter);
            return ReferenceEquals(after, After) ? this : new BattleDirectFlightStep(Launch, CreationStatus,
                AdvanceStatus, Before, after, Segment);
        }

        internal static BattleDirectFlightStep Start(BattleFireExecutionRecord launch)
        {
            var status = BattleDirectProjectileFlight.Create(launch, out var flight);
            if (status != BattleDirectFlightCreationStatus.Created)
                return new BattleDirectFlightStep(launch, status, null, null, null);

            return Advance(flight, status);
        }

        internal static BattleDirectFlightStep Advance(BattleDirectProjectileFlight flight,
            BattleDirectFlightCreationStatus? creationStatus = null)
        {
            var status = flight.Advance(out var next);
            return new BattleDirectFlightStep(flight.Launch, creationStatus, status, flight, next);
        }
    }
}
