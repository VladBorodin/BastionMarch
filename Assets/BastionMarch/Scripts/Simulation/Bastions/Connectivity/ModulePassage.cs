using System;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Конкретный переход, установленный на участке
    /// общей границы двух модулей.
    /// </summary>
    public sealed class ModulePassage
    {
        public Guid Id { get; }

        public Guid SourceModuleId { get; }

        public Guid TargetModuleId { get; }

        public GridBoundarySegment Boundary { get; }

        public ModulePassageType Type { get; }

        // Logical transit adapter for the existing route/order IDs.
        // Never indexed as a physical passage at either boundary.
        public CargoShaftDeckSection CorridorSection { get; }
        public CargoShaftLadderSection LadderSection { get; }
        public bool IsCargoShaftCorridor => CorridorSection != null;
        public bool IsCargoShaftLadder => LadderSection != null;

        public ModulePassageTraversalMode TraversalMode
        {
            get;
        }

        public ModulePassageState State
        {
            get;
            private set;
        }

        // A missing cover means unconfigured combat protection, not an open interval.
        public ArmorLayerState Cover { get; private set; }
        public decimal? StartOffset { get; private set; }
        public decimal? EndOffset { get; private set; }

        internal bool TryConfigureProtection(decimal startOffset, decimal endOffset,
            ArmorLayerDefinition coverDefinition)
        {
            if (coverDefinition == null)
                throw new ArgumentNullException(nameof(coverDefinition));
            if (startOffset < 0m || startOffset >= 1m)
                throw new ArgumentOutOfRangeException(nameof(startOffset));
            if (endOffset <= startOffset || endOffset > 1m)
                throw new ArgumentOutOfRangeException(nameof(endOffset));
            if (Cover != null || State == ModulePassageState.Destroyed ||
                (Type != ModulePassageType.Door && Type != ModulePassageType.Hatch) ||
                (Type == ModulePassageType.Door && startOffset != 0m))
                return false;

            Cover = new ArmorLayerState(coverDefinition);
            StartOffset = startOffset;
            EndOffset = endOffset;
            return true;
        }

        internal bool TryApplyCoverDamage(long amount, out ArmorLayerState cover)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            cover = null;
            if (Cover == null || (State != ModulePassageState.Closed && State != ModulePassageState.Locked))
                return false;
            Cover = Cover.WithIntegrityDamage(amount);
            if (Cover.IsDestroyed)
                SetState(ModulePassageState.Destroyed);
            cover = Cover;
            return true;
        }

        internal ModulePassage(
            Guid sourceModuleId,
            Guid targetModuleId,
            GridBoundarySegment boundary,
            ModulePassageType type,
            ModulePassageTraversalMode traversalMode,
            CargoShaftDeckSection corridorSection = null,
            CargoShaftLadderSection ladderSection = null)
        {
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
                    "A passage must connect two different modules.",
                    nameof(targetModuleId));
            }

            ValidatePassageType(type);
            ValidateTraversalMode(traversalMode);
            if ((type == ModulePassageType.CargoShaftCorridor) != (corridorSection != null))
                throw new ArgumentException("Cargo corridor type requires a structural section.", nameof(corridorSection));
            if (corridorSection != null &&
                (!corridorSection.SupportsModuleOnlyBypass ||
                 corridorSection.LeftModuleId != sourceModuleId ||
                 corridorSection.RightModuleId != targetModuleId ||
                 !Nullable.Equals(corridorSection.LeftBoundary, (GridBoundarySegment?)boundary) ||
                 traversalMode != ModulePassageTraversalMode.Bidirectional))
                throw new ArgumentException("Invalid cargo corridor endpoints.", nameof(corridorSection));

            if (ladderSection != null &&
                (type != ModulePassageType.Ladder || corridorSection != null ||
                 !ladderSection.SupportsModuleOnlyTransition ||
                 ladderSection.Lower.AdjacentModuleId != sourceModuleId ||
                 ladderSection.Upper.AdjacentModuleId != targetModuleId ||
                 !ladderSection.ClimbBoundary.Equals(boundary) ||
                 traversalMode != ModulePassageTraversalMode.Bidirectional))
                throw new ArgumentException("Invalid logical cargo ladder endpoints.", nameof(ladderSection));

            LadderSection = ladderSection;
            CorridorSection = corridorSection;
            Id = Guid.NewGuid();

            SourceModuleId =
                sourceModuleId;

            TargetModuleId =
                targetModuleId;

            Boundary = boundary;
            Type = type;
            TraversalMode = traversalMode;

            State =
                ModulePassageState.Open;
        }

        public bool ConnectsModule(
            Guid moduleId)
        {
            return moduleId == SourceModuleId ||
                   moduleId == TargetModuleId;
        }

        public Guid GetOtherModuleId(
            Guid moduleId)
        {
            if (moduleId == SourceModuleId)
            {
                return TargetModuleId;
            }

            if (moduleId == TargetModuleId)
            {
                return SourceModuleId;
            }

            throw new ArgumentException(
                "The module is not connected by this passage.",
                nameof(moduleId));
        }

        /// <summary>
        /// Проверяет только конструктивное направление.
        ///
        /// Состояние, питание, огонь и другие блокировки
        /// здесь намеренно не учитываются.
        /// </summary>
        public bool AllowsDirection(
            Guid fromModuleId,
            Guid toModuleId)
        {
            if (fromModuleId == SourceModuleId &&
                toModuleId == TargetModuleId)
            {
                return TraversalMode !=
                    ModulePassageTraversalMode
                        .TargetToSourceOnly;
            }

            if (fromModuleId == TargetModuleId &&
                toModuleId == SourceModuleId)
            {
                return TraversalMode !=
                    ModulePassageTraversalMode
                        .SourceToTargetOnly;
            }

            return false;
        }

        public void SetState(
            ModulePassageState state)
        {
            if (!Enum.IsDefined(
                    typeof(ModulePassageState),
                    state))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(state));
            }

            // Configured protection and passage state must not disagree.
            // Legacy passages keep their existing unrestricted state API.
            if (Cover != null)
            {
                if (Cover.IsDestroyed && state != ModulePassageState.Destroyed)
                    throw new InvalidOperationException("Destroyed passage cover cannot be restored by a state change.");
                if (state == ModulePassageState.Destroyed)
                    Cover = Cover.WithIntegrityDamage(Cover.CurrentIntegrity);
            }
            State = state;
        }

        private static void ValidatePassageType(
            ModulePassageType type)
        {
            if (!Enum.IsDefined(
                    typeof(ModulePassageType),
                    type))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(type));
            }
        }

        private static void ValidateTraversalMode(
            ModulePassageTraversalMode traversalMode)
        {
            if (!Enum.IsDefined(
                    typeof(ModulePassageTraversalMode),
                    traversalMode))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(traversalMode));
            }
        }
    }
}