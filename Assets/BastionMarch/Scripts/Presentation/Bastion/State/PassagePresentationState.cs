using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Неизменяемый снимок одного перехода
    /// между двумя модулями.
    /// </summary>
    public sealed class PassagePresentationState
    {
        public Guid PassageId { get; }

        public Guid SourceModuleId { get; }

        public Guid TargetModuleId { get; }

        public GridBoundarySegment Boundary { get; }

        public ModulePassageType Type { get; }

        public ModulePassageTraversalMode TraversalMode
        {
            get;
        }

        public ModulePassageState State { get; }

        // Null means unknown/unconfigured protection geometry, not an open interval.
        // Offsets increase along the canonical partition (up for a wall, right for a floor).
        public decimal? StartOffset { get; }
        public decimal? EndOffset { get; }
        public bool HasConfiguredOpening => StartOffset.HasValue;

        public bool IsHorizontal =>
            Boundary.IsHorizontalPassage;

        public bool IsVertical =>
            Boundary.IsVerticalPassage;

        public PassagePresentationState(
            Guid passageId,
            Guid sourceModuleId,
            Guid targetModuleId,
            GridBoundarySegment boundary,
            ModulePassageType type,
            ModulePassageTraversalMode traversalMode,
            ModulePassageState state,
            decimal? startOffset = null,
            decimal? endOffset = null)
        {
            if (passageId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Passage id cannot be empty.",
                    nameof(passageId));
            }

            if (sourceModuleId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Source module id cannot be empty.",
                    nameof(sourceModuleId));
            }

            if (targetModuleId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Target module id cannot be empty.",
                    nameof(targetModuleId));
            }

            if (sourceModuleId == targetModuleId)
            {
                throw new ArgumentException(
                    "Passage must connect different modules.",
                    nameof(targetModuleId));
            }

            if (!Enum.IsDefined(
                    typeof(ModulePassageType),
                    type))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(type));
            }

            if (!Enum.IsDefined(
                    typeof(ModulePassageTraversalMode),
                    traversalMode))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(traversalMode));
            }

            if (!Enum.IsDefined(
                    typeof(ModulePassageState),
                    state))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(state));
            }

            if (startOffset.HasValue != endOffset.HasValue)
                throw new ArgumentException("Both opening offsets must be supplied together.");
            if (startOffset.HasValue)
            {
                if (startOffset.Value < 0m || startOffset.Value >= 1m ||
                    endOffset.Value <= startOffset.Value || endOffset.Value > 1m)
                    throw new ArgumentException("Opening offsets must describe a nonempty interval in [0, 1].");
                BastionLocalBoundarySegment.FromPartition(boundary);
                if (type == ModulePassageType.Door)
                {
                    if (!boundary.IsHorizontalPassage || startOffset.Value != 0m)
                        throw new ArgumentException("A configured door must start at the foot of a vertical wall.");
                }
                else if (type != ModulePassageType.Hatch || !boundary.IsVerticalPassage)
                {
                    throw new ArgumentException("Configured opening intervals require a door or hatch on its matching boundary.");
                }
            }

            StartOffset = startOffset;
            EndOffset = endOffset;

            PassageId = passageId;
            SourceModuleId = sourceModuleId;
            TargetModuleId = targetModuleId;
            Boundary = boundary;
            Type = type;
            TraversalMode = traversalMode;
            State = state;
        }

        public bool ConnectsModule(
            Guid moduleId)
        {
            return moduleId == SourceModuleId ||
                   moduleId == TargetModuleId;
        }
    }
}