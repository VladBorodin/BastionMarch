using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Bastions.Queries;
using BastionMarch.Simulation.Bastions.Protection;
using BastionMarch.Simulation.Bastions.Crew;

namespace BastionMarch.Simulation.Bastions
{
    /// <summary>
    /// Главная доменная сущность боевой машины.
    /// Bastion владеет сеткой и предоставляет операции над установленными
    /// модулями. Внешний код не должен самостоятельно поддерживать
    /// согласованность сетки и характеристик машины.
    /// </summary>
    public sealed class Bastion
    {
        private readonly BastionGrid _grid;
        private readonly BastionPhasePower _phasePower = new();
        // Shared domain grid for the ONE session-owned ammunition delivery manager.
        // Do not expose mutable grid state to Presentation or outside Simulation.
        internal BastionGrid ResourceSupplyGrid => _grid;

        // The live aggregate has exactly one phase-session owner. This is
        // instance identity, not a global reservation of the Bastion ID.
        private object _turnSessionOwner;
        private bool _managedByBattle;

        internal void BindBattleAuthority(object authority, Func<bool> isBattleFaulted)
        {
            RequireTurnSessionAuthority(authority);
            if (_turnSessionOwner == null || _managedByBattle)
                throw new InvalidOperationException("Invalid battle authority binding.");
            if (_crewPlacement.HasAnyNonModulePlacement)
                throw new InvalidOperationException("Brigades outside modules must return to modules before battle binding.");
            _phasePower.SetBattleFaultCheck(isBattleFaulted ?? throw new ArgumentNullException(nameof(isBattleFaulted)));
            _managedByBattle = true;
        }

        internal bool HasWeaponActionAuthority(object authority) =>
            HasBattleMutationAuthority(authority);

        internal bool HasCrewInjuryAuthority(object authority) =>
            HasBattleMutationAuthority(authority);

        // Weapon actions, injury commits and external transitions share the live owner.
        private bool HasBattleMutationAuthority(object authority) =>
            !_managedByBattle || ReferenceEquals(_turnSessionOwner, authority);

        internal void EnsureTurnSessionAvailable()
        {
            if (_turnSessionOwner != null)
                throw new InvalidOperationException("Bastion already has a turn session.");
        }

        // A resolver with independent clocks must not mutate an owned aggregate.
        internal void RequireTurnSessionAuthority(object authority)
        {
            if (_turnSessionOwner != null && !ReferenceEquals(_turnSessionOwner, authority))
                throw new InvalidOperationException("Use the owning session to resolve this Bastion phase.");
        }

        internal void ClaimTurnSession(object owner)
        {
            if (owner == null)
                throw new ArgumentNullException(nameof(owner));
            EnsureTurnSessionAvailable();
            _turnSessionOwner = owner;
        }

        // Only used when a battle constructor fails before publishing its
        // coordinator. Releasing a live session would lose its resource timeline.
        internal void ReleaseTurnSessionAfterFailedConstruction(object owner)
        {
            if (owner == null || !ReferenceEquals(_turnSessionOwner, owner))
                throw new InvalidOperationException("Turn session ownership mismatch.");
            _phasePower.SetBattleFaultCheck(null);
            _managedByBattle = false;
            _turnSessionOwner = null;
        }

        public Guid Id { get; }

        public string Name { get; }

        public int PassageCount =>
            _grid.PassageCount;

        public IReadOnlyCollection<ModulePassage> Passages =>
            _grid.Passages;

        public IReadOnlyCollection<ModulePassage> CargoShaftCorridorPassages =>
            _grid.CargoShaftCorridorPassages;

        public IReadOnlyCollection<ModulePassage> CargoShaftLadderPassages =>
            _grid.CargoShaftLadderPassages;

        public int Width => _grid.Width;

        public int DeckCount => _grid.DeckCount;

        public BastionHullMask HullMask => _grid.HullMask;

        public int ShieldInstallationLimit => BastionGrid.ShieldInstallationLimit;
        public int ShieldInstallationUsed => _grid.ShieldInstallationUsed;
        public int ShieldInstallationRemaining => _grid.ShieldInstallationRemaining;

        private readonly BastionHullProtection _hullProtection = new();

        public bool TryGetEmergencySeal(BastionHullFace face, out BastionEmergencySealState state) =>
            _hullProtection.TryGetEmergencySeal(face, out state);

        // Accept an already authorized/completed repair, not a phase order.
        public bool TryInstallEmergencySeal(BastionHullFace face, long maxIntegrity,
            out BastionEmergencySealState state)
        {
            if (maxIntegrity <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxIntegrity));
            state = null;
            var breach = BastionArmorBreachQuery.AssessExterior(this, face);
            return _hullProtection.TryInstallEmergencySeal(face, maxIntegrity, breach, out state);
        }

        // Accept already resolved loss. This does not consume weapon energy or repair armor.
        public bool TryApplyEmergencySealDamage(BastionHullFace face, long amount,
            out BastionEmergencySealState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            return _hullProtection.TryApplyEmergencySealDamage(face, amount, out state);
        }

        public ArmorLayerDefinition BaseArmorDefinition => _hullProtection.BaseArmorDefinition;

        public bool TryConfigureBaseArmor(ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            return _hullProtection.TryConfigureBaseArmor(definition);
        }

        public bool TryGetBaseArmor(BastionHullFace face, out ArmorLayerState state)
        {
            state = null;
            return BaseArmorDefinition != null && HullMask.IsExteriorFace(face) &&
                _hullProtection.TryGetBaseArmor(face, out state);
        }

        // Accept already resolved loss, not an incoming weapon profile.
        public bool TryApplyBaseArmorDamage(BastionHullFace face, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            state = null;
            return BaseArmorDefinition != null && HullMask.IsExteriorFace(face) &&
                _hullProtection.TryApplyBaseArmorDamage(face, amount, out state);
        }

        private readonly BastionPartitionProtection _partitionProtection = new();

        public bool TryConfigurePartitionIsolation(GridBoundarySegment boundary, BattleInteriorIsolationState declaredState)
        {
            if (declaredState != BattleInteriorIsolationState.Isolated &&
                declaredState != BattleInteriorIsolationState.NotIsolated)
                throw new ArgumentOutOfRangeException(nameof(declaredState));
            return _turnSessionOwner == null && BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionProtection.TryConfigureIsolation(boundary, declaredState);
        }

        public bool TryGetPartitionIsolation(GridBoundarySegment boundary, out BattleInteriorIsolationState declaredState)
        {
            declaredState = BattleInteriorIsolationState.Unknown;
            return BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionProtection.TryGetIsolation(boundary, out declaredState);
        }

        public ArmorLayerDefinition PartitionArmorDefinition => _partitionProtection.Definition;

        public bool TryConfigurePartitionArmor(ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            return _turnSessionOwner == null && _partitionProtection.TryConfigureArmor(definition);
        }

        public bool TryGetPartitionArmor(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            state = null;
            return PartitionArmorDefinition != null && BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionProtection.TryGetArmor(boundary, out state);
        }

        public bool TryApplyPartitionArmorDamage(GridBoundarySegment boundary, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            state = null;
            return PartitionArmorDefinition != null && BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionProtection.TryApplyArmorDamage(boundary, amount, out state);
        }

        public bool TryInstallPartitionReinforcement(GridBoundarySegment boundary, ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            return _turnSessionOwner == null && BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionProtection.TryInstallReinforcement(boundary, definition);
        }

        public bool TryGetPartitionReinforcement(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            state = null;
            return BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionProtection.TryGetReinforcement(boundary, out state);
        }

        public bool TryApplyPartitionReinforcementDamage(GridBoundarySegment boundary, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            state = null;
            return BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionProtection.TryApplyReinforcementDamage(boundary, amount, out state);
        }

        // Construction may explicitly remove a stored reinforcement even if a
        // multi-cell module currently hides its edge. No live-session reset.
        public bool TryRemovePartitionReinforcement(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            state = null;
            return _turnSessionOwner == null && _partitionProtection.TryRemoveReinforcement(boundary, out state);
        }

        public int AdditionalArmorPlateCount => _hullProtection.AdditionalArmorPlateCount;

        public bool TryInstallAdditionalArmorPlate(BastionHullFace face, ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            // Construction only. Do not allow a live session to replace a damaged plate.
            if (_turnSessionOwner != null || !HullMask.IsExteriorFace(face) ||
                _hullProtection.HasAdditionalArmorPlate(face) ||
                (TryGetEmergencySeal(face, out var seal) && !seal.IsDestroyed) ||
                _exteriorLayout.HasOpeningOnFace(face))
                return false;

            return _hullProtection.TryInstallAdditionalArmorPlate(face, definition);
        }

        public bool TryGetAdditionalArmorPlate(BastionHullFace face, out ArmorLayerState state) =>
            _hullProtection.TryGetAdditionalArmorPlate(face, out state);

        public bool TryApplyAdditionalArmorDamage(BastionHullFace face, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            return _hullProtection.TryApplyAdditionalArmorDamage(face, amount, out state);
        }

        public bool TryRemoveAdditionalArmorPlate(BastionHullFace face, out ArmorLayerState state)
        {
            state = null;
            return _turnSessionOwner == null && _hullProtection.TryRemoveAdditionalArmorPlate(face, out state);
        }

        private readonly BastionExteriorLayout _exteriorLayout = new();

        public int ExteriorAttachmentCount => _exteriorLayout.ExteriorAttachmentCount;
        public IReadOnlyList<BastionExteriorAttachment> ExteriorAttachments => _exteriorLayout.ExteriorAttachments;

        public bool TryInstallExteriorAttachment(BastionExteriorAttachment attachment)
        {
            if (attachment == null)
                throw new ArgumentNullException(nameof(attachment));
            if (attachment.Kind.IsRunningGear())
            {
                if (!TryGetModule(attachment.SocketBinding.ModuleId, out var drive) ||
                    drive.Definition.Type != ModuleType.MachineRoom ||
                    !drive.Definition.TryGetFeature<PropulsionFeatureDefinition>(out var motor))
                    return false;

                // Old single-cell fixtures predate typed gear and only accept tracks.
                var profile = motor.RunningGear ?? RunningGearProfile.Tracked;
                if (profile.Kind != attachment.Kind || drive.Definition.Size.Width != profile.DriveSize.Width ||
                    drive.Definition.Size.Height != profile.DriveSize.Height)
                    return false;

                int firstX = attachment.MountingFaces.Min(face => face.Cell.X);
                int count = attachment.MountingFaces.Count;
                if (firstX < 0 || firstX > Width - count ||
                    !HullMask.HasOpenHorizontalSpan(firstX, firstX + count, attachment.SocketBinding.Face.Cell.Deck,
                        GridDirection.Down))
                    return false;
            }
            return _exteriorLayout.TryInstallExteriorAttachment(attachment, HullMask.IsExteriorFace, IsExteriorSocketCompatible);
        }

        internal bool HasRunningGear(Guid driveId, BastionExteriorAttachmentKind kind) =>
            _exteriorLayout.HasRunningGear(driveId, kind);

        public bool TryGetExteriorAttachment(Guid id, out BastionExteriorAttachment attachment) =>
            _exteriorLayout.TryGetExteriorAttachment(id, out attachment);

        public bool TryRemoveExteriorAttachment(Guid id, out BastionExteriorAttachment attachment) =>
            _exteriorLayout.TryRemoveExteriorAttachment(id, out attachment);

        /// <summary>Construction-only configuration. Null cover explicitly
        /// describes a permanently uncovered opening and requires initiallyOpen.</summary>
        public bool TryConfigureExteriorOpeningProtection(Guid openingId,
            ArmorLayerDefinition coverDefinition, bool initiallyOpen)
        {
            if (coverDefinition == null && !initiallyOpen)
                throw new ArgumentException("An uncovered opening cannot be closed.", nameof(initiallyOpen));
            return _turnSessionOwner == null &&
                _exteriorLayout.TryConfigureExteriorOpeningProtection(openingId, coverDefinition, initiallyOpen);
        }

        public bool TryGetExteriorOpeningProtection(Guid openingId, out BastionExteriorOpeningProtection protection) =>
            _exteriorLayout.TryGetExteriorOpeningProtection(openingId, out protection);

        public bool TrySetExteriorOpeningCoverOpen(Guid openingId, bool isOpen) =>
            _exteriorLayout.TrySetExteriorOpeningCoverOpen(openingId, isOpen);

        // Damage to a cover across the opening, not damage to a retracted
        // cover elsewhere. Accept only already calculated integrity loss.
        public bool TryApplyExteriorOpeningCoverDamage(Guid openingId, long amount,
            out BastionExteriorOpeningProtection protection)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            return _exteriorLayout.TryApplyExteriorOpeningCoverDamage(openingId, amount, out protection);
        }

        public int ExteriorOpeningCount => _exteriorLayout.ExteriorOpeningCount;
        public IReadOnlyList<BastionExteriorOpening> ExteriorOpenings => _exteriorLayout.ExteriorOpenings;

        public bool TryInstallExteriorOpening(BastionExteriorOpening opening)
        {
            if (opening == null)
                throw new ArgumentNullException(nameof(opening));
            return _exteriorLayout.TryInstallExteriorOpening(opening, CanInstallExteriorOpeningOnFace, IsExteriorSocketCompatible);
        }

        private bool CanInstallExteriorOpeningOnFace(BastionHullFace face) =>
            HullMask.IsExteriorFace(face) && !_hullProtection.HasAdditionalArmorPlate(face) &&
            !(TryGetEmergencySeal(face, out var seal) && !seal.IsDestroyed);

        public bool TryGetExteriorOpening(Guid id, out BastionExteriorOpening opening) =>
            _exteriorLayout.TryGetExteriorOpening(id, out opening);

        public IReadOnlyList<BastionExteriorOpening> GetExteriorOpenings(BastionHullFace face) =>
            _exteriorLayout.GetExteriorOpenings(face);

        public bool TryRemoveExteriorOpening(Guid id, out BastionExteriorOpening opening)
        {
            // Prevent demolition/reinstallation from resetting configured
            // protection in a live simulation. Legacy openings retain their API.
            if (_turnSessionOwner != null && _exteriorLayout.HasOpeningProtection(id))
            {
                opening = null;
                return false;
            }
            return _exteriorLayout.TryRemoveExteriorOpening(id, out opening);
        }

        // Reservations are derived from installed elements, never duplicated in a registry.
        public bool IsExteriorSocketReserved(Guid moduleId, string socketKey) =>
            _exteriorLayout.IsExteriorSocketReserved(moduleId, socketKey);

        private bool IsExteriorSocketCompatible(BastionExteriorSocketBinding binding, ExteriorSocketFunction function) =>
            BastionExteriorSocketCompatibility.Assess(this, binding.ModuleId, binding.SocketKey,
                function, binding.Face) == BastionExteriorSocketCompatibilityResult.Compatible;

        private bool HasExteriorSocketBindings(Guid moduleId) => _exteriorLayout.HasExteriorSocketBindings(moduleId);

        public int ModuleCount => _grid.ModuleCount;

        public IReadOnlyCollection<ModuleInstance> Modules =>
            _grid.Modules;

        private readonly BastionCrewPlacement _crewPlacement = new();

        public int BrigadeCount => _crewPlacement.BrigadeCount;

        public IReadOnlyCollection<Brigade> Brigades => _crewPlacement.Brigades;

        public Bastion(
            string name,
            int width,
            int deckCount,
            BastionHullMask hullMask = null)
            : this(
                Guid.NewGuid(),
                name,
                width,
                deckCount,
                hullMask)
        {
        }

        public Bastion(
            Guid id,
            string name,
            int width,
            int deckCount,
            BastionHullMask hullMask = null)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException(
                    "Bastion id cannot be empty.",
                    nameof(id));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException(
                    "Bastion name cannot be empty.",
                    nameof(name));
            }

            Id = id;
            Name = name;
            _grid = new BastionGrid(width, deckCount, hullMask);
        }

        public ModulePlacementResult TryInstallModule(
            ModuleDefinition definition,
            GridPosition origin)
        {
            // An empty cell can now contain crew even without equipment. A
            // construction change must not silently erase that exact address.
            if (definition != null && origin.X >= 0 && origin.Deck >= 0 &&
                (long)origin.X + definition.Size.Width <= Width &&
                (long)origin.Deck + definition.Size.Height <= DeckCount &&
                _crewPlacement.HasBrigadesInEmptyFootprint(origin, definition.Size))
                return ModulePlacementResult.Failure(ModulePlacementFailureReason.Occupied);
            return _grid.TryPlaceModule(
                definition,
                origin);
        }

        public bool TryRemoveModule(
            Guid moduleId,
            out ModuleInstance removedModule)
        {
            if (!_grid.TryGetModule(
                    moduleId,
                    out ModuleInstance existingModule))
            {
                removedModule = null;
                return false;
            }

            // Reject before changing brigade placement or the grid.
            if (HasExteriorSocketBindings(moduleId) || _crewPlacement.HasBrigadesOnShaft(moduleId))
            {
                removedModule = null;
                return false;
            }

            Guid[] occupyingBrigadeIds =
                existingModule
                    .OccupyingBrigadeIds
                    .ToArray();

            foreach (Guid brigadeId in occupyingBrigadeIds)
            {
                _crewPlacement.ClearPlacement(
                    brigadeId,
                    existingModule);
            }

            return _grid.TryRemoveModule(
                moduleId,
                out removedModule);
        }

        public IReadOnlyCollection<CompartmentDoor> CompartmentDoors => _grid.CompartmentDoors;

        public bool TryInstallCompartmentDoor(GridPosition source, GridPosition target,
            ModulePassageTraversalMode mode, out CompartmentDoor door)
        {
            door = null;
            return _turnSessionOwner == null && _grid.TryAddCompartmentDoor(source, target, mode, out door);
        }

        public bool TryGetCompartmentDoor(Guid doorId, out CompartmentDoor door) =>
            _grid.TryGetCompartmentDoor(doorId, out door);

        public bool TryGetCompartmentDoorAtBoundary(GridBoundarySegment boundary, out CompartmentDoor door) =>
            _grid.TryGetCompartmentDoorAtBoundary(boundary, out door);

        public bool TryRemoveCompartmentDoor(Guid doorId, out CompartmentDoor door)
        {
            door = null;
            return _turnSessionOwner == null && _grid.TryRemoveCompartmentDoor(doorId, out door);
        }

        internal bool TryGetCompartmentRoutePosition(GridPosition cell, out BrigadeTraversalPosition position) =>
            _grid.TryGetCompartmentRoutePosition(cell, out position);

        public long CompartmentCount => _grid.CompartmentCount;

        public bool TryGetCompartment(GridPosition cell, out BastionCompartment compartment) =>
            _grid.TryGetCompartment(cell, out compartment);

        public IReadOnlyList<BastionCompartment> CaptureCompartments() => _grid.CaptureCompartments();

        public bool TryGetModuleAt(
            GridPosition position,
            out ModuleInstance module)
        {
            return _grid.TryGetModuleAt(
                position,
                out module);
        }

        public bool TryGetModuleAdjacencies(
            Guid moduleId,
            out IReadOnlyList<ModuleAdjacency> adjacencies)
        {
            return _grid.TryGetModuleAdjacencies(
                moduleId,
                out adjacencies);
        }

        public bool TryGetModuleAdjacency(
            Guid sourceModuleId,
            Guid targetModuleId,
            out ModuleAdjacency adjacency)
        {
            return _grid.TryGetModuleAdjacency(
                sourceModuleId,
                targetModuleId,
                out adjacency);
        }

        public bool TryGetModule(
            Guid moduleId,
            out ModuleInstance module)
        {
            return _grid.TryGetModule(
                moduleId,
                out module);
        }

        // Resolve the installed module and its actual hull; callers cannot
        // submit a detached shield snapshot or invent an emitter position.
        internal bool TryRequestShieldConfiguration(Guid moduleId, ShieldCoverageMode mode,
            GridDirection? direction, object authority)
        {
            RequireTurnSessionAuthority(authority);
            return TryGetModule(moduleId, out var module) &&
                module.TryRequestShieldConfiguration(HullMask, mode, direction);
        }

        public bool IsHullCell(GridPosition position) => _grid.IsHullCell(position);

        public bool IsInsideGrid(GridPosition position)
        {
            return _grid.IsInsideGrid(position);
        }

        public BastionDesignStatistics CalculateDesignStatistics() =>
            BastionDesignQueries.CalculateDesignStatistics(Modules.Select(module => module.Definition).ToArray());

        public BastionPowerBalance CalculateDesignPowerBalance() =>
            BastionDesignQueries.CalculateDesignPowerBalance(Modules.Select(module => module.Definition).ToArray());

        public BastionOperationalPowerBalance CalculateOperationalPowerBalance() =>
            BastionPowerPlanner.CalculateOperationalPowerBalance(Modules);

        /// <summary>
        /// Calculates the current distribution without changing any module mode.
        /// The coordinator can validate movement against these grants before commit.
        /// </summary>
        public BastionPowerDistributionResult PreviewPowerDistribution() =>
            BastionPowerPlanner.PreviewPowerDistribution(Modules);

        public BastionPowerDistributionResult ResolvePowerDistribution() =>
            _phasePower.ResolvePowerDistribution(Modules, _turnSessionOwner != null);

        // A frozen phase grant is an upper bound. A manual shutdown or an
        // unavailable module cannot be revived by the old allocation.
        internal static ModulePowerMode ResolveProjectedPowerMode(ModuleInstance module, ModulePowerAllocation allocation) =>
            BastionPowerPlanner.ResolveProjectedPowerMode(module, allocation);

        /// <summary>
        /// Returns the single owned grid budget for the specified phase.
        /// Repeated requests cannot generate additional energy.
        /// </summary>
        public PhaseGridEnergyBudget GetOrCreatePhaseGridEnergyBudget(
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase)
        {
            return GetOrCreatePhaseGridEnergyBudget(turnNumber, actionPhase,
                energyUnitsPerPowerUnitPerPhase, null);
        }

        internal PhaseGridEnergyBudget GetOrCreatePhaseGridEnergyBudget(
            int turnNumber, int actionPhase, long energyUnitsPerPowerUnitPerPhase, object authority) =>
            _phasePower.GetOrCreatePhaseGridEnergyBudget(Modules, turnNumber, actionPhase,
                energyUnitsPerPowerUnitPerPhase, authority, RequireTurnSessionAuthority);

        // Preview the same allocation that the phase will spend from. If a
        // budget has already been opened, it cannot be regenerated on retry.
        internal BastionPowerDistributionResult PreviewPhasePowerDistribution(int turnNumber, int actionPhase, long factor) =>
            _phasePower.PreviewPhasePowerDistribution(Modules, turnNumber, actionPhase, factor);

        // Only the battle coordinator commits the read-only prepared snapshot.
        // No user callbacks are run between preparation and this operation.
        internal void CommitPreparedPhasePower(int turnNumber, int actionPhase, long factor,
            BastionPowerDistributionResult distribution) =>
            _phasePower.CommitPreparedPhasePower(Modules, turnNumber, actionPhase, factor,
                distribution, RequireTurnSessionAuthority);

        internal bool OwnsPhaseGridEnergyBudget(PhaseGridEnergyBudget budget) =>
            _phasePower.OwnsPhaseGridEnergyBudget(budget);

        // An incompatible budget cannot be regenerated: it may already contain spent energy.
        internal bool HasIncompatibleCurrentPhaseBudget(int turnNumber, int actionPhase, long factor) =>
            _phasePower.HasIncompatibleCurrentPhaseBudget(turnNumber, actionPhase, factor);

        /// <summary>
        /// Charges installed accumulators, advances shields from the same
        /// remaining phase budget, and closes it. Returns accumulator energy only.
        /// </summary>
        public long ResolveAccumulatorCharging(
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase)
        {
            return ResolveAccumulatorCharging(turnNumber, actionPhase,
                energyUnitsPerPowerUnitPerPhase, null);
        }

        internal long ResolveAccumulatorCharging(
            int turnNumber, int actionPhase, long energyUnitsPerPowerUnitPerPhase, object authority)
        {
            RequireTurnSessionAuthority(authority);
            return _phasePower.ResolveAccumulatorCharging(Modules, turnNumber, actionPhase,
                energyUnitsPerPowerUnitPerPhase, authority, RequireTurnSessionAuthority);
        }

        public bool TryAddBrigade(Brigade brigade)
        {
            if (brigade == null)
            {
                throw new ArgumentNullException(nameof(brigade));
            }

            if (brigade.IsDisbanded)
            {
                return false;
            }

            return _crewPlacement.TryAddBrigade(brigade, this);
        }

        public bool TryGetBrigade(
            Guid brigadeId,
            out Brigade brigade)
        {
            return _crewPlacement.TryGetBrigade(
                brigadeId,
                out brigade);
        }

        public bool TryRemoveBrigade(
            Guid brigadeId,
            out Brigade removedBrigade)
        {
            if (IsBrigadeExternal(brigadeId))
            {
                removedBrigade = null;
                return false;
            }

            if (!_crewPlacement.TryGetBrigade(
                    brigadeId,
                    out removedBrigade))
            {
                return false;
            }

            if (_crewPlacement.TryGetLocation(
                    brigadeId,
                    out Guid moduleId))
            {
                if (_grid.TryGetModule(
                        moduleId,
                        out ModuleInstance module))
                {
                    _crewPlacement.ClearPlacement(
                        brigadeId,
                        module);
                }
                else
                {
                    _crewPlacement.ClearStalePlacement(
                        brigadeId);
                }
            }

            else if (_crewPlacement.HasLocation(brigadeId))
            {
                // An addressed internal position has no module occupancy mirror.
                _crewPlacement.ClearStalePlacement(brigadeId);
            }

            _crewPlacement.RemoveRegisteredBrigade(removedBrigade, this);

            return true;
        }

        public BrigadeOperationalResult TryDeployBrigadeToModule(
            Guid brigadeId,
            Guid moduleId)
        {
            if (!_crewPlacement.TryGetBrigade(
                    brigadeId,
                    out Brigade brigade))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotFound);
            }

            if (!_grid.TryGetModule(
                    moduleId,
                    out ModuleInstance module))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .ModuleNotFound);
            }

            if (brigade.IsDisbanded)
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeDisbanded);
            }

            if (IsBrigadeExternal(brigadeId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeAlreadyExternal);

            if (_crewPlacement.HasLocation(
                    brigadeId))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeAlreadyDeployed);
            }

            // The caller supplies only a module id, not a shaft landing.
            if (module.Definition.RequiresDeckAwareTraversal)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleUnavailable);

            return _crewPlacement.PlaceBrigadeInModule(brigade, module);
        }

        public BrigadeOperationalResult TryStartBrigadeWork(Guid brigadeId)
        {
            var assessment = BrigadeActionPlanner.AssessWorkStart(_grid, _crewPlacement, brigadeId);
            if (!assessment.IsSuccess)
            {
                // Preserve the command's legacy cleanup; assessment never mutates placement.
                if (assessment.FailureReason == BrigadeOperationalFailureReason.ModuleNotFound)
                    _crewPlacement.ClearStalePlacement(brigadeId);
                return assessment;
            }

            return _crewPlacement.StartWork(assessment.Brigade, assessment.Module);
        }

        public BrigadeOperationalResult TryStopBrigadeWork(
            Guid brigadeId)
        {
            if (!_crewPlacement.TryGetBrigade(
                    brigadeId,
                    out Brigade brigade))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotFound);
            }

            if (!_crewPlacement.TryGetLocation(
                    brigadeId,
                    out Guid moduleId))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotDeployed);
            }

            if (!_grid.TryGetModule(
                    moduleId,
                    out ModuleInstance module))
            {
                _crewPlacement.ClearStalePlacement(
                    brigadeId);

                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .ModuleNotFound);
            }

            if (!_crewPlacement.IsWorking(
                    brigadeId))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotWorking);
            }

            return _crewPlacement.StopWork(brigade, module);
        }

        public BrigadeOperationalResult TryUndeployBrigade(
            Guid brigadeId)
        {
            if (!_crewPlacement.TryGetBrigade(
                    brigadeId,
                    out Brigade brigade))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotFound);
            }

            if (!_crewPlacement.TryGetLocation(
                    brigadeId,
                    out Guid moduleId))
            {
                return BrigadeOperationalResult.Failure(_crewPlacement.HasLocation(brigadeId)
                    ? BrigadeOperationalFailureReason.ModuleUnavailable
                    : BrigadeOperationalFailureReason.BrigadeNotDeployed);
            }

            if (!_grid.TryGetModule(
                    moduleId,
                    out ModuleInstance module))
            {
                _crewPlacement.ClearStalePlacement(
                    brigadeId);

                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .ModuleNotFound);
            }

            _crewPlacement.ClearPlacement(
                brigadeId,
                module);

            return BrigadeOperationalResult.Success(
                brigade,
                module);
        }

        
        public BrigadeMoveAssessment AssessBrigadeMove(
            Guid brigadeId,
            Guid sourceModuleId,
            Guid targetModuleId,
            Guid passageId) =>
            BrigadeActionPlanner.AssessBrigadeMove(_grid, _crewPlacement, brigadeId,
                sourceModuleId, targetModuleId, passageId);

        /// <summary>
        /// Перемещает бригаду через проверенный соседний Passage.
        ///
        /// Успешное перемещение прекращает текущую работу,
        /// переносит occupancy и обновляет location.
        ///
        /// Работа в целевом модуле не запускается автоматически.
        /// </summary>
        public BrigadeMoveResult TryMoveBrigade(
            Guid brigadeId,
            Guid sourceModuleId,
            Guid targetModuleId,
            Guid passageId)
        {
            BrigadeMoveAssessment assessment = AssessBrigadeMove(
                brigadeId,
                sourceModuleId,
                targetModuleId,
                passageId);

            if (!assessment.IsAllowed)
            {
                return new BrigadeMoveResult(assessment);
            }

            ApplyAssessedBrigadeMove(assessment);
            return new BrigadeMoveResult(assessment);
        }
           
        public IReadOnlyList<BrigadeMoveResult> CommitAssessedBrigadeMoves(
            IEnumerable<BrigadeMoveAssessment> assessments)
        {
            return CommitBrigadePhaseActions(
                assessments,
                Array.Empty<BrigadeWorkStartRequest>());
        }

        /// <summary>
        /// Проверяет весь пакет перемещений и начал работы
        /// относительно общего исходного состояния Bastion.
        ///
        /// В M1 разные бригады не конкурируют за физическую
        /// вместимость рабочего места.
        /// </summary>
        public IReadOnlyList<BrigadeMoveResult> CommitBrigadePhaseActions(
            IEnumerable<BrigadeMoveAssessment> assessments,
            IEnumerable<BrigadeWorkStartRequest> workStarts) =>
            CommitBrigadePhaseActions(assessments, workStarts, null);

        internal IReadOnlyList<BrigadeMoveResult> CommitBrigadePhaseActions(
            IEnumerable<BrigadeMoveAssessment> assessments,
            IEnumerable<BrigadeWorkStartRequest> workStarts, object authority)
        {
            var (validatedMoves, requestedStarts) = PrepareBrigadePhaseActions(assessments, workStarts);
            if (validatedMoves.Any(item => item.IsAddressed))
            {
                // Addressed movement must be committed by the owning phase
                // resolver, never by a standalone retained assessment.
                if (authority == null || _turnSessionOwner == null)
                    throw new InvalidOperationException("Addressed moves require an owned turn phase.");
                RequireTurnSessionAuthority(authority);
            }

            var results = new List<BrigadeMoveResult>(validatedMoves.Length);

            foreach (BrigadeMoveAssessment assessment in validatedMoves.OrderBy(item => item.BrigadeId))
            {
                ApplyAssessedBrigadeMove(assessment);
                results.Add(new BrigadeMoveResult(assessment));
            }

            foreach (BrigadeWorkStartRequest request in requestedStarts.OrderBy(item => item.BrigadeId))
            {
                BrigadeOperationalResult result = TryStartBrigadeWork(request.BrigadeId);
                if (!result.IsSuccess)
                    throw new InvalidOperationException("Prepared work start could not be committed.");
            }

            return results.AsReadOnly();
        }

        // Read-only validation shared by battle preflight and the final domain commit.
        internal (BrigadeMoveAssessment[] Moves, BrigadeWorkStartRequest[] Starts) PrepareBrigadePhaseActions(
            IEnumerable<BrigadeMoveAssessment> assessments, IEnumerable<BrigadeWorkStartRequest> workStarts) =>
            BrigadeActionPlanner.PrepareBrigadePhaseActions(_grid, _crewPlacement, assessments, workStarts,
                AssessCargoShaftLadderMove, AssessCompartmentMove);

        private void ApplyAssessedBrigadeMove(BrigadeMoveAssessment assessment)
        {
            if (assessment.IsAddressed)
            {
                var from = assessment.LadderStep != null ? assessment.LadderStep.From : assessment.CompartmentStep.From;
                var to = assessment.LadderStep != null ? assessment.LadderStep.To : assessment.CompartmentStep.To;
                ModuleInstance addressedSource = null;
                ModuleInstance addressedTarget = null;
                if ((from.ModuleId.HasValue && !_grid.TryGetModule(from.ModuleId.Value, out addressedSource)) ||
                    (to.ModuleId.HasValue && !_grid.TryGetModule(to.ModuleId.Value, out addressedTarget)))
                    throw new InvalidOperationException("Prepared addressed endpoint disappeared.");

                _crewPlacement.MoveAddressed(assessment.BrigadeId, from, to, addressedSource, addressedTarget);
                return;
            }

            if (!_grid.TryGetModule(
                    assessment.SourceModuleId, out ModuleInstance source))
            {
                throw new InvalidOperationException(
                    "Source module disappeared during move.");
            }

            if (!_grid.TryGetModule(
                    assessment.TargetModuleId, out ModuleInstance target))
            {
                throw new InvalidOperationException(
                    "Target module disappeared during move.");
            }

            _crewPlacement.MoveBrigade(assessment.BrigadeId, source, target);
        }

        /// <summary>
        /// Read-only runtime validation of a proposed ladder phase against
        /// the brigade's actual position, occupancy and current topology.
        /// </summary>
        public BrigadeMoveAssessment AssessCargoShaftLadderMove(Guid brigadeId, CargoShaftLadderPhaseStep step)
        {
            if (brigadeId == Guid.Empty)
                throw new ArgumentException("Brigade id cannot be empty.", nameof(brigadeId));
            if (step == null)
                throw new ArgumentNullException(nameof(step));
            return BrigadeMoveAssessment.ForLadder(brigadeId, step,
                AssessAddressedMove(brigadeId, step.From, step.To,
                    () => CargoShaftLadderPhaseRouter.IsStepCurrent(this, step)));
        }

        public BrigadeMoveAssessment AssessCompartmentMove(Guid brigadeId, CompartmentPhaseStep step)
        {
            if (brigadeId == Guid.Empty)
                throw new ArgumentException("Brigade id cannot be empty.", nameof(brigadeId));
            if (step == null)
                throw new ArgumentNullException(nameof(step));
            return BrigadeMoveAssessment.ForCompartment(brigadeId, step,
                AssessAddressedMove(brigadeId, step.From, step.To, () => step.IsCurrent(this)));
        }

        private BrigadeMoveFailureReason AssessAddressedMove(Guid brigadeId, BrigadeTraversalPosition from,
            BrigadeTraversalPosition to, Func<bool> stepIsCurrent)
        {
            // Non-module casualty/boarding integration is not yet modelled.
            // These orders remain exclusive to the owning standalone session.
            if (_managedByBattle || _turnSessionOwner == null)
                return BrigadeMoveFailureReason.PassageTraversalRejected;
            if (!_crewPlacement.TryGetBrigade(brigadeId, out var brigade))
                return BrigadeMoveFailureReason.BrigadeNotFound;
            if (brigade.IsDisbanded)
                return BrigadeMoveFailureReason.BrigadeDisbanded;
            if (!_crewPlacement.TryGetPosition(brigadeId, out var current))
                return BrigadeMoveFailureReason.BrigadeNotDeployed;
            if (!current.Equals(from))
                return BrigadeMoveFailureReason.SourceMismatch;

            if (from.ModuleId.HasValue)
            {
                if (!_grid.TryGetModule(from.ModuleId.Value, out var source))
                    return BrigadeMoveFailureReason.SourceModuleNotFound;
                if (!source.OccupyingBrigadeIds.Contains(brigadeId))
                    return BrigadeMoveFailureReason.SourceOccupancyMissing;
                if (_crewPlacement.IsWorking(brigadeId) != source.WorkingBrigadeIds.Contains(brigadeId))
                    return BrigadeMoveFailureReason.WorkingStateInconsistent;
            }
            else if (_crewPlacement.IsWorking(brigadeId))
                return BrigadeMoveFailureReason.WorkingStateInconsistent;

            if (to.ModuleId.HasValue)
            {
                if (!_grid.TryGetModule(to.ModuleId.Value, out var target))
                    return BrigadeMoveFailureReason.TargetModuleNotFound;
                if (target.OccupyingBrigadeIds.Contains(brigadeId) ||
                    target.WorkingBrigadeIds.Contains(brigadeId))
                    return BrigadeMoveFailureReason.TargetAlreadyOccupied;
            }

            return stepIsCurrent() ? BrigadeMoveFailureReason.None : BrigadeMoveFailureReason.PassageTraversalRejected;
        }

        // Unlike the legacy module-only query, both a landing and an empty
        // compartment are internal deployed positions without a work-capable module.
        public bool TryGetBrigadeTraversalPosition(Guid brigadeId, out BrigadeTraversalPosition position) =>
            _crewPlacement.TryGetPosition(brigadeId, out position);

        public bool TryGetBrigadeLocation(
            Guid brigadeId,
            out ModuleInstance module)
        {
            if (!_crewPlacement.TryGetLocation(
                    brigadeId,
                    out Guid moduleId))
            {
                module = null;
                return false;
            }

            return _grid.TryGetModule(
                moduleId,
                out module);
        }

        public bool IsBrigadeExternal(Guid brigadeId)
        {
            return _crewPlacement.IsExternal(brigadeId);
        }

        // Low-level placement transition. In a managed battle only the owning
        // session may pair this with spatial roster publication in the same phase.
        public BrigadeOperationalResult TrySendBrigadeOutside(Guid brigadeId, Guid sourceModuleId, Guid externalParticipantId)
        {
            return TrySendBrigadeOutside(brigadeId, sourceModuleId, externalParticipantId, null);
        }

        internal BrigadeOperationalResult TrySendBrigadeOutside(Guid brigadeId, Guid sourceModuleId,
            Guid externalParticipantId, object authority)
        {
            if (!HasBattleMutationAuthority(authority))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BattleAuthorityRequired);

            if (externalParticipantId == Guid.Empty || externalParticipantId == Id)
                throw new ArgumentException("Invalid external participant id.", nameof(externalParticipantId));

            if (!_crewPlacement.TryGetBrigade(brigadeId, out Brigade brigade))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotFound);

            if (brigade.IsDisbanded)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeDisbanded);

            if (IsBrigadeExternal(brigadeId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeAlreadyExternal);

            if (_crewPlacement.HasExternalParticipant(externalParticipantId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ExternalParticipantAlreadyAssigned);

            if (!_crewPlacement.TryGetLocation(brigadeId, out Guid actualModuleId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotDeployed);

            if (actualModuleId != sourceModuleId)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.SourceModuleMismatch);

            if (!_grid.TryGetModule(sourceModuleId, out ModuleInstance module))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleNotFound);

            if (module.TechnicalState == ModuleTechnicalState.Destroyed || module.ControlState != ModuleControlState.Friendly)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleUnavailable);

            return _crewPlacement.SendOutside(brigade, module, externalParticipantId);
        }

        // Return the same surviving brigade. No replacement or reinforcement.
        public BrigadeOperationalResult TryReturnBrigadeFromOutside(Guid brigadeId, Guid externalParticipantId, Guid targetModuleId)
        {
            return TryReturnBrigadeFromOutside(brigadeId, externalParticipantId, targetModuleId, null);
        }

        internal BrigadeOperationalResult TryReturnBrigadeFromOutside(Guid brigadeId, Guid externalParticipantId,
            Guid targetModuleId, object authority)
        {
            if (!HasBattleMutationAuthority(authority))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BattleAuthorityRequired);

            if (!_crewPlacement.TryGetBrigade(brigadeId, out Brigade brigade))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotFound);

            if (!_crewPlacement.TryGetExternalParticipant(brigadeId, out Guid actualParticipantId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotExternal);

            if (actualParticipantId != externalParticipantId)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ExternalParticipantMismatch);

            if (brigade.IsDisbanded)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeDisbanded);

            if (!_grid.TryGetModule(targetModuleId, out ModuleInstance module))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleNotFound);

            if (module.Definition.RequiresDeckAwareTraversal ||
                module.TechnicalState == ModuleTechnicalState.Destroyed || module.ControlState != ModuleControlState.Friendly)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleUnavailable);

            if (_crewPlacement.HasLocation(brigadeId))
                throw new InvalidOperationException("External brigade has an internal placement.");

            return _crewPlacement.ReturnFromOutside(brigade, module);
        }

        // Casualties are applied to Brigade itself. Clear the external binding
        // only after total loss, in coordination with removal of its spatial object.
        public bool TryCompleteExternalBrigadeLoss(Guid brigadeId, Guid externalParticipantId)
        {
            return TryCompleteExternalBrigadeLoss(brigadeId, externalParticipantId, null);
        }

        internal bool TryCompleteExternalBrigadeLoss(Guid brigadeId, Guid externalParticipantId, object authority)
        {
            if (!HasBattleMutationAuthority(authority))
                return false;

            if (!_crewPlacement.TryGetBrigade(brigadeId, out Brigade brigade) || !brigade.IsDisbanded ||
                !_crewPlacement.TryGetExternalParticipant(brigadeId, out Guid actualParticipantId) ||
                actualParticipantId != externalParticipantId)
                return false;

            return _crewPlacement.CompleteExternalLoss(brigadeId);
        }

        public bool TryGetBrigadeOperationalState(Guid brigadeId, out BrigadeOperationalState state) =>
            _crewPlacement.TryGetOperationalState(brigadeId, out state);

        public ModuleStaffingAssessment CalculateModuleStaffing(
            Guid moduleId)
        {
            if (!_grid.TryGetModule(
                    moduleId,
                    out ModuleInstance module))
            {
                throw new KeyNotFoundException(
                    $"Module '{moduleId}' was not found.");
            }

            return BastionCrewQueries.CalculateModuleStaffing(module, FindBrigadeForQuery);
        }

        private Brigade FindBrigadeForQuery(Guid brigadeId) =>
            _crewPlacement.TryGetBrigade(brigadeId, out var brigade) ? brigade : null;

        public BastionCrewRequirements CalculateCrewRequirements() =>
            BastionDesignQueries.CalculateCrewRequirements(Modules.Select(module => module.Definition).ToArray());

        public BastionCrewCapacity CalculateCrewCapacity() =>
            BastionDesignQueries.CalculateCrewCapacity(Modules.Select(module => module.Definition).ToArray());

        public BastionCrewRosterSummary CalculateCrewRosterSummary() =>
            BastionCrewQueries.CalculateCrewRosterSummary(Brigades);

        public ModuleWorkEfficiencyAssessment
            CalculateModuleWorkEfficiency(
                Guid moduleId,
                BrigadeWorkProfileCatalog profileCatalog)
        {
            if (profileCatalog == null)
            {
                throw new ArgumentNullException(
                    nameof(profileCatalog));
            }

            if (!_grid.TryGetModule(
                    moduleId,
                    out ModuleInstance module))
            {
                throw new KeyNotFoundException(
                    $"Module '{moduleId}' was not found.");
            }

            return BastionCrewQueries.CalculateModuleWorkEfficiency(module, FindBrigadeForQuery, profileCatalog);
        }

        public ModuleOperationalAssessment
            CalculateModuleOperationalAssessment(
                Guid moduleId,
                BrigadeWorkProfileCatalog profileCatalog)
        {
            if (profileCatalog == null)
            {
                throw new ArgumentNullException(
                    nameof(profileCatalog));
            }

            if (!_grid.TryGetModule(
                    moduleId,
                    out ModuleInstance module))
            {
                throw new KeyNotFoundException(
                    $"Module '{moduleId}' was not found.");
            }

            return BastionCrewQueries.CalculateModuleOperationalAssessment(module, FindBrigadeForQuery, profileCatalog);
        }

        public ModulePassagePlacementResult
            TryInstallPassage(
                Guid sourceModuleId,
                Guid targetModuleId,
                GridBoundarySegment boundary,
                ModulePassageType type,
                ModulePassageTraversalMode traversalMode)
        {
            return _grid.TryAddPassage(
                sourceModuleId,
                targetModuleId,
                boundary,
                type,
                traversalMode);
        }

        public bool TryGetPassage(
            Guid passageId,
            out ModulePassage passage)
        {
            return _grid.TryGetPassage(
                passageId,
                out passage);
        }

        /// <summary>Construction-only, one-time protection of an installed door or hatch.
        /// Offsets increase along the canonical boundary, independent of traversal direction.</summary>
        public bool TryConfigurePassageProtection(Guid passageId, decimal startOffset, decimal endOffset,
            ArmorLayerDefinition coverDefinition)
        {
            if (_turnSessionOwner != null || !TryGetPassage(passageId, out var passage))
                return false;
            return passage.TryConfigureProtection(startOffset, endOffset, coverDefinition);
        }

        public bool TryApplyPassageCoverDamage(Guid passageId, long amount, out ArmorLayerState cover)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            cover = null;
            return TryGetPassage(passageId, out var passage) && passage.TryApplyCoverDamage(amount, out cover);
        }

        public bool TryGetPassageAtBoundary(
            GridBoundarySegment boundary,
            out ModulePassage passage)
        {
            return _grid.TryGetPassageAtBoundary(
                boundary,
                out passage);
        }

        public bool TryGetPassagesForModule(
            Guid moduleId,
            out IReadOnlyList<ModulePassage> passages)
        {
            return _grid.TryGetPassagesForModule(
                moduleId,
                out passages);
        }

        public bool TryRemovePassage(
            Guid passageId,
            out ModulePassage removedPassage)
        {
            return _grid.TryRemovePassage(
                passageId,
                out removedPassage);
        }

        public ModulePassageTraversalAssessment
            AssessPassageTraversal(
                Guid passageId,
                Guid fromModuleId,
                Guid toModuleId)
        {
            return _grid.AssessPassageTraversal(
                passageId,
                fromModuleId,
                toModuleId);
        }

        public ModulePassageTraversalAssessment
            AssessPassageTraversal(
                Guid passageId,
                Guid fromModuleId,
                Guid toModuleId,
                IModulePassageTraversalPolicy policy)
        {
            return _grid.AssessPassageTraversal(
                passageId,
                fromModuleId,
                toModuleId,
                policy);
        }

        public ModuleConnectivityGraph
            BuildTraversalGraph()
        {
            return _grid.BuildTraversalGraph();
        }

        public ModuleConnectivityGraph
            BuildTraversalGraph(
                IModulePassageTraversalPolicy policy)
        {
            return _grid.BuildTraversalGraph(
                policy);
        }

        public ModuleRouteSearchResult FindModuleRoute(
            Guid sourceModuleId,
            Guid targetModuleId)
        {
            return _grid.FindModuleRoute(
                sourceModuleId,
                targetModuleId);
        }

        public ModuleRouteSearchResult FindModuleRoute(
            Guid sourceModuleId,
            Guid targetModuleId,
            IModulePassageTraversalPolicy policy)
        {
            return _grid.FindModuleRoute(
                sourceModuleId,
                targetModuleId,
                policy);
        }
    }
}
