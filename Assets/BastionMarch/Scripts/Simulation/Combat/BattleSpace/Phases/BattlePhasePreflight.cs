using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;

namespace BastionMarch.Simulation.Combat
{
    // Eager, read-only preparation. Callers must validate the boundary again
    // after reading external inputs, and retain all authority and fault handling.
    internal static class BattlePhasePreflight
    {
        internal static (BattleMoveRequest[] Moves, BattleFireSourceRequest[] Sources,
            BattleBrigadeTransferRequest[] Transfers) CapturePreviewInputs(
            IEnumerable<BattleMoveRequest> movementRequests, IEnumerable<BattleFireSourceRequest> fireSources,
            IEnumerable<BattleBrigadeTransferRequest> brigadeTransfers)
        {
            if (movementRequests == null) throw new ArgumentNullException(nameof(movementRequests));
            if (fireSources == null) throw new ArgumentNullException(nameof(fireSources));
            if (brigadeTransfers == null) throw new ArgumentNullException(nameof(brigadeTransfers));

            var moves = movementRequests.ToArray();
            var sources = fireSources.ToArray();
            var transfers = brigadeTransfers.ToArray();
            if (moves.Any(item => item == null))
                throw new ArgumentException("Movement requests cannot contain null.", nameof(movementRequests));
            if (sources.Any(item => item == null))
                throw new ArgumentException("Fire sources cannot contain null.", nameof(fireSources));
            if (transfers.Any(item => item == null))
                throw new ArgumentException("Brigade transfers cannot contain null.", nameof(brigadeTransfers));
            return (moves, sources, transfers);
        }

        // Resolution has additional inputs and a different validation order.
        // Do not validate a subset before the other external sequences are read.
        internal static (BattleMoveRequest[] Moves, BattleParticipant[] Arrivals, Guid[] Departures,
            BattleBrigadeTransferRequest[] Transfers, BattleExternalEncounterRequest[] Encounters,
            BattleFireSourceRequest[] Sources) CaptureResolutionInputs(
            IEnumerable<BattleMoveRequest> requests, IEnumerable<BattleParticipant> arrivals, IEnumerable<Guid> departures,
            IEnumerable<BattleBrigadeTransferRequest> brigadeTransfers, IEnumerable<BattleExternalEncounterRequest> externalEncounters,
            IEnumerable<BattleFireSourceRequest> fireSources)
        {
            if (requests == null)
                throw new ArgumentNullException(nameof(requests));

            if (arrivals == null)
                throw new ArgumentNullException(nameof(arrivals));

            if (departures == null)
                throw new ArgumentNullException(nameof(departures));

            if (brigadeTransfers == null)
                throw new ArgumentNullException(nameof(brigadeTransfers));

            if (externalEncounters == null)
                throw new ArgumentNullException(nameof(externalEncounters));

            // Materialize external input before taking any power snapshots.
            BattleMoveRequest[] moves = requests.ToArray();
            BattleParticipant[] entering = arrivals.ToArray();
            Guid[] leaving = departures.ToArray();
            BattleBrigadeTransferRequest[] transfers = brigadeTransfers.ToArray();
            BattleExternalEncounterRequest[] encounters = externalEncounters.ToArray();
            BattleFireSourceRequest[] sources = fireSources?.ToArray() ?? Array.Empty<BattleFireSourceRequest>();
            if (sources.Any(item => item == null))
                throw new ArgumentException("Fire sources cannot contain null.", nameof(fireSources));

            if (encounters.Any(item => item == null))
                throw new ArgumentException("External encounters cannot contain null.", nameof(externalEncounters));

            encounters = encounters.OrderBy(item => item.ExternalParticipantId).ThenBy(item => item.OwnerParticipantId)
                .ThenBy(item => item.BrigadeId).ToArray();

            if (transfers.Any(item => item == null))
                throw new ArgumentException("Brigade transfers cannot contain null.", nameof(brigadeTransfers));

            transfers = transfers.OrderBy(item => item.OwnerParticipantId).ThenBy(item => item.BrigadeId)
                .ThenBy(item => item.ExternalParticipantId).ThenBy(item => item.Kind).ToArray();

            if (moves.Any(item => item == null))
                throw new ArgumentException("Movement requests cannot contain null.", nameof(requests));

            if (entering.Any(item => item == null))
                throw new ArgumentException("Arrivals cannot contain null.", nameof(arrivals));

            if (leaving.Any(id => id == Guid.Empty))
                throw new ArgumentException("Departure id cannot be empty.", nameof(departures));
            return (moves, entering, leaving, transfers, encounters, sources);
        }

        internal static BattleMovementResult AssessExternalMovement(BattleSpace space, BattleMoveRequest[] moves,
            IReadOnlyDictionary<Guid, Brigade> externalBrigades)
        {
            Guid? disbandedMover = BattleRosterPlan.FindDisbandedExternalMover(moves, externalBrigades);
            return disbandedMover.HasValue
                ? BattleMovementResult.Rejected(space, BattleMovementFailureReason.ExternalBrigadeDisbanded, disbandedMover.Value)
                : null;
        }

        // All compatibility checks precede any distribution preview, including
        // for stationary participants. The input retains coordinator order.
        internal static bool TryPreparePower(BattleTimeSnapshot time,
            IReadOnlyList<(Guid ParticipantId, Bastion Bastion)> bastions,
            out Dictionary<Guid, BastionPowerDistributionResult> distributions, out Guid? incompatibleParticipantId)
        {
            const long factor = BastionTurnSession.DefaultEnergyUnitsPerPowerUnitPerPhase;
            int phase = time.CurrentActionPhase.Value;
            distributions = new Dictionary<Guid, BastionPowerDistributionResult>();
            incompatibleParticipantId = null;

            foreach (var item in bastions)
            {
                if (item.Bastion.HasIncompatibleCurrentPhaseBudget(time.TurnNumber, phase, factor))
                {
                    incompatibleParticipantId = item.ParticipantId;
                    return false;
                }
            }

            foreach (var item in bastions)
                distributions.Add(item.ParticipantId, item.Bastion.PreviewPhasePowerDistribution(time.TurnNumber, phase, factor));

            return true;
        }
    }
}
