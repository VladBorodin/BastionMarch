using System;
using BastionMarch.Simulation.Bastions;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Неизменяемый снимок одного шага маршрута.
    /// </summary>
    public sealed class RouteStepPresentationState
    {
        public Guid PassageId { get; }

        public Guid FromModuleId { get; }

        public Guid ToModuleId { get; }

        public ModulePassageType PassageType { get; }

        public GridBoundarySegment Boundary { get; }
        public CargoShaftDeckSection CorridorSection { get; }
        public CargoShaftLadderSection LadderSection { get; }

        public bool IsHorizontal =>
            Boundary.IsHorizontalPassage;

        public bool IsVertical =>
            Boundary.IsVerticalPassage;

        public RouteStepPresentationState(
            Guid passageId,
            Guid fromModuleId,
            Guid toModuleId,
            ModulePassageType passageType,
            GridBoundarySegment boundary,
            CargoShaftDeckSection corridorSection = null,
            CargoShaftLadderSection ladderSection = null)
        {
            if (passageId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Passage id cannot be empty.",
                    nameof(passageId));
            }

            if (fromModuleId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Source module id cannot be empty.",
                    nameof(fromModuleId));
            }

            if (toModuleId == Guid.Empty)
            {
                throw new ArgumentException(
                    "Target module id cannot be empty.",
                    nameof(toModuleId));
            }

            if (fromModuleId == toModuleId)
            {
                throw new ArgumentException(
                    "Route step must connect " +
                    "different modules.",
                    nameof(toModuleId));
            }

            if (!Enum.IsDefined(
                    typeof(ModulePassageType),
                    passageType))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(passageType));
            }

            if ((passageType == ModulePassageType.CargoShaftCorridor) != (corridorSection != null) ||
                corridorSection != null &&
                (!corridorSection.SupportsModuleOnlyBypass ||
                 !Nullable.Equals(corridorSection.LeftBoundary, (GridBoundarySegment?)boundary) ||
                 !((fromModuleId == corridorSection.LeftModuleId && toModuleId == corridorSection.RightModuleId) ||
                   (fromModuleId == corridorSection.RightModuleId && toModuleId == corridorSection.LeftModuleId))))
                throw new ArgumentException("Invalid logical cargo corridor route step.", nameof(corridorSection));
            if (ladderSection != null &&
                (passageType != ModulePassageType.Ladder || corridorSection != null ||
                 !ladderSection.SupportsModuleOnlyTransition ||
                 !ladderSection.ClimbBoundary.Equals(boundary) ||
                 !((fromModuleId == ladderSection.Lower.AdjacentModuleId && toModuleId == ladderSection.Upper.AdjacentModuleId) ||
                   (fromModuleId == ladderSection.Upper.AdjacentModuleId && toModuleId == ladderSection.Lower.AdjacentModuleId))))
                throw new ArgumentException("Invalid logical cargo ladder route step.", nameof(ladderSection));

            LadderSection = ladderSection;
            CorridorSection = corridorSection;

            PassageId = passageId;
            FromModuleId = fromModuleId;
            ToModuleId = toModuleId;
            PassageType = passageType;
            Boundary = boundary;
        }
    }
}