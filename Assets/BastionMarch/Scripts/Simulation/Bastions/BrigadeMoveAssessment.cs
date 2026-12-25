
using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Неизменяемый результат проверки перемещения
    /// бригады между соседними отсеками.
    /// </summary>
    public sealed class BrigadeMoveAssessment
    {
        public Guid BrigadeId { get; }
        public Guid SourceModuleId { get; }
        public Guid TargetModuleId { get; }
        public Guid PassageId { get; }
        // A ladder phase can begin or end outside a module. The legacy IDs
        // are empty for endpoints without modules; use the typed step instead.
        public CargoShaftLadderPhaseStep LadderStep { get; }
        public CompartmentPhaseStep CompartmentStep { get; }
        public bool IsAddressed => LadderStep != null || CompartmentStep != null;

        public BrigadeMoveFailureReason FailureReason { get; }

        public ModulePassageTraversalFailureReason TraversalFailureReason
        {
            get;
        }

        public bool IsAllowed =>
            FailureReason == BrigadeMoveFailureReason.None;

        private BrigadeMoveAssessment(
            Guid brigadeId,
            Guid sourceModuleId,
            Guid targetModuleId,
            Guid passageId,
            BrigadeMoveFailureReason failureReason,
            ModulePassageTraversalFailureReason traversalFailureReason,
            CargoShaftLadderPhaseStep ladderStep = null, CompartmentPhaseStep compartmentStep = null)
        {
            LadderStep = ladderStep;
            CompartmentStep = compartmentStep;
            BrigadeId = brigadeId;
            SourceModuleId = sourceModuleId;
            TargetModuleId = targetModuleId;
            PassageId = passageId;
            FailureReason = failureReason;
            TraversalFailureReason = traversalFailureReason;
        }

        internal static BrigadeMoveAssessment ForLadder(Guid brigadeId, CargoShaftLadderPhaseStep step,
            BrigadeMoveFailureReason failureReason)
        {
            if (step == null)
                throw new ArgumentNullException(nameof(step));
            return new BrigadeMoveAssessment(brigadeId, step.From.ModuleId ?? Guid.Empty,
                step.To.ModuleId ?? Guid.Empty, Guid.Empty, failureReason,
                ModulePassageTraversalFailureReason.None, step);
        }

        internal static BrigadeMoveAssessment ForCompartment(Guid brigadeId, CompartmentPhaseStep step,
            BrigadeMoveFailureReason failureReason)
        {
            if (step == null)
                throw new ArgumentNullException(nameof(step));
            return new BrigadeMoveAssessment(brigadeId, step.From.ModuleId ?? Guid.Empty,
                step.To.ModuleId ?? Guid.Empty, Guid.Empty, failureReason,
                ModulePassageTraversalFailureReason.None, compartmentStep: step);
        }

        internal static BrigadeMoveAssessment Allowed(
            Guid brigadeId,
            Guid sourceModuleId,
            Guid targetModuleId,
            Guid passageId)
        {
            return new BrigadeMoveAssessment(
                brigadeId,
                sourceModuleId,
                targetModuleId,
                passageId,
                BrigadeMoveFailureReason.None,
                ModulePassageTraversalFailureReason.None);
        }

        internal static BrigadeMoveAssessment Rejected(
            Guid brigadeId,
            Guid sourceModuleId,
            Guid targetModuleId,
            Guid passageId,
            BrigadeMoveFailureReason failureReason,
            ModulePassageTraversalFailureReason traversalFailureReason =
                ModulePassageTraversalFailureReason.None)
        {
            if (failureReason == BrigadeMoveFailureReason.None)
            {
                throw new ArgumentException(
                    "Rejected move requires a failure reason.",
                    nameof(failureReason));
            }

            return new BrigadeMoveAssessment(
                brigadeId,
                sourceModuleId,
                targetModuleId,
                passageId,
                failureReason,
                traversalFailureReason);
        }
    }
}
