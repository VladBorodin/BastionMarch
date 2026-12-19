using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Planning;

namespace BastionMarch.Simulation.Combat
{
    // Phase-local roster decisions only. The coordinator owns all commits,
    // including casualties, brigade transfers and publication of the spatial roster.
    internal sealed class BattleRosterPlan
    {
        internal sealed class Owner
        {
            internal Bastion Bastion { get; }
            internal ConfirmedTurnPlan ConfirmedPlan { get; }
            internal IReadOnlyList<BrigadeRoutePlan> Routes { get; }

            internal Owner(Bastion bastion, ConfirmedTurnPlan confirmedPlan, IReadOnlyList<BrigadeRoutePlan> routes)
            {
                Bastion = bastion;
                ConfirmedPlan = confirmedPlan;
                Routes = routes;
            }
        }

        private readonly int _phase;
        private readonly BattleSpace _movedSpace;
        private readonly BattleParticipant[] _rawArrivals;
        private readonly Guid[] _rawDepartures;
        private readonly BattleBrigadeTransferRequest[] _transfers;
        private readonly Guid[] _encounterDepartures;

        internal BattleRosterChangeResult InitialRoster { get; }
        internal IReadOnlyList<BattleExternalEncounterResult> Encounters { get; }

        private BattleRosterPlan(int phase, BattleSpace movedSpace, BattleParticipant[] rawArrivals,
            Guid[] rawDepartures, BattleBrigadeTransferRequest[] transfers, Guid[] encounterDepartures,
            BattleRosterChangeResult initialRoster, BattleExternalEncounterResult[] encounters)
        {
            _phase = phase;
            _movedSpace = movedSpace;
            _rawArrivals = rawArrivals;
            _rawDepartures = rawDepartures;
            _transfers = transfers;
            _encounterDepartures = encounterDepartures;
            InitialRoster = initialRoster;
            Encounters = Array.AsReadOnly(encounters);
        }

        internal static Guid? FindDisbandedExternalMover(IEnumerable<BattleMoveRequest> moves,
            IReadOnlyDictionary<Guid, Brigade> externalBrigades)
        {
            foreach (var move in moves.OrderBy(item => item.ParticipantId))
            {
                if (externalBrigades.TryGetValue(move.ParticipantId, out Brigade brigade) && brigade.IsDisbanded)
                    return move.ParticipantId;
            }

            return null;
        }

        internal static (BattleRosterPlan Plan, BattleSpatialPhaseResult Rejection) Prepare(
            BattleSpace space, BattleMovementResult movement, BattleTimeSnapshot expectedTime,
            BattleParticipant[] entering, Guid[] leaving, BattleBrigadeTransferRequest[] transfers,
            BattleExternalEncounterRequest[] encounters, bool requireAccess,
            IReadOnlyDictionary<Guid, Brigade> externalBrigades, IReadOnlyDictionary<Guid, Owner> owners,
            IReadOnlyList<BattleFirePlanEntry> confirmedFirePlan)
        {
            int phase = expectedTime.CurrentActionPhase.Value;
            foreach (Guid id in leaving.OrderBy(item => item))
            {
                if (externalBrigades.ContainsKey(id))
                {
                    var rejected = BattleRosterChangeResult.Rejected(movement.Space, BattleRosterFailureReason.ExternalBrigadeTransferRequired, id);
                    return (null, new BattleSpatialPhaseResult(space, movement, rejected));
                }
            }

            var brigadeKeys = new HashSet<(Guid OwnerId, Guid BrigadeId)>();
            var externalIds = new HashSet<Guid>();
            foreach (BattleBrigadeTransferRequest transfer in transfers)
            {
                if (!brigadeKeys.Add((transfer.OwnerParticipantId, transfer.BrigadeId)))
                    return (null, new BattleSpatialPhaseResult(space, movement, null, BattleBrigadeTransferFailureReason.DuplicateBrigade, transfer));

                if (!externalIds.Add(transfer.ExternalParticipantId))
                    return (null, new BattleSpatialPhaseResult(space, movement, null, BattleBrigadeTransferFailureReason.DuplicateExternalParticipant, transfer));
            }

            foreach (BattleBrigadeTransferRequest transfer in transfers)
            {
                var failure = AssessBrigadeTransfer(transfer, phase, space, owners, confirmedFirePlan);
                if (failure == BattleBrigadeTransferFailureReason.None)
                    failure = AssessTransferAccess(transfer, movement.Space, requireAccess);

                if (failure != BattleBrigadeTransferFailureReason.None)
                    return (null, new BattleSpatialPhaseResult(space, movement, null, failure, transfer));
            }

            // Keep the original roster requests for a final rebuild if an accepted
            // transition becomes impossible after the world changes.
            var rawArrivals = entering;
            var rawDepartures = leaving;
            entering = entering.Concat(transfers.Where(item => item.Kind == BattleBrigadeTransferKind.Send).Select(item => item.Arrival)).ToArray();
            leaving = leaving.Concat(transfers.Where(item => item.Kind != BattleBrigadeTransferKind.Send).Select(item => item.ExternalParticipantId)).ToArray();

            var encounterResults = new List<BattleExternalEncounterResult>();
            var encounteredIds = new HashSet<Guid>();
            foreach (BattleExternalEncounterRequest encounter in encounters)
            {
                var failure = BattleExternalEncounterFailureReason.None;
                Brigade brigade = null;

                if (!encounteredIds.Add(encounter.ExternalParticipantId))
                    failure = BattleExternalEncounterFailureReason.DuplicateExternalParticipant;
                else if (externalIds.Contains(encounter.ExternalParticipantId) || brigadeKeys.Contains((encounter.OwnerParticipantId, encounter.BrigadeId)))
                    failure = BattleExternalEncounterFailureReason.TransferConflict;
                else
                    failure = AssessExternalEncounter(encounter, owners, out brigade);

                if (failure != BattleExternalEncounterFailureReason.None)
                    return (null, new BattleSpatialPhaseResult(space, movement, null, encounterFailureReason: failure, failedEncounter: encounter));

                encounterResults.Add(new BattleExternalEncounterResult(encounter, expectedTime.TurnNumber, phase, brigade.CurrentPersonnel));
            }

            var encounterDepartures = encounterResults.Where(item => item.IsTotalLoss)
                .Select(item => item.Request.ExternalParticipantId).ToArray();
            leaving = leaving.Concat(encounterDepartures).ToArray();
            BattleRosterChangeResult roster = BattleRosterBatch.Prepare(movement.Space, entering, leaving);

            if (!roster.IsSuccess)
                return (null, new BattleSpatialPhaseResult(space, movement, roster));

            return (new BattleRosterPlan(phase, movement.Space, rawArrivals, rawDepartures,
                transfers, encounterDepartures, roster, encounterResults.ToArray()), null);
        }

        internal (BattleRosterChangeResult Roster, BattleBrigadeTransferRequest[] CompletedTransfers,
            BattleBrigadeTransferOutcome[] Outcomes) RevalidateTransfers(BattleSpace space,
            IReadOnlyDictionary<Guid, Owner> owners, IReadOnlyList<BattleFirePlanEntry> confirmedFirePlan)
        {
            var roster = InitialRoster;
            // Recheck the accepted transitions against the post-impact world
            // while the original local phase is still current. Reservation
            // validation belongs to preflight and must not be repeated after it.
            var transferOutcomes = new List<BattleBrigadeTransferOutcome>(_transfers.Length);
            var completedTransfers = new List<BattleBrigadeTransferRequest>(_transfers.Length);
            foreach (var transfer in _transfers)
            {
                var failure = AssessBrigadeTransfer(transfer, _phase, space, owners, confirmedFirePlan, checkReservations: false);
                if (failure == BattleBrigadeTransferFailureReason.None)
                {
                    completedTransfers.Add(transfer);
                }
                else if (transfer.Kind == BattleBrigadeTransferKind.CompleteLoss ||
                    (failure != BattleBrigadeTransferFailureReason.ModuleUnavailable &&
                     failure != BattleBrigadeTransferFailureReason.BrigadeDisbanded))
                {
                    throw new InvalidOperationException($"Prepared brigade transfer state changed: {failure}.");
                }
                transferOutcomes.Add(new BattleBrigadeTransferOutcome(transfer, failure));
            }

            if (completedTransfers.Count != _transfers.Length)
            {
                var finalArrivals = _rawArrivals.Concat(completedTransfers
                    .Where(item => item.Kind == BattleBrigadeTransferKind.Send).Select(item => item.Arrival)).ToArray();
                var finalDepartures = _rawDepartures.Concat(completedTransfers
                    .Where(item => item.Kind != BattleBrigadeTransferKind.Send).Select(item => item.ExternalParticipantId))
                    .Concat(_encounterDepartures).ToArray();
                roster = BattleRosterBatch.Prepare(_movedSpace, finalArrivals, finalDepartures);
                if (!roster.IsSuccess)
                    throw new InvalidOperationException("Final brigade transfer roster could not be prepared.");
            }

            return (roster, completedTransfers.ToArray(), transferOutcomes.ToArray());
        }

        internal void ValidateEncounters(IReadOnlyDictionary<Guid, Owner> owners)
        {
            // Recheck all prepared encounters before applying any casualties.
            foreach (BattleExternalEncounterResult encounter in Encounters)
            {
                if (AssessExternalEncounter(encounter.Request, owners, out Brigade brigade) != BattleExternalEncounterFailureReason.None ||
                    brigade.CurrentPersonnel != encounter.PersonnelBefore)
                    throw new InvalidOperationException("Prepared external encounter state changed.");
            }

        }

        internal static (HashSet<(Guid OwnerId, Guid BrigadeId)> TransferKeys, BattleFirePhaseResult Rejection)
            AssessFireTransferConflicts(BattleTimeSnapshot time, BattleMovementResult movement,
                BattleBrigadeTransferRequest[] transfers, BattleSpace space, IReadOnlyDictionary<Guid, Owner> owners,
                IReadOnlyList<BattleFirePlanEntry> confirmedFirePlan)
        {
            var transferKeys = new HashSet<(Guid OwnerId, Guid BrigadeId)>();
            foreach (var transfer in transfers.OrderBy(item => item.OwnerParticipantId)
                .ThenBy(item => item.BrigadeId).ThenBy(item => item.ExternalParticipantId).ThenBy(item => item.Kind))
            {
                var reservedFire = FindFireReservationForSend(transfer, time.CurrentActionPhase.Value, confirmedFirePlan);
                if (reservedFire != null)
                    return (null, new BattleFirePhaseResult(movement, BattleFirePhaseFailureReason.TransferConflict,
                        transfer.OwnerParticipantId, reservedFire.OrderId));

                // A valid return or loss completes after firing. In a confirmed
                // plan the absent/disbanded crew must fail its shot normally,
                // not prevent its own return or removal. Keep scenario requests
                // and invalid transfers subject to the original conflict check.
                if (confirmedFirePlan == null || transfer.Kind == BattleBrigadeTransferKind.Send ||
                    AssessBrigadeTransfer(transfer, time.CurrentActionPhase.Value, space, owners, confirmedFirePlan) != BattleBrigadeTransferFailureReason.None)
                    transferKeys.Add((transfer.OwnerParticipantId, transfer.BrigadeId));
            }

            return (transferKeys, null);
        }

        private static BattleExternalEncounterFailureReason AssessExternalEncounter(BattleExternalEncounterRequest request,
            IReadOnlyDictionary<Guid, Owner> owners, out Brigade brigade)
        {
            brigade = null;
            if (!owners.TryGetValue(request.OwnerParticipantId, out Owner owner))
                return BattleExternalEncounterFailureReason.OwnerNotFound;

            if (!owner.Bastion.TryGetBrigade(request.BrigadeId, out brigade) ||
                !owner.Bastion.TryGetBrigadeOperationalState(request.BrigadeId, out BrigadeOperationalState state))
                return BattleExternalEncounterFailureReason.BrigadeNotFound;

            if (state.ExternalParticipantId != request.ExternalParticipantId)
                return BattleExternalEncounterFailureReason.ExternalBindingMismatch;

            if (brigade.IsDisbanded)
                return BattleExternalEncounterFailureReason.BrigadeDisbanded;

            return BattleExternalEncounterFailureReason.None;
        }

        // Spatial identity is distinct from brigade identity. Read actual owner
        // state rather than maintaining a second personnel registry.
        internal static Dictionary<Guid, Brigade> CollectExternalBrigades(BattleSpace space,
            IReadOnlyDictionary<Guid, Owner> owners)
        {
            var result = new Dictionary<Guid, Brigade>();

            foreach (var item in owners.OrderBy(item => item.Key))
            {
                if (!space.TryGetParticipant(item.Key, out BattleParticipant owner))
                    throw new InvalidOperationException("Brigade owner is absent from battle space.");

                foreach (Brigade brigade in item.Value.Bastion.Brigades)
                {
                    if (!item.Value.Bastion.TryGetBrigadeOperationalState(brigade.Id, out BrigadeOperationalState state))
                        throw new InvalidOperationException("Brigade has no operational state.");

                    if (!state.IsExternal)
                        continue;

                    Guid externalId = state.ExternalParticipantId.Value;
                    if (!space.TryGetParticipant(externalId, out BattleParticipant external) || external.Bastion != null ||
                        external.SideId != owner.SideId || result.ContainsKey(externalId))
                        throw new InvalidOperationException("External brigade binding is inconsistent with battle space.");

                    result.Add(externalId, brigade);
                }
            }

            return result;
        }

        // Voluntary departures must respect all still-pending confirmed fire
        // assignments, just like local phase reservations. Past phases do not
        // reserve the brigade, regardless of whether the shot succeeded.
        private static BattleFireOrder FindFireReservationForSend(BattleBrigadeTransferRequest request, int phase,
            IReadOnlyList<BattleFirePlanEntry> confirmedFirePlan)
        {
            if (request.Kind != BattleBrigadeTransferKind.Send)
                return null;

            return confirmedFirePlan?.FirstOrDefault(item =>
                item.Order.SourceParticipantId == request.OwnerParticipantId &&
                item.Order.Resources.BrigadeId == request.BrigadeId &&
                item.Order.ActionPhase >= phase)?.Order;
        }

        private static BattleBrigadeTransferFailureReason AssessBrigadeTransfer(BattleBrigadeTransferRequest request, int phase,
            BattleSpace space, IReadOnlyDictionary<Guid, Owner> owners,
            IReadOnlyList<BattleFirePlanEntry> confirmedFirePlan, bool checkReservations = true)
        {
            if (!owners.TryGetValue(request.OwnerParticipantId, out Owner local) ||
                !space.TryGetParticipant(request.OwnerParticipantId, out BattleParticipant owner))
                return BattleBrigadeTransferFailureReason.OwnerNotFound;

            var bastion = local.Bastion;
            if (!bastion.TryGetBrigade(request.BrigadeId, out Brigade brigade) ||
                !bastion.TryGetBrigadeOperationalState(request.BrigadeId, out BrigadeOperationalState state))
                return BattleBrigadeTransferFailureReason.BrigadeNotFound;

            if (request.Kind == BattleBrigadeTransferKind.Send)
            {
                if (state.IsExternal)
                    return BattleBrigadeTransferFailureReason.BrigadeAlreadyExternal;

                if (request.Arrival.Bastion != null || request.Arrival.SideId != owner.SideId)
                    return BattleBrigadeTransferFailureReason.InvalidArrival;

                if (state.CurrentModuleId != request.ModuleId)
                    return BattleBrigadeTransferFailureReason.SourceModuleMismatch;

                // Do not invalidate confirmed local or fire orders, or an
                // unfinished route. Automatic work may finish the launch phase.
                if (checkReservations && (local.ConfirmedPlan.PhaseReservations.Any(item => item.BrigadeId == brigade.Id && item.ActionPhase >= phase) ||
                    FindFireReservationForSend(request, phase, confirmedFirePlan) != null))
                    return BattleBrigadeTransferFailureReason.BrigadeReserved;

                if (local.Routes.Any(route => route.BrigadeId == brigade.Id && route.IsActive))
                    return BattleBrigadeTransferFailureReason.ActiveRoute;
            }
            else
            {
                if (!state.IsExternal || state.ExternalParticipantId != request.ExternalParticipantId)
                    return BattleBrigadeTransferFailureReason.ExternalBindingMismatch;

                if (request.Kind == BattleBrigadeTransferKind.CompleteLoss)
                    return brigade.IsDisbanded ? BattleBrigadeTransferFailureReason.None : BattleBrigadeTransferFailureReason.BrigadeStillAlive;
            }

            if (brigade.IsDisbanded)
                return BattleBrigadeTransferFailureReason.BrigadeDisbanded;

            if (!bastion.TryGetModule(request.ModuleId.Value, out ModuleInstance module))
                return BattleBrigadeTransferFailureReason.ModuleNotFound;

            // Match Bastion's module-only transfer admission before
            // committing any spatial roster or local phase changes.
            if (module.Definition.RequiresDeckAwareTraversal ||
                module.TechnicalState == ModuleTechnicalState.Destroyed || module.ControlState != ModuleControlState.Friendly)
                return BattleBrigadeTransferFailureReason.ModuleUnavailable;

            return BattleBrigadeTransferFailureReason.None;
        }

        private static BattleBrigadeTransferFailureReason AssessTransferAccess(BattleBrigadeTransferRequest request,
            BattleSpace movedSpace, bool requireAccess)
        {
            if (request.Kind == BattleBrigadeTransferKind.CompleteLoss)
                return BattleBrigadeTransferFailureReason.None;

            if (request.Access == null)
                return requireAccess ? BattleBrigadeTransferFailureReason.AccessRequired : BattleBrigadeTransferFailureReason.None;

            if (!movedSpace.TryGetParticipant(request.OwnerParticipantId, out BattleParticipant owner))
                return BattleBrigadeTransferFailureReason.OwnerNotFound;

            BattleParticipant external = request.Arrival;
            if (request.Kind == BattleBrigadeTransferKind.Return &&
                !movedSpace.TryGetParticipant(request.ExternalParticipantId, out external))
                return BattleBrigadeTransferFailureReason.ExternalBindingMismatch;

            return request.Access.Assess(owner, external.Position);
        }

    }
}
