using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Simulation.Combat
{
    // Phase-local geometry and one ordered delivery pass under coordinator authority.
    // No clock advancement, publication or retained mutable phase state.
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

        internal sealed class Result
        {
            internal BattleDirectFlightStep[] Flights { get; }
            internal BattleInstantBeamStep[] Beams { get; }
            internal BattleEnvelopeContactResult[] EnvelopeContacts { get; }
            internal BattleDeliveryContactOrder[] ContactOrders { get; }
            internal BattleDeliveryImpactResolution[] ImpactResolutions { get; }
            internal BattleAreaEffectGeometry[] AreaEffectGeometries { get; }
            internal BattleAreaPropagationPlan[] AreaPropagationPlans { get; }
            internal BattleAreaProtectionResolution[] AreaProtectionResolutions { get; }
            internal BattleInteriorEntryAssessment[] InteriorEntries { get; }
            internal BattleInteriorAreaPlan[] InteriorAreaPlans { get; }
            internal BattleInteriorAreaProtectionResolution[] InteriorAreaProtectionResolutions { get; }
            internal BattleTerminalBeamModuleEffectResolution[] TerminalBeamModuleEffects { get; }

            internal Result(
                BattleDirectFlightStep[] flightSteps,
                BattleInstantBeamStep[] beamSteps,
                BattleEnvelopeContactResult[] envelopeContacts,
                BattleDeliveryContactOrder[] deliveryContactOrders,
                BattleDeliveryImpactResolution[] impactResolutions,
                BattleAreaEffectGeometry[] areaEffectGeometries,
                BattleAreaPropagationPlan[] areaPropagationPlans,
                BattleAreaProtectionResolution[] areaProtectionResolutions,
                BattleInteriorEntryAssessment[] interiorEntries,
                BattleInteriorAreaPlan[] interiorAreaPlans,
                BattleInteriorAreaProtectionResolution[] interiorAreaProtectionResolutions,
                BattleTerminalBeamModuleEffectResolution[] terminalBeamModuleEffects)
            {
                Flights = flightSteps;
                Beams = beamSteps;
                EnvelopeContacts = envelopeContacts;
                ContactOrders = deliveryContactOrders;
                ImpactResolutions = impactResolutions;
                AreaEffectGeometries = areaEffectGeometries;
                AreaPropagationPlans = areaPropagationPlans;
                AreaProtectionResolutions = areaProtectionResolutions;
                InteriorEntries = interiorEntries;
                InteriorAreaPlans = interiorAreaPlans;
                InteriorAreaProtectionResolutions = interiorAreaProtectionResolutions;
                TerminalBeamModuleEffects = terminalBeamModuleEffects;
            }
        }

        // Called once by the committing coordinator, after geometry and budgets
        // have been captured. No clock changes or publication happen here.
        internal static Result Resolve(BattleSpace pose, BattleTimeSnapshot expectedTime,
            (BattleDirectFlightStep[] Flights, BattleInstantBeamStep[] Beams,
                BattleEnvelopeContactResult[] EnvelopeContacts, BattleDeliveryContactOrder[] ContactOrders) geometry,
            IReadOnlyDictionary<Guid, PhaseGridEnergyBudget> impactBudgets,
            DirectedContactTraversal traversal,
            Func<BattleAreaPropagationPlan, BattleAreaProtectionResolution> resolveAreaProtection,
            Action<BattleParticipant, IEnumerable<CrewBrigadeInjuryAssessment>> commitCrewInjuries,
            IReadOnlyList<BattleDirectFlightStep> lastDirectFlightSteps,
            IReadOnlyList<BattleInteriorEntryAssessment> lastInteriorEntryAssessments)
        {
            var (flightSteps, beamSteps, envelopeContacts, deliveryContactOrders) = geometry;
            // Stable existing flight/new flight/beam order; all launches are
            // already committed. No additional clock step or hidden initiative.
            var impactResolutions = deliveryContactOrders.Select(order =>
                traversal.ResolveDeliveryImpact(expectedTime, pose, impactBudgets, order)).ToArray();
            var interiorAreaPlans = impactResolutions.Where(item => item.InteriorPayloadRelease != null)
                .Select(item => BattleInteriorAreaPlanQuery.Assess(pose, item.InteriorPayloadRelease)).ToArray();
            // Capture released areas against the same post-movement, pre-roster pose.
            // Geometry only: no extra protection consumption or time step.
            var areaEffectGeometries = impactResolutions.Where(item => item.ReleasedAreaEffect != null)
                .Select(item => BattleAreaGeometryQuery.Assess(pose, item.ReleasedAreaEffect)).ToArray();
            // Plan the independent area budget and candidate paths once in the same pose.
            var areaPropagationPlans = areaEffectGeometries.Select(item =>
                BattleAreaPropagationQuery.AssessCaptured(pose, item)).ToArray();
            // Resolve independent area shares after directed impacts, before recovery.
            var areaProtectionResolutions = areaPropagationPlans.Select(item =>
                resolveAreaProtection(item)).ToArray();
            // Interior shares are resolved once, after directed and external area
            // contacts, against the same pose and before local phase completion.
            var interiorAreaProtectionResolutions = interiorAreaPlans.Select(item =>
                BattleInteriorAreaProtectionResolver.Resolve(pose, item, commitCrewInjuries)).ToArray();
            var impactsBySegment = impactResolutions.ToDictionary(item => item.Order.Geometry.Segment);
            var contactsBySegment = envelopeContacts.ToDictionary(item => item.Segment);
            flightSteps = flightSteps.Select(item =>
            {
                if (item.Segment == null)
                    return item;
                var impact = impactsBySegment[item.Segment];
                // A terminal proposal does not authorize launch history past
                // the last committed contact. Its segment remains diagnostic.
                var classified = impact.EndsFlight ? item :
                    item.WithSourceContacts(contactsBySegment[item.Segment].SourceContacts);
                return classified.WithImpactResolution(impact);
            }).ToArray();
            beamSteps = beamSteps.Select(item => item.Segment == null ? item :
                item.WithImpactResolution(impactsBySegment[item.Segment])).ToArray();
            // Project access from the committed contacts in the same pose.
            var interiorEntries = CaptureInteriorEntries(pose, flightSteps, beamSteps,
                lastDirectFlightSteps, lastInteriorEntryAssessments);
            var terminalBeamModuleEffects = BattleTerminalBeamModuleEffectResolver.Resolve(
                pose, beamSteps, interiorEntries, commitCrewInjuries);
            return new Result(flightSteps, beamSteps, envelopeContacts, deliveryContactOrders,
                impactResolutions, areaEffectGeometries, areaPropagationPlans, areaProtectionResolutions,
                interiorEntries, interiorAreaPlans, interiorAreaProtectionResolutions, terminalBeamModuleEffects);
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
