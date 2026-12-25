using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions.Crew
{
    // Reads current placement and traversal state only. The aggregate chooses
    // when to commit a prepared action; the placement owner performs all writes.
    internal static class BrigadeActionPlanner
    {
        internal static BrigadeOperationalResult AssessWorkStart(
            BastionGrid grid, BastionCrewPlacement placement, Guid brigadeId)
        {
            if (!placement.TryGetBrigade(
                    brigadeId,
                    out Brigade brigade))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotFound);
            }

            if (brigade.IsDisbanded)
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeDisbanded);
            }

            if (!placement.TryGetLocation(
                    brigadeId,
                    out Guid moduleId))
            {
                return BrigadeOperationalResult.Failure(placement.HasLocation(brigadeId)
                    ? BrigadeOperationalFailureReason.ModuleUnavailable
                    : BrigadeOperationalFailureReason.BrigadeNotDeployed);
            }

            if (!grid.TryGetModule(
                    moduleId,
                    out ModuleInstance module))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .ModuleNotFound);
            }

            if (placement.IsWorking(
                    brigadeId))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeAlreadyWorking);
            }

            if (!module.CanHostRoutineWork)
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason.ModuleUnavailable);
            }

            return BrigadeOperationalResult.Success(brigade, module);
        }

        internal static BrigadeMoveAssessment AssessBrigadeMove(
            BastionGrid grid, BastionCrewPlacement placement,
            Guid brigadeId,
            Guid sourceModuleId,
            Guid targetModuleId,
            Guid passageId)
        {
            if (brigadeId == Guid.Empty ||
                sourceModuleId == Guid.Empty ||
                targetModuleId == Guid.Empty ||
                passageId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Move identities cannot be empty.");
            }

            BrigadeMoveAssessment Reject(
                BrigadeMoveFailureReason reason,
                ModulePassageTraversalFailureReason traversalReason =
                    ModulePassageTraversalFailureReason.None)
            {
                return BrigadeMoveAssessment.Rejected(
                    brigadeId,
                    sourceModuleId,
                    targetModuleId,
                    passageId,
                    reason,
                    traversalReason);
            }

            if (!placement.TryGetBrigade(brigadeId, out Brigade brigade))
            {
                return Reject(BrigadeMoveFailureReason.BrigadeNotFound);
            }

            if (brigade.IsDisbanded)
            {
                return Reject(BrigadeMoveFailureReason.BrigadeDisbanded);
            }

            if (!placement.TryGetLocation(
                    brigadeId, out Guid actualModuleId))
            {
                return Reject(BrigadeMoveFailureReason.BrigadeNotDeployed);
            }

            if (actualModuleId != sourceModuleId)
            {
                return Reject(BrigadeMoveFailureReason.SourceMismatch);
            }

            if (!grid.TryGetModule(sourceModuleId, out ModuleInstance source))
            {
                return Reject(BrigadeMoveFailureReason.SourceModuleNotFound);
            }

            if (!grid.TryGetModule(targetModuleId, out ModuleInstance target))
            {
                return Reject(BrigadeMoveFailureReason.TargetModuleNotFound);
            }

            if (sourceModuleId == targetModuleId)
            {
                return Reject(BrigadeMoveFailureReason.SameModule);
            }

            if (!grid.TryGetModuleAdjacency(sourceModuleId, targetModuleId, out _) &&
                !(grid.TryGetPassage(passageId, out var corridor) &&
                    corridor.IsCargoShaftCorridor &&
                    corridor.ConnectsModule(sourceModuleId) && corridor.ConnectsModule(targetModuleId)))
            {
                return Reject(BrigadeMoveFailureReason.ModulesNotAdjacent);
            }

            if (!source.OccupyingBrigadeIds.Contains(brigadeId))
            {
                return Reject(BrigadeMoveFailureReason.SourceOccupancyMissing);
            }

            bool registeredWorking = placement.IsWorking(brigadeId);
            bool sourceWorking = source.WorkingBrigadeIds.Contains(brigadeId);

            if (registeredWorking != sourceWorking)
            {
                return Reject(BrigadeMoveFailureReason.WorkingStateInconsistent);
            }

            if (target.OccupyingBrigadeIds.Contains(brigadeId) ||
                target.WorkingBrigadeIds.Contains(brigadeId))
            {
                return Reject(BrigadeMoveFailureReason.TargetAlreadyOccupied);
            }

            if (!grid.TryGetPassage(passageId, out _))
            {
                return Reject(BrigadeMoveFailureReason.PassageNotFound);
            }

            ModulePassageTraversalAssessment traversal =
                grid.AssessPassageTraversal(
                    passageId,
                    sourceModuleId,
                    targetModuleId);

            if (!traversal.IsAllowed)
            {
                return Reject(
                    BrigadeMoveFailureReason.PassageTraversalRejected,
                    traversal.FailureReason);
            }

            return BrigadeMoveAssessment.Allowed(
                brigadeId,
                sourceModuleId,
                targetModuleId,
                passageId);
        }

        internal static (BrigadeMoveAssessment[] Moves, BrigadeWorkStartRequest[] Starts) PrepareBrigadePhaseActions(
            BastionGrid grid, BastionCrewPlacement placement,
            IEnumerable<BrigadeMoveAssessment> assessments, IEnumerable<BrigadeWorkStartRequest> workStarts,
            Func<Guid, CargoShaftLadderPhaseStep, BrigadeMoveAssessment> assessLadder,
            Func<Guid, CompartmentPhaseStep, BrigadeMoveAssessment> assessCompartment)
        {
            if (assessments == null)
            {
                throw new ArgumentNullException(nameof(assessments));
            }

            if (workStarts == null)
            {
                throw new ArgumentNullException(nameof(workStarts));
            }

            BrigadeMoveAssessment[] requestedMoves = assessments.ToArray();
            BrigadeWorkStartRequest[] requestedStarts = workStarts.ToArray();

            if (requestedMoves.Any(item => item == null) ||
                requestedMoves.Any(item => !item.IsAllowed))
            {
                throw new ArgumentException(
                    "Move assessments must be non-null and allowed.",
                    nameof(assessments));
            }

            if (requestedStarts.Any(item => item == null))
            {
                throw new ArgumentException(
                    "Work start requests cannot contain null.",
                    nameof(workStarts));
            }

            if (requestedMoves.Select(item => item.BrigadeId)
                    .Distinct().Count() != requestedMoves.Length)
            {
                throw new ArgumentException(
                    "Duplicate brigade movement.",
                    nameof(assessments));
            }

            if (requestedStarts.Select(item => item.BrigadeId)
                    .Distinct().Count() != requestedStarts.Length)
            {
                throw new ArgumentException(
                    "Duplicate brigade work start.",
                    nameof(workStarts));
            }

            HashSet<Guid> movingBrigades =
                requestedMoves.Select(item => item.BrigadeId).ToHashSet();

            if (requestedStarts.Any(item => movingBrigades.Contains(item.BrigadeId)))
            {
                throw new ArgumentException(
                    "A brigade cannot move and start work in the same phase.",
                    nameof(workStarts));
            }

            // Полная повторная проверка всех перемещений.
            BrigadeMoveAssessment[] validatedMoves = requestedMoves
                .Select(item => item.LadderStep != null
                    ? assessLadder(item.BrigadeId, item.LadderStep)
                    : item.CompartmentStep != null
                        ? assessCompartment(item.BrigadeId, item.CompartmentStep)
                        : AssessBrigadeMove(
                    grid, placement,
                    item.BrigadeId,
                    item.SourceModuleId,
                    item.TargetModuleId,
                    item.PassageId))
                .ToArray();

            if (validatedMoves.Any(item => !item.IsAllowed))
            {
                throw new InvalidOperationException(
                    "Move preconditions changed after assessment.");
            }

            // Полная проверка всех рабочих назначений до mutation.
            foreach (BrigadeWorkStartRequest request in requestedStarts)
            {
                if (!placement.TryGetBrigade(
                        request.BrigadeId, out Brigade brigade) ||
                    brigade.IsDisbanded)
                {
                    throw new InvalidOperationException(
                        "Work-start brigade is unavailable.");
                }

                if (!placement.TryGetLocation(
                        request.BrigadeId, out Guid actualModuleId) ||
                    actualModuleId != request.ModuleId)
                {
                    throw new InvalidOperationException(
                        "Work-start brigade is not in the expected module.");
                }

                if (!grid.TryGetModule(
                        request.ModuleId, out ModuleInstance module) ||
                    !module.OccupyingBrigadeIds.Contains(request.BrigadeId) ||
                    placement.IsWorking(request.BrigadeId) ||
                    module.WorkingBrigadeIds.Contains(request.BrigadeId))
                {
                    throw new InvalidOperationException(
                        "Work-start occupancy or working state is invalid.");
                }

                if (!module.CanHostRoutineWork)
                    throw new InvalidOperationException("Work-start module is unavailable.");
            }

            return (validatedMoves, requestedStarts);
        }
    }
}
