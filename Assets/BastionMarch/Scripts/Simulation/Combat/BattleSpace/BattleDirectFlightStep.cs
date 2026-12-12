using System;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>One direct-flight phase, retaining its proposed segment and
    /// separately the committed outcome, including terminal or failed steps.</summary>
    public sealed class BattleDirectFlightStep
    {
        public BattleFireExecutionRecord Launch { get; }
        // Null for a flight that already existed at the start of the phase.
        public BattleDirectFlightCreationStatus? CreationStatus { get; }
        public BattleDirectFlightAdvanceStatus? AdvanceStatus { get; }
        public BattleDirectProjectileFlight Before { get; }
        public BattleDirectProjectileFlight After { get; }
        public BattleDeliverySegment Segment { get; }
        // Segment retains the proposed geometry. After is clipped only when a
        // terminal point is resolved; check After.HasResolvedPosition otherwise.
        public BattleDeliveryImpactResolution ImpactResolution { get; }
        public bool IsActive => AdvanceStatus == BattleDirectFlightAdvanceStatus.Advanced && !After.IsExhausted &&
            ImpactResolution?.EndsFlight != true;

        private BattleDirectFlightStep(BattleFireExecutionRecord launch,
            BattleDirectFlightCreationStatus? creationStatus, BattleDirectFlightAdvanceStatus? advanceStatus,
            BattleDirectProjectileFlight before, BattleDirectProjectileFlight after,
            BattleDeliverySegment segment = null, BattleDeliveryImpactResolution impactResolution = null)
        {
            Launch = launch;
            CreationStatus = creationStatus;
            AdvanceStatus = advanceStatus;
            Before = before;
            After = after;
            ImpactResolution = impactResolution;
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
                AdvanceStatus, Before, after, Segment, ImpactResolution);
        }

        internal BattleDirectFlightStep WithImpactResolution(BattleDeliveryImpactResolution impact)
        {
            if (Segment == null || impact == null || !ReferenceEquals(impact.Order.Geometry.Segment, Segment))
                throw new ArgumentException("Impact must belong to this step's segment.", nameof(impact));
            if (ImpactResolution != null)
                throw new InvalidOperationException("Step impact was already assigned.");
            var after = After;
            var path = impact.DirectedComponents;
            if (path != null)
            {
                // All unspent components survive independently. A released
                // payload is consumed; a terminal unspent payload is diagnostic.
                after = after.WithRemainingImpact(path.RemainingKineticUnits,
                    impact.RemainingExplosiveUnits.Value, path.RemainingThermalUnits);
            }
            if (impact.EndsFlight)
                after = after.WithTerminalImpact(Before, impact);
            return new BattleDirectFlightStep(Launch, CreationStatus, AdvanceStatus, Before, after, Segment, impact);
        }

        internal static BattleDirectFlightStep Start(BattleFireExecutionRecord launch, int? individualIndex = null)
        {
            var status = BattleDirectProjectileFlight.Create(launch, individualIndex, out var flight);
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
