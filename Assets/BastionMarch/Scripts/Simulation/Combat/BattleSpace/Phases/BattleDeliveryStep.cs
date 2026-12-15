using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    // Phase-local geometry and committed access history. No resource spending,
    // contact execution, clock advancement or retained mutable phase state.
    internal static class BattleDeliveryStep
    {
        internal static (BattleDirectFlightStep[] Flights, BattleInstantBeamStep[] Beams,
            BattleEnvelopeContactResult[] EnvelopeContacts, BattleDeliveryContactOrder[] ContactOrders) PrepareGeometry(
            BattleSpace pose, IReadOnlyList<BattleDirectProjectileFlight> activeDirectFlights,
            IReadOnlyList<BattleFireExecutionRecord> executions)
        {
            // Each existing flight gets one step. A supported committed group
            // expands into individual deliveries in index order, not new fire actions.
            // All use the recorded direction; no new random draws or resource costs.
            var flightSteps = activeDirectFlights.Select(item => BattleDirectFlightStep.Advance(item))
                .Concat(executions.Where(item => item.Spatial.DeliveryMode == WeaponDeliveryMode.DirectProjectile)
                    .SelectMany(item => BattleDeliveryImpactState.PhaseImpactIndices(item)
                        .Select(index => BattleDirectFlightStep.Start(item, index)))).ToArray();
            var beamSteps = executions.Where(item => item.Spatial.DeliveryMode == WeaponDeliveryMode.InstantBeam)
                .SelectMany(item => BattleDeliveryImpactState.PhaseImpactIndices(item)
                    .Select(index => BattleInstantBeamStep.Resolve(item, index))).ToArray();
            // Contact candidates only: use one post-movement, pre-roster-change geometry snapshot.
            // Arrivals enter after this phase; departures may complete a final movement.
            var envelopeContacts = flightSteps.Select(item => item.Segment)
                .Concat(beamSteps.Select(item => item.Segment))
                .Where(segment => segment != null)
                .Select(segment => BattleEnvelopeContactQuery.Assess(pose, segment)).ToArray();
            // Use the same segment, source classification and pre-roster-change pose.
            // Capture every order before applying any directed contact.
            var deliveryContactOrders = envelopeContacts.Select(item => BattleDeliveryContactOrderQuery.Assess(
                BattleDeliveryPathQuery.AssessFromEnvelope(pose, item))).ToArray();
            return (flightSteps, beamSteps, envelopeContacts, deliveryContactOrders);
        }

        // Retain only the last committed phase. Adjacent flight snapshots, not
        // order ids or group indices alone, identify the individual continuation.
        internal static BattleInteriorEntryAssessment[] CaptureInteriorEntries(BattleSpace pose,
            BattleDirectFlightStep[] flights, BattleInstantBeamStep[] beams,
            IReadOnlyList<BattleDirectFlightStep> lastDirectFlightSteps,
            IReadOnlyList<BattleInteriorEntryAssessment> lastInteriorEntryAssessments)
        {
            var previousSteps = lastDirectFlightSteps.Where(item => item.IsActive && item.ImpactResolution != null)
                .ToDictionary(item => item.After);
            var previousAssessments = lastInteriorEntryAssessments.ToLookup(item => item.Impact);
            var assessments = new List<BattleInteriorEntryAssessment>();

            void Capture(BattleDeliveryImpactResolution impact, BattleDirectFlightStep current = null)
            {
                if (impact?.DirectedComponents == null)
                    return;
                var segment = impact.Order.Geometry.Segment;
                BattleDirectFlightStep previous = null;
                if (current != null && !segment.IsLaunchSegment)
                    previousSteps.TryGetValue(current.Before, out previous);
                var history = previous == null ? Array.Empty<BattleInteriorEntryAssessment>() :
                    previousAssessments[previous.ImpactResolution].Where(item =>
                        item.Status == BattleInteriorEntryStatus.Assessed &&
                        (item.Entries.Count != 0 || item.Continuations.Count != 0)).ToArray();
                // Only bastions with committed structural contacts or prior
                // access need an interior geometry query. No arbitrary target.
                var ids = impact.DirectedComponents.Entries.Where(item => item.Armor != null)
                    .Select(item => item.Armor.ParticipantId)
                    .Concat(history.Select(item => item.Geometry.ParticipantId)).Distinct().OrderBy(id => id);
                foreach (var id in ids)
                {
                    if (!pose.TryGetParticipant(id, out var participant) || participant.Bastion == null)
                        continue;
                    var geometry = BattleInteriorVolumeQuery.Assess(participant, segment.Start, segment.End);
                    var prior = history.SingleOrDefault(item => item.Geometry.ParticipantId == id);
                    assessments.Add(prior == null ? BattleInteriorEntryQuery.Assess(geometry, impact) :
                        BattleInteriorEntryQuery.AssessContinuation(geometry, previous, current, prior));
                }
            }

            foreach (var flight in flights)
                Capture(flight.ImpactResolution, flight);
            foreach (var beam in beams)
                Capture(beam.ImpactResolution);
            return assessments.ToArray();
        }
    }
}
