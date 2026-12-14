using System;
using System.Collections.Generic;
using System.Linq;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Outcome of a coordinated spatial phase. Space is the actual published roster.
    /// PreparedMovement describes preflight. On success RosterChange describes
    /// the final membership after accepted transitions are completed or cancelled.
    /// RosterChange is null when movement, transfer or encounter preflight fails.
    /// </summary>
    public sealed class BattleSpatialPhaseResult
    {
        public BattleSpace Space { get; }
        public BattleMovementResult PreparedMovement { get; }
        public BattleRosterChangeResult RosterChange { get; }
        public BattleBrigadeTransferFailureReason TransferFailureReason { get; }
        public BattleBrigadeTransferRequest FailedTransfer { get; }
        // Outcomes of accepted transitions; preflight failures publish no outcomes.
        public IReadOnlyList<BattleBrigadeTransferOutcome> TransferOutcomes { get; }
        public BattleExternalEncounterFailureReason EncounterFailureReason { get; }
        public BattleExternalEncounterRequest FailedEncounter { get; }
        public IReadOnlyList<BattleExternalEncounterResult> ExternalEncounters { get; }
        public BattleFirePhaseResult FireAssessment { get; }
        public IReadOnlyList<BattleFireExecutionRecord> FireExecutions { get; }
        public IReadOnlyList<BattleDirectFlightStep> DirectFlightSteps { get; }
        public IReadOnlyList<BattleInstantBeamStep> InstantBeamSteps { get; }
        public IReadOnlyList<BattleEnvelopeContactResult> EnvelopeContacts { get; }
        // Diagnostic geometry only; no impact or flight termination is implied.
        public IReadOnlyList<BattleDeliveryContactOrder> DeliveryContactOrders { get; }
        public IReadOnlyList<BattleDeliveryImpactResolution> DeliveryImpactResolutions { get; }
        // Current phase diagnostics only; not a new damage budget.
        public IReadOnlyList<BattleInteriorEntryAssessment> InteriorEntryAssessments { get; }
        public IReadOnlyList<BattleTerminalBeamModuleEffectResolution> TerminalBeamModuleEffects { get; }
        public IReadOnlyList<BattleInteriorPayloadRelease> InteriorPayloadReleases { get; }
        public IReadOnlyList<BattleInteriorAreaPlan> InteriorAreaPlans { get; }
        public IReadOnlyList<BattleInteriorAreaProtectionResolution> InteriorAreaProtectionResolutions { get; }
        // Releases committed in this phase only. The effects are not resolved here.
        public IReadOnlyList<BattleReleasedAreaEffect> ReleasedAreaEffects { get; }
        public IReadOnlyList<BattleAreaEffectGeometry> AreaEffectGeometries { get; }
        public IReadOnlyList<BattleAreaPropagationPlan> AreaPropagationPlans { get; }
        public IReadOnlyList<BattleAreaProtectionResolution> AreaProtectionResolutions { get; }
        public bool IsSuccess => (FireAssessment == null || FireAssessment.IsReady) && PreparedMovement.IsSuccess && RosterChange != null && RosterChange.IsSuccess &&
            TransferFailureReason == BattleBrigadeTransferFailureReason.None && EncounterFailureReason == BattleExternalEncounterFailureReason.None;

        internal BattleSpatialPhaseResult(BattleSpace space, BattleMovementResult preparedMovement,
            BattleRosterChangeResult rosterChange, BattleBrigadeTransferFailureReason transferFailureReason = BattleBrigadeTransferFailureReason.None,
            BattleBrigadeTransferRequest failedTransfer = null,
            BattleExternalEncounterFailureReason encounterFailureReason = BattleExternalEncounterFailureReason.None,
            BattleExternalEncounterRequest failedEncounter = null, BattleExternalEncounterResult[] externalEncounters = null,
            BattleFirePhaseResult fireAssessment = null, BattleFireExecutionRecord[] fireExecutions = null,
            BattleDirectFlightStep[] directFlightSteps = null, BattleInstantBeamStep[] instantBeamSteps = null,
            BattleEnvelopeContactResult[] envelopeContacts = null, BattleDeliveryContactOrder[] deliveryContactOrders = null,
            BattleDeliveryImpactResolution[] deliveryImpactResolutions = null, BattleAreaEffectGeometry[] areaEffectGeometries = null,
            BattleAreaPropagationPlan[] areaPropagationPlans = null, BattleAreaProtectionResolution[] areaProtectionResolutions = null,
            BattleInteriorEntryAssessment[] interiorEntryAssessments = null,
            BattleInteriorAreaPlan[] interiorAreaPlans = null,
            BattleInteriorAreaProtectionResolution[] interiorAreaProtectionResolutions = null,
            BattleTerminalBeamModuleEffectResolution[] terminalBeamModuleEffects = null,
            BattleBrigadeTransferOutcome[] transferOutcomes = null)
        {
            Space = space;
            PreparedMovement = preparedMovement;
            RosterChange = rosterChange;
            TransferFailureReason = transferFailureReason;
            FailedTransfer = failedTransfer;
            TransferOutcomes = Array.AsReadOnly(transferOutcomes == null ? Array.Empty<BattleBrigadeTransferOutcome>() :
                (BattleBrigadeTransferOutcome[])transferOutcomes.Clone());
            EncounterFailureReason = encounterFailureReason;
            FailedEncounter = failedEncounter;
            FireAssessment = fireAssessment;
            FireExecutions = Array.AsReadOnly(fireExecutions == null ? Array.Empty<BattleFireExecutionRecord>() :
                (BattleFireExecutionRecord[])fireExecutions.Clone());
            DirectFlightSteps = Array.AsReadOnly(directFlightSteps == null ? Array.Empty<BattleDirectFlightStep>() :
                (BattleDirectFlightStep[])directFlightSteps.Clone());
            InstantBeamSteps = Array.AsReadOnly(instantBeamSteps == null ? Array.Empty<BattleInstantBeamStep>() :
                (BattleInstantBeamStep[])instantBeamSteps.Clone());
            EnvelopeContacts = Array.AsReadOnly(envelopeContacts == null ? Array.Empty<BattleEnvelopeContactResult>() :
                (BattleEnvelopeContactResult[])envelopeContacts.Clone());
            DeliveryContactOrders = Array.AsReadOnly(deliveryContactOrders == null ? Array.Empty<BattleDeliveryContactOrder>() :
                (BattleDeliveryContactOrder[])deliveryContactOrders.Clone());
            DeliveryImpactResolutions = Array.AsReadOnly(deliveryImpactResolutions == null ? Array.Empty<BattleDeliveryImpactResolution>() :
                (BattleDeliveryImpactResolution[])deliveryImpactResolutions.Clone());
            InteriorEntryAssessments = Array.AsReadOnly(interiorEntryAssessments == null ? Array.Empty<BattleInteriorEntryAssessment>() :
                (BattleInteriorEntryAssessment[])interiorEntryAssessments.Clone());
            TerminalBeamModuleEffects = Array.AsReadOnly(terminalBeamModuleEffects == null ?
                Array.Empty<BattleTerminalBeamModuleEffectResolution>() :
                (BattleTerminalBeamModuleEffectResolution[])terminalBeamModuleEffects.Clone());
            InteriorPayloadReleases = Array.AsReadOnly(DeliveryImpactResolutions.Select(item => item.InteriorPayloadRelease)
                .Where(item => item != null).ToArray());
            InteriorAreaPlans = Array.AsReadOnly(interiorAreaPlans == null ? Array.Empty<BattleInteriorAreaPlan>() :
                (BattleInteriorAreaPlan[])interiorAreaPlans.Clone());
            InteriorAreaProtectionResolutions = Array.AsReadOnly(interiorAreaProtectionResolutions == null ?
                Array.Empty<BattleInteriorAreaProtectionResolution>() :
                (BattleInteriorAreaProtectionResolution[])interiorAreaProtectionResolutions.Clone());
            ReleasedAreaEffects = Array.AsReadOnly(DeliveryImpactResolutions.Select(item => item.ReleasedAreaEffect)
                .Where(item => item != null).ToArray());
            AreaEffectGeometries = Array.AsReadOnly(areaEffectGeometries == null ? Array.Empty<BattleAreaEffectGeometry>() :
                (BattleAreaEffectGeometry[])areaEffectGeometries.Clone());
            AreaPropagationPlans = Array.AsReadOnly(areaPropagationPlans == null ? Array.Empty<BattleAreaPropagationPlan>() :
                (BattleAreaPropagationPlan[])areaPropagationPlans.Clone());
            AreaProtectionResolutions = Array.AsReadOnly(areaProtectionResolutions == null ? Array.Empty<BattleAreaProtectionResolution>() :
                (BattleAreaProtectionResolution[])areaProtectionResolutions.Clone());
            ExternalEncounters = Array.AsReadOnly(externalEncounters == null ? Array.Empty<BattleExternalEncounterResult>() :
                (BattleExternalEncounterResult[])externalEncounters.Clone());
        }
    }
}
