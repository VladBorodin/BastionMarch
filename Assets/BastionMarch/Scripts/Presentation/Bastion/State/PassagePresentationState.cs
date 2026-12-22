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

        public CargoShaftDeckSection CorridorSection { get; }
        public CargoShaftLadderSection LadderSection { get; }
        public bool IsCargoShaftCorridor => CorridorSection != null;
        public bool IsCargoShaftLadder => LadderSection != null;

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

        // A missing cover is unknown/unconfigured combat protection.
        public ArmorLayerPresentationState Cover { get; }
        public bool HasConfiguredCover => Cover != null;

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
            decimal? endOffset = null,
            ArmorLayerPresentationState cover = null,
            CargoShaftDeckSection corridorSection = null,
            CargoShaftLadderSection ladderSection = null)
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

            if (cover != null && !startOffset.HasValue)
                throw new ArgumentException("Configured cover requires opening offsets.", nameof(cover));
            if (cover != null && cover.IsDestroyed != (state == ModulePassageState.Destroyed))
                throw new ArgumentException("Cover destruction must agree with passage state.", nameof(cover));

            if ((type == ModulePassageType.CargoShaftCorridor) != (corridorSection != null) ||
                corridorSection != null &&
                (!corridorSection.SupportsModuleOnlyBypass ||
                 corridorSection.LeftModuleId != sourceModuleId ||
                 corridorSection.RightModuleId != targetModuleId ||
                 !Nullable.Equals(corridorSection.LeftBoundary, (GridBoundarySegment?)boundary) ||
                 traversalMode != ModulePassageTraversalMode.Bidirectional ||
                 startOffset.HasValue || cover != null))
                throw new ArgumentException("Invalid logical cargo corridor snapshot.", nameof(corridorSection));

            if (ladderSection != null &&
                (type != ModulePassageType.Ladder || corridorSection != null ||
                 !ladderSection.SupportsModuleOnlyTransition ||
                 ladderSection.Lower.AdjacentModuleId != sourceModuleId ||
                 ladderSection.Upper.AdjacentModuleId != targetModuleId ||
                 !ladderSection.ClimbBoundary.Equals(boundary) ||
                 traversalMode != ModulePassageTraversalMode.Bidirectional ||
                 startOffset.HasValue || cover != null))
                throw new ArgumentException("Invalid logical cargo ladder endpoints.", nameof(ladderSection));

            LadderSection = ladderSection;
            CorridorSection = corridorSection;
            Cover = cover;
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