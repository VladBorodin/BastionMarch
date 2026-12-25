using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Modules;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Логическая двумерная сетка внутреннего пространства бастиона.
    ///
    /// X определяет горизонтальную позицию.
    /// Deck определяет этаж, начиная с нулевого нижнего этажа.
    /// </summary>
    public sealed class BastionGrid
    {
        private readonly Dictionary<GridPosition, ModuleInstance>
            _modulesByCell = new();

        private readonly Dictionary<Guid, ModulePassage>
            _passagesById = new();

        private readonly Dictionary<
            GridBoundarySegment,
            ModulePassage> _passagesByBoundary = new();

        private readonly Dictionary<Guid, ModuleInstance>
            _modulesById = new();

        private readonly Dictionary<Guid, CompartmentDoor> _compartmentDoorsById = new();
        private readonly Dictionary<GridBoundarySegment, CompartmentDoor> _compartmentDoorsByBoundary = new();

        /// <summary>
        /// Every ordinary same-deck partition has exactly one door: either
        /// an installed module passage or a cell-addressed door. Materialize
        /// defaults on demand so constructing a very large grid stays cheap.
        /// </summary>
        public IReadOnlyCollection<CompartmentDoor> CompartmentDoors
        {
            get
            {
                foreach (var cell in HullMask.EnumerateCells())
                {
                    if (cell.X >= Width - 1)
                        continue;
                    TryGetCompartmentDoorAtBoundary(new GridBoundarySegment(cell,
                        new GridPosition(cell.X + 1, cell.Deck)), out _);
                }

                return _compartmentDoorsById.Values.OrderBy(door => door.Boundary.CellA.Deck)
                    .ThenBy(door => door.Boundary.CellA.X).ThenBy(door => door.Id).ToArray();
            }
        }

        public bool TryGetCompartmentDoor(Guid doorId, out CompartmentDoor door) =>
            _compartmentDoorsById.TryGetValue(doorId, out door);

        public bool TryGetCompartmentDoorAtBoundary(GridBoundarySegment boundary, out CompartmentDoor door)
        {
            if (_compartmentDoorsByBoundary.TryGetValue(boundary, out door))
                return true;
            if (!IsCompartmentDoorPartition(boundary.CellA, boundary.CellB) ||
                _passagesByBoundary.ContainsKey(boundary))
                return false;

            door = RegisterCompartmentDoor(boundary.CellA, boundary.CellB,
                ModulePassageTraversalMode.Bidirectional, isStandard: true);
            return true;
        }

        /// <summary>Replace an automatic standard door with an explicit one.</summary>
        public bool TryAddCompartmentDoor(GridPosition source, GridPosition target,
            ModulePassageTraversalMode mode, out CompartmentDoor door)
        {
            if (!Enum.IsDefined(typeof(ModulePassageTraversalMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            door = null;
            if (!IsCompartmentDoorPartition(source, target))
                return false;

            var boundary = new GridBoundarySegment(source, target);
            if (!TryGetCompartmentDoorAtBoundary(boundary, out var existing) || !existing.IsStandard)
                return false;

            ForgetCompartmentDoor(existing);
            door = RegisterCompartmentDoor(source, target, mode, isStandard: false);
            return true;
        }

        /// <summary>Remove an explicit replacement, restoring the mandatory standard door.</summary>
        public bool TryRemoveCompartmentDoor(Guid doorId, out CompartmentDoor door)
        {
            door = null;
            if (!_compartmentDoorsById.TryGetValue(doorId, out var installed) || installed.IsStandard)
                return false;

            ForgetCompartmentDoor(installed);
            door = installed;
            // Do not resurrect the previous door or its captured route ID.
            TryGetCompartmentDoorAtBoundary(installed.Boundary, out _);
            return true;
        }

        private CompartmentDoor RegisterCompartmentDoor(GridPosition source, GridPosition target,
            ModulePassageTraversalMode mode, bool isStandard)
        {
            var door = new CompartmentDoor(source, target, mode, isStandard);
            _compartmentDoorsById.Add(door.Id, door);
            _compartmentDoorsByBoundary.Add(door.Boundary, door);
            return door;
        }

        private void ForgetCompartmentDoor(CompartmentDoor door)
        {
            _compartmentDoorsById.Remove(door.Id);
            _compartmentDoorsByBoundary.Remove(door.Boundary);
        }

        internal bool TryGetCompartmentRoutePosition(GridPosition cell, out BrigadeTraversalPosition position)
        {
            position = default;
            if (!IsHullCell(cell))
                return false;
            if (!_modulesByCell.TryGetValue(cell, out var module))
            {
                position = BrigadeTraversalPosition.InEmptyCompartment(cell);
                return true;
            }

            // As with shaft access, a module-only position cannot select a
            // particular deck inside a tall module. Never guess its elevation.
            if (module.Definition.RequiresDeckAwareTraversal || module.Definition.Size.Height != 1)
                return false;
            position = BrigadeTraversalPosition.InModule(module.Id);
            return true;
        }

        private bool IsCompartmentDoorPartition(GridPosition source, GridPosition target)
        {
            if (source.Deck != target.Deck || Math.Abs((long)source.X - target.X) != 1L ||
                !IsHullCell(source) || !IsHullCell(target))
                return false;

            _modulesByCell.TryGetValue(source, out var first);
            _modulesByCell.TryGetValue(target, out var second);
            return (first == null || !first.Definition.RequiresDeckAwareTraversal) &&
                (second == null || !second.Definition.RequiresDeckAwareTraversal) &&
                (first == null || second == null || first.Id != second.Id);
        }

        private void RefreshCompartmentDoors()
        {
            // A cell-addressed door survives ordinary equipment replacement.
            // If construction removes its partition or replaces a side with
            // shaft geometry, the installed door is removed, never resurrected.
            foreach (var door in _compartmentDoorsById.Values.Where(door =>
                !IsCompartmentDoorPartition(door.SourceCell, door.TargetCell)).ToArray())
                ForgetCompartmentDoor(door);
        }

        // Separate routing-only links. Physical passage counts, boundary
        // lookup, armor and opening ownership never include these links.
        private readonly Dictionary<Guid, ModulePassage> _cargoCorridorsById = new();
        private readonly Dictionary<GridPosition, ModulePassage> _cargoCorridorsByCell = new();

        public IReadOnlyCollection<ModulePassage> CargoShaftCorridorPassages =>
            _cargoCorridorsByCell.Values.OrderBy(item => item.CorridorSection.Deck)
                .ThenBy(item => item.CorridorSection.ShaftCell.X).ToArray();

        private readonly Dictionary<Guid, ModulePassage> _cargoLaddersById = new();
        private readonly Dictionary<CargoShaftLandingAddress, ModulePassage> _cargoLaddersByLanding = new();

        public IReadOnlyCollection<ModulePassage> CargoShaftLadderPassages =>
            _cargoLaddersByLanding.Values.OrderBy(item => item.LadderSection.Lower.Address.Deck)
                .ThenBy(item => item.LadderSection.Lower.ShaftCell.X)
                .ThenBy(item => item.LadderSection.Side).ToArray();

        internal IEnumerable<ModulePassage> TraversalPassages =>
            _passagesById.Values.Concat(_cargoCorridorsById.Values).Concat(_cargoLaddersById.Values);

        private void RefreshCargoShaftRoutes()
        {
            if (_cargoCorridorsByCell.Count == 0 && _cargoLaddersByLanding.Count == 0 &&
                !_modulesById.Values.Any(module => module.Definition.RequiresDeckAwareTraversal))
                return;

            var decks = CargoShaftDeckTopology.Capture(this);
            RefreshCargoShaftLadders(decks);
            var sections = decks.Where(section => section.SupportsModuleOnlyBypass)
                .ToDictionary(section => section.ShaftCell);
            foreach (var cell in _cargoCorridorsByCell.Keys.ToArray())
            {
                var old = _cargoCorridorsByCell[cell];
                if (sections.TryGetValue(cell, out var section) &&
                    old.CorridorSection.ShaftModuleId == section.ShaftModuleId &&
                    old.SourceModuleId == section.LeftModuleId &&
                    old.TargetModuleId == section.RightModuleId)
                    continue;

                _cargoCorridorsByCell.Remove(cell);
                _cargoCorridorsById.Remove(old.Id);
            }

            foreach (var section in sections.Values)
            {
                if (_cargoCorridorsByCell.ContainsKey(section.ShaftCell))
                    continue;

                var corridor = new ModulePassage(section.LeftModuleId.Value, section.RightModuleId.Value,
                    section.LeftBoundary.Value, ModulePassageType.CargoShaftCorridor,
                    ModulePassageTraversalMode.Bidirectional, section);
                _cargoCorridorsByCell.Add(section.ShaftCell, corridor);
                _cargoCorridorsById.Add(corridor.Id, corridor);
            }
        }

        private void RefreshCargoShaftLadders(IReadOnlyList<CargoShaftDeckSection> decks)
        {
            // Module-only crew positions cannot represent a landing in an
            // empty cell or on a specific deck of a tall room.
            var sections = CargoShaftDeckTopology.CaptureLadders(decks)
                .Where(section => section.SupportsModuleOnlyTransition)
                .ToDictionary(section => section.Lower.Address);

            foreach (var address in _cargoLaddersByLanding.Keys.ToArray())
            {
                var old = _cargoLaddersByLanding[address];
                if (sections.TryGetValue(address, out var section) &&
                    old.SourceModuleId == section.Lower.AdjacentModuleId &&
                    old.TargetModuleId == section.Upper.AdjacentModuleId)
                    continue;

                _cargoLaddersByLanding.Remove(address);
                _cargoLaddersById.Remove(old.Id);
            }

            foreach (var section in sections.Values)
            {
                if (_cargoLaddersByLanding.ContainsKey(section.Lower.Address))
                    continue;

                var ladder = new ModulePassage(section.Lower.AdjacentModuleId.Value,
                    section.Upper.AdjacentModuleId.Value, section.ClimbBoundary,
                    ModulePassageType.Ladder, ModulePassageTraversalMode.Bidirectional,
                    ladderSection: section);
                _cargoLaddersByLanding.Add(section.Lower.Address, ladder);
                _cargoLaddersById.Add(ladder.Id, ladder);
            }
        }

        public int PassageCount =>
            _passagesById.Count;

        public IReadOnlyCollection<ModulePassage> Passages =>
            _passagesById
                .Values
                .OrderBy(passage => passage.Id)
                .ToArray();

        public int Width { get; }

        public int DeckCount { get; }

        public BastionHullMask HullMask { get; }

        public const int ShieldInstallationLimit = 12;

        // Count installed modules, including offline, destroyed and captured ones.
        public int ShieldInstallationUsed => _modulesById.Values.Sum(module => module.Definition.ShieldInstallationCost);
        public int ShieldInstallationRemaining => ShieldInstallationLimit - ShieldInstallationUsed;

        public int ModuleCount => _modulesById.Count;

        public IReadOnlyCollection<ModuleInstance> Modules =>
            _modulesById.Values.ToArray();

        public BastionGrid(int width, int deckCount, BastionHullMask hullMask = null)
        {
            if (width <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(width),
                    "Grid width must be greater than zero.");
            }

            if (deckCount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(deckCount),
                    "Deck count must be greater than zero.");
            }

            Width = width;
            DeckCount = deckCount;
            if (hullMask != null && (hullMask.Width != width || hullMask.DeckCount != deckCount))
                throw new ArgumentException("Hull mask must match grid dimensions.", nameof(hullMask));
            HullMask = hullMask ?? new BastionHullMask(width, deckCount);
        }

        public ModulePlacementResult TryPlaceModule(
            ModuleDefinition definition,
            GridPosition origin)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (!FitsWithinBounds(definition, origin))
            {
                return ModulePlacementResult.Failure(
                    ModulePlacementFailureReason.OutOfBounds);
            }

            IReadOnlyList<GridPosition> occupiedCells =
                CalculateOccupiedCells(definition, origin);

            if (occupiedCells.Any(cell => !IsHullCell(cell)))
                return ModulePlacementResult.Failure(ModulePlacementFailureReason.OutsideHull);

            if (definition.TryGetFeature<global::BastionMarch.Simulation.Modules.Features.ShieldModuleFeatureDefinition>(out var shield) &&
                !shield.SupportsGlobal)
            {
                var offset = shield.LocalEmitterOffset.Value;
                var emitter = new GridPosition(origin.X + offset.X, origin.Deck + offset.Deck);
                if (!BastionLocalShieldCoverage.HasAnyDirection(HullMask, emitter))
                    return ModulePlacementResult.Failure(ModulePlacementFailureReason.LocalShieldCoverageUnavailable);
            }

            bool intersectsAnotherModule =
                occupiedCells.Any(_modulesByCell.ContainsKey);

            if (intersectsAnotherModule)
            {
                return ModulePlacementResult.Failure(
                    ModulePlacementFailureReason.Occupied);
            }

            if (definition.ShieldInstallationCost > 0 &&
                definition.ShieldInstallationCost > ShieldInstallationRemaining)
                return ModulePlacementResult.Failure(ModulePlacementFailureReason.ShieldInstallationLimitExceeded);

            var module = new ModuleInstance(
                definition,
                origin);

            _modulesById.Add(module.Id, module);

            foreach (GridPosition cell in occupiedCells)
            {
                _modulesByCell.Add(cell, module);
            }

            RefreshCompartmentDoors();
            RefreshCargoShaftRoutes();
            return ModulePlacementResult.Success(module);
        }

        /// <summary>Structural compartments include unoccupied hull cells.</summary>
        public long CompartmentCount => HullMask.CellCount;

        public bool TryGetCompartment(GridPosition cell, out BastionCompartment compartment)
        {
            compartment = null;
            if (!IsHullCell(cell))
                return false;

            _modulesByCell.TryGetValue(cell, out var module);
            compartment = new BastionCompartment(cell, module);
            return true;
        }

        public IReadOnlyList<BastionCompartment> CaptureCompartments()
        {
            return Array.AsReadOnly(HullMask.EnumerateCells().Select(cell =>
            {
                _modulesByCell.TryGetValue(cell, out var module);
                return new BastionCompartment(cell, module);
            }).ToArray());
        }

        public bool TryGetModuleAt(
            GridPosition position,
            out ModuleInstance module)
        {
            return _modulesByCell.TryGetValue(
                position,
                out module);
        }

        public bool TryGetModule(
            Guid moduleId,
            out ModuleInstance module)
        {
            return _modulesById.TryGetValue(
                moduleId,
                out module);
        }

        public bool TryGetModuleAdjacencies(
            Guid moduleId,
            out IReadOnlyList<ModuleAdjacency> adjacencies)
        {
            if (!_modulesById.TryGetValue(
                    moduleId,
                    out ModuleInstance sourceModule))
            {
                adjacencies =
                    Array.Empty<ModuleAdjacency>();

                return false;
            }

            var boundariesByNeighbor =
                new Dictionary<
                    (Guid TargetModuleId, GridDirection Direction),
                    HashSet<GridBoundarySegment>>();

            IReadOnlyList<GridPosition> sourceCells =
                CalculateOccupiedCells(
                    sourceModule.Definition,
                    sourceModule.Position);

            foreach (GridPosition sourceCell in sourceCells)
            {
                CollectBoundaryContact(
                    sourceModule,
                    sourceCell,
                    new GridPosition(
                        sourceCell.X - 1,
                        sourceCell.Deck),
                    GridDirection.Left,
                    boundariesByNeighbor);

                CollectBoundaryContact(
                    sourceModule,
                    sourceCell,
                    new GridPosition(
                        sourceCell.X + 1,
                        sourceCell.Deck),
                    GridDirection.Right,
                    boundariesByNeighbor);

                CollectBoundaryContact(
                    sourceModule,
                    sourceCell,
                    new GridPosition(
                        sourceCell.X,
                        sourceCell.Deck - 1),
                    GridDirection.Down,
                    boundariesByNeighbor);

                CollectBoundaryContact(
                    sourceModule,
                    sourceCell,
                    new GridPosition(
                        sourceCell.X,
                        sourceCell.Deck + 1),
                    GridDirection.Up,
                    boundariesByNeighbor);
            }

            adjacencies =
                boundariesByNeighbor
                    .OrderBy(pair =>
                        pair.Key.Direction)
                    .ThenBy(pair =>
                        pair.Key.TargetModuleId)
                    .Select(pair =>
                        new ModuleAdjacency(
                            sourceModuleId:
                                sourceModule.Id,
                            targetModuleId:
                                pair.Key.TargetModuleId,
                            directionFromSource:
                                pair.Key.Direction,
                            sharedBoundaries:
                                pair.Value))
                    .ToArray();

            return true;
        }

        public bool TryGetModuleAdjacency(
            Guid sourceModuleId,
            Guid targetModuleId,
            out ModuleAdjacency adjacency)
        {
            adjacency = null;

            if (!TryGetModuleAdjacencies(
                    sourceModuleId,
                    out IReadOnlyList<ModuleAdjacency>
                        adjacencies))
            {
                return false;
            }

            adjacency =
                adjacencies.FirstOrDefault(
                    item =>
                        item.TargetModuleId ==
                        targetModuleId);

            return adjacency != null;
        }

        public bool TryRemoveModule(
            Guid moduleId,
            out ModuleInstance removedModule)
        {
            if (!_modulesById.TryGetValue(
                    moduleId,
                    out removedModule))
            {
                return false;
            }

            RemovePassagesForModule(
                moduleId);

            IReadOnlyList<GridPosition> occupiedCells =
                CalculateOccupiedCells(
                    removedModule.Definition,
                    removedModule.Position);

            foreach (GridPosition cell in occupiedCells)
            {
                if (_modulesByCell.TryGetValue(
                        cell,
                        out ModuleInstance occupant) &&
                    occupant.Id == moduleId)
                {
                    _modulesByCell.Remove(cell);
                }
            }

            _modulesById.Remove(moduleId);
            RefreshCompartmentDoors();
            RefreshCargoShaftRoutes();

            return true;
        }

        public bool IsHullCell(GridPosition position) => HullMask.Contains(position);

        // Rectangular coordinate bounds; not a test of constructive membership.
        public bool IsInsideGrid(GridPosition position)
        {
            return position.X >= 0 &&
                   position.X < Width &&
                   position.Deck >= 0 &&
                   position.Deck < DeckCount;
        }

        private static readonly
            IModulePassageTraversalPolicy
                DefaultTraversalPolicy =
                    new DefaultModulePassageTraversalPolicy();

        private bool FitsWithinBounds(
            ModuleDefinition definition,
            GridPosition origin)
        {
            if (!IsInsideGrid(origin))
            {
                return false;
            }

            return definition.Size.Width <= Width - origin.X &&
                   definition.Size.Height <= DeckCount - origin.Deck;
        }

        private void CollectBoundaryContact(
            ModuleInstance sourceModule,
            GridPosition sourceCell,
            GridPosition neighborCell,
            GridDirection direction,
            Dictionary<
                (Guid TargetModuleId, GridDirection Direction),
                HashSet<GridBoundarySegment>>
                    boundariesByNeighbor)
        {
            if (!_modulesByCell.TryGetValue(
                    neighborCell,
                    out ModuleInstance targetModule))
            {
                return;
            }

            if (targetModule.Id == sourceModule.Id)
            {
                return;
            }

            var key =
            (
                TargetModuleId: targetModule.Id,
                Direction: direction
            );

            if (!boundariesByNeighbor.TryGetValue(
                    key,
                    out HashSet<GridBoundarySegment>
                        boundaries))
            {
                boundaries =
                    new HashSet<GridBoundarySegment>();

                boundariesByNeighbor.Add(
                    key,
                    boundaries);
            }

            boundaries.Add(
                new GridBoundarySegment(
                    sourceCell,
                    neighborCell));
        }

        private static IReadOnlyList<GridPosition>
            CalculateOccupiedCells(
                ModuleDefinition definition,
                GridPosition origin)
        {
            var cells = new List<GridPosition>(
                definition.Size.CellCount);

            for (int deckOffset = 0;
                 deckOffset < definition.Size.Height;
                 deckOffset++)
            {
                for (int xOffset = 0;
                     xOffset < definition.Size.Width;
                     xOffset++)
                {
                    cells.Add(
                        new GridPosition(
                            origin.X + xOffset,
                            origin.Deck + deckOffset));
                }
            }

            return cells;
        }

        public ModulePassagePlacementResult TryAddPassage(
            Guid sourceModuleId,
            Guid targetModuleId,
            GridBoundarySegment boundary,
            ModulePassageType type,
            ModulePassageTraversalMode traversalMode)
        {
            if (!_modulesById.TryGetValue(
                    sourceModuleId, out ModuleInstance sourceModule))
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason
                        .SourceModuleNotFound);
            }

            if (!_modulesById.TryGetValue(
                    targetModuleId, out ModuleInstance targetModule))
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason
                        .TargetModuleNotFound);
            }

            if (sourceModuleId == targetModuleId)
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason
                        .SameModule);
            }

            ValidatePassageType(type);
            ValidateTraversalMode(traversalMode);

            if (!TryGetModuleAdjacency(
                    sourceModuleId,
                    targetModuleId,
                    out ModuleAdjacency adjacency))
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason
                        .ModulesNotAdjacent);
            }

            if (!adjacency.SharedBoundaries.Contains(
                    boundary))
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason
                        .BoundaryNotShared);
            }

            if (!IsPassageTypeCompatible(
                    type,
                    boundary))
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason
                        .PassageTypeIncompatibleWithBoundary);
            }

            if (_passagesByBoundary.ContainsKey(boundary) ||
                (_compartmentDoorsByBoundary.TryGetValue(boundary, out var existingDoor) && !existingDoor.IsStandard))
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason
                        .BoundaryAlreadyHasPassage);
            }

            // A module-only edge would collapse multiple shaft landings
            // into one graph node and allow a brigade to skip decks.
            // Keep the new footprint isolated until deck-aware edges exist.
            if (sourceModule.Definition.RequiresDeckAwareTraversal ||
                targetModule.Definition.RequiresDeckAwareTraversal)
            {
                return ModulePassagePlacementResult.Failure(
                    ModulePassagePlacementFailureReason.RequiresDeckAwareTraversal);
            }

            var passage =
                new ModulePassage(
                    sourceModuleId,
                    targetModuleId,
                    boundary,
                    type,
                    traversalMode);

            _passagesById.Add(
                passage.Id,
                passage);

            _passagesByBoundary.Add(
                boundary,
                passage);

            // The installed passage now owns this partition, including its
            // original state/cover contract. Never leave a second route around it.
            if (_compartmentDoorsByBoundary.TryGetValue(boundary, out var standard))
                ForgetCompartmentDoor(standard);

            return ModulePassagePlacementResult.Success(
                passage);
        }

        public bool TryGetPassage(
            Guid passageId,
            out ModulePassage passage)
        {
            return _passagesById.TryGetValue(passageId, out passage) ||
                _cargoCorridorsById.TryGetValue(passageId, out passage) ||
                _cargoLaddersById.TryGetValue(passageId, out passage);
        }

        public bool TryGetPassageAtBoundary(
            GridBoundarySegment boundary,
            out ModulePassage passage)
        {
            return _passagesByBoundary.TryGetValue(
                boundary,
                out passage);
        }

        public bool TryGetPassagesForModule(
            Guid moduleId,
            out IReadOnlyList<ModulePassage> passages)
        {
            if (!_modulesById.ContainsKey(
                    moduleId))
            {
                passages =
                    Array.Empty<ModulePassage>();

                return false;
            }

            passages =
                _passagesById
                    .Values
                    .Where(passage =>
                        passage.ConnectsModule(
                            moduleId))
                    .OrderBy(passage =>
                        passage.Boundary.CellA.Deck)
                    .ThenBy(passage =>
                        passage.Boundary.CellA.X)
                    .ThenBy(passage =>
                        passage.Id)
                    .ToArray();

            return true;
        }

        public bool TryRemovePassage(
            Guid passageId,
            out ModulePassage removedPassage)
        {
            if (!_passagesById.TryGetValue(
                    passageId,
                    out removedPassage))
            {
                return false;
            }

            _passagesById.Remove(
                passageId);

            _passagesByBoundary.Remove(
                removedPassage.Boundary);

            return true;
        }

        private static bool IsPassageTypeCompatible(
            ModulePassageType type,
            GridBoundarySegment boundary)
        {
            switch (type)
            {
                case ModulePassageType.Door:
                    return boundary.IsHorizontalPassage;

                case ModulePassageType.CargoShaftCorridor:
                    return false; // Derived only from the shaft deck topology.

                case ModulePassageType.Hatch:
                case ModulePassageType.Ladder:
                case ModulePassageType.Stairway:
                case ModulePassageType.Elevator:
                    return boundary.IsVerticalPassage;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(type));
            }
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

        private void RemovePassagesForModule(
            Guid moduleId)
        {
            Guid[] passageIds =
                _passagesById
                    .Values
                    .Where(passage =>
                        passage.ConnectsModule(
                            moduleId))
                    .Select(passage =>
                        passage.Id)
                    .ToArray();

            foreach (Guid passageId in passageIds)
            {
                TryRemovePassage(
                    passageId,
                    out _);
            }
        }

        public ModulePassageTraversalAssessment
            AssessPassageTraversal(
                Guid passageId,
                Guid fromModuleId,
                Guid toModuleId)
        {
            return AssessPassageTraversal(
                passageId,
                fromModuleId,
                toModuleId,
                DefaultTraversalPolicy);
        }

        public ModulePassageTraversalAssessment
            AssessPassageTraversal(
                Guid passageId,
                Guid fromModuleId,
                Guid toModuleId,
                IModulePassageTraversalPolicy policy)
        {
            if (policy == null)
            {
                throw new ArgumentNullException(
                    nameof(policy));
            }

            if (!TryGetPassage(passageId, out ModulePassage passage))
            {
                return
                    ModulePassageTraversalAssessment.Failure(
                        passageId,
                        fromModuleId,
                        toModuleId,
                        ModulePassageTraversalFailureReason
                            .PassageNotFound);
            }

            if (!_modulesById.TryGetValue(
                    fromModuleId,
                    out ModuleInstance fromModule))
            {
                return
                    ModulePassageTraversalAssessment.Failure(
                        passageId,
                        fromModuleId,
                        toModuleId,
                        ModulePassageTraversalFailureReason
                            .SourceModuleNotFound);
            }

            if (!_modulesById.TryGetValue(
                    toModuleId,
                    out ModuleInstance toModule))
            {
                return
                    ModulePassageTraversalAssessment.Failure(
                        passageId,
                        fromModuleId,
                        toModuleId,
                        ModulePassageTraversalFailureReason
                            .TargetModuleNotFound);
            }

            if (fromModuleId == toModuleId)
            {
                return
                    ModulePassageTraversalAssessment.Failure(
                        passageId,
                        fromModuleId,
                        toModuleId,
                        ModulePassageTraversalFailureReason
                            .SameModule);
            }

            if (!passage.ConnectsModule(
                    fromModuleId) ||
                !passage.ConnectsModule(
                    toModuleId))
            {
                return
                    ModulePassageTraversalAssessment.Failure(
                        passageId,
                        fromModuleId,
                        toModuleId,
                        ModulePassageTraversalFailureReason
                            .PassageDoesNotConnectModules);
            }

            var context =
                new ModulePassageTraversalContext(
                    passage,
                    fromModule,
                    toModule);

            ModulePassageTraversalAssessment assessment =
                policy.Evaluate(context);

            if (assessment == null)
            {
                throw new InvalidOperationException(
                    "Traversal policy returned null.");
            }

            return assessment;
        }

        public ModuleConnectivityGraph
            BuildTraversalGraph()
        {
            return BuildTraversalGraph(
                DefaultTraversalPolicy);
        }

        public ModuleConnectivityGraph
            BuildTraversalGraph(
                IModulePassageTraversalPolicy policy)
        {
            if (policy == null)
            {
                throw new ArgumentNullException(
                    nameof(policy));
            }

            var edges =
                new List<ModuleTraversalEdge>();

            IEnumerable<ModulePassage> orderedPassages =
                TraversalPassages
                    .OrderBy(passage =>
                        passage.Boundary.CellA.Deck)
                    .ThenBy(passage =>
                        passage.Boundary.CellA.X)
                    .ThenBy(passage =>
                        passage.Id);

            foreach (
                ModulePassage passage
                in orderedPassages)
            {
                AddTraversalEdgeIfAllowed(
                    passage,
                    passage.SourceModuleId,
                    passage.TargetModuleId,
                    policy,
                    edges);

                AddTraversalEdgeIfAllowed(
                    passage,
                    passage.TargetModuleId,
                    passage.SourceModuleId,
                    policy,
                    edges);
            }

            return new ModuleConnectivityGraph(
                _modulesById.Keys,
                edges);
        }

        private void AddTraversalEdgeIfAllowed(
            ModulePassage passage,
            Guid fromModuleId,
            Guid toModuleId,
            IModulePassageTraversalPolicy policy,
            ICollection<ModuleTraversalEdge> edges)
        {
            ModulePassageTraversalAssessment assessment =
                AssessPassageTraversal(
                    passage.Id,
                    fromModuleId,
                    toModuleId,
                    policy);

            if (!assessment.IsAllowed)
            {
                return;
            }

            edges.Add(
                new ModuleTraversalEdge(
                    passage,
                    fromModuleId,
                    toModuleId));
        }

        public ModuleRouteSearchResult FindModuleRoute(
            Guid sourceModuleId,
            Guid targetModuleId)
        {
            return ModuleRouteFinder.Find(
                this,
                sourceModuleId,
                targetModuleId,
                DefaultTraversalPolicy);
        }

        public ModuleRouteSearchResult FindModuleRoute(
            Guid sourceModuleId,
            Guid targetModuleId,
            IModulePassageTraversalPolicy policy)
        {
            return ModuleRouteFinder.Find(
                this,
                sourceModuleId,
                targetModuleId,
                policy);
        }
    }
}