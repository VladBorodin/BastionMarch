using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Crew;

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
        private int _lastAccumulatorChargeTurnNumber;
        private int _lastAccumulatorChargeActionPhase;
        private PhaseGridEnergyBudget _phaseGridEnergyBudget;
        // Shared domain grid for the ONE session-owned ammunition delivery manager.
        // Do not expose mutable grid state to Presentation or outside Simulation.
        internal BastionGrid ResourceSupplyGrid => _grid;

        // The live aggregate has exactly one phase-session owner. This is
        // instance identity, not a global reservation of the Bastion ID.
        private object _turnSessionOwner;
        private bool _managedByBattle;

        internal void BindBattleAuthority(object authority)
        {
            RequireTurnSessionAuthority(authority);
            if (_turnSessionOwner == null || _managedByBattle)
                throw new InvalidOperationException("Invalid battle authority binding.");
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
            _managedByBattle = false;
            _turnSessionOwner = null;
        }

        public Guid Id { get; }

        public string Name { get; }

        public int PassageCount =>
            _grid.PassageCount;

        public IReadOnlyCollection<ModulePassage> Passages =>
            _grid.Passages;

        public int Width => _grid.Width;

        public int DeckCount => _grid.DeckCount;

        public BastionHullMask HullMask => _grid.HullMask;

        public int ShieldInstallationLimit => BastionGrid.ShieldInstallationLimit;
        public int ShieldInstallationUsed => _grid.ShieldInstallationUsed;
        public int ShieldInstallationRemaining => _grid.ShieldInstallationRemaining;

        private ArmorLayerDefinition _baseArmorDefinition;
        // Untouched faces share the definition, not mutable integrity. Only
        // damaged faces need a stored snapshot; configuration cannot reset them.
        private readonly Dictionary<BastionHullFace, ArmorLayerState> _baseArmorDamage = new();

        // A temporary seal is not a layer of armor. Store only explicitly installed seals.
        private readonly Dictionary<BastionHullFace, BastionEmergencySealState> _emergencySeals = new();

        public bool TryGetEmergencySeal(BastionHullFace face, out BastionEmergencySealState state) =>
            _emergencySeals.TryGetValue(face, out state);

        // Accept an already authorized/completed repair, not a phase order.
        public bool TryInstallEmergencySeal(BastionHullFace face, long maxIntegrity,
            out BastionEmergencySealState state)
        {
            if (maxIntegrity <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxIntegrity));
            state = null;
            var breach = BastionArmorBreachQuery.AssessExterior(this, face);
            // A face with a declared opening needs interval-specific repair rules.
            if (!breach.IsBreached || breach.HasOpening || breach.IsEmergencySealed)
                return false;
            state = new BastionEmergencySealState(maxIntegrity);
            _emergencySeals[face] = state;
            return true;
        }

        // Accept already resolved loss. This does not consume weapon energy or repair armor.
        public bool TryApplyEmergencySealDamage(BastionHullFace face, long amount,
            out BastionEmergencySealState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            state = null;
            if (!TryGetEmergencySeal(face, out var current) || current.IsDestroyed)
                return false;
            state = current.WithIntegrityDamage(amount);
            _emergencySeals[face] = state;
            return true;
        }

        public ArmorLayerDefinition BaseArmorDefinition => _baseArmorDefinition;

        public bool TryConfigureBaseArmor(ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if (_baseArmorDefinition != null)
                return false;
            _baseArmorDefinition = definition;
            return true;
        }

        public bool TryGetBaseArmor(BastionHullFace face, out ArmorLayerState state)
        {
            state = null;
            if (_baseArmorDefinition == null || !HullMask.IsExteriorFace(face))
                return false;
            if (!_baseArmorDamage.TryGetValue(face, out state))
                state = new ArmorLayerState(_baseArmorDefinition);
            return true;
        }

        // Accept already resolved loss, not an incoming weapon profile.
        public bool TryApplyBaseArmorDamage(BastionHullFace face, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (!TryGetBaseArmor(face, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            if (!state.IsIntact)
                _baseArmorDamage[face] = state;
            return true;
        }

        // Internal protection follows the canonical shared edge, not either
        // module. Hidden edges keep their history but expose no active layer.
        private ArmorLayerDefinition _partitionArmorDefinition;
        private readonly Dictionary<GridBoundarySegment, ArmorLayerState> _partitionArmorDamage = new();
        private readonly Dictionary<GridBoundarySegment, ArmorLayerState> _partitionReinforcements = new();

        // A declared game rule belongs to the canonical edge, not its HP.
        private readonly Dictionary<GridBoundarySegment, BattleInteriorIsolationState> _partitionIsolation = new();

        public bool TryConfigurePartitionIsolation(GridBoundarySegment boundary, BattleInteriorIsolationState declaredState)
        {
            if (declaredState != BattleInteriorIsolationState.Isolated &&
                declaredState != BattleInteriorIsolationState.NotIsolated)
                throw new ArgumentOutOfRangeException(nameof(declaredState));
            if (_turnSessionOwner != null || !BastionPartitionTopology.IsPartition(this, boundary) ||
                _partitionIsolation.ContainsKey(boundary))
                return false;
            _partitionIsolation.Add(boundary, declaredState);
            return true;
        }

        public bool TryGetPartitionIsolation(GridBoundarySegment boundary, out BattleInteriorIsolationState declaredState)
        {
            declaredState = BattleInteriorIsolationState.Unknown;
            return BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionIsolation.TryGetValue(boundary, out declaredState);
        }

        public ArmorLayerDefinition PartitionArmorDefinition => _partitionArmorDefinition;

        public bool TryConfigurePartitionArmor(ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if (_turnSessionOwner != null || _partitionArmorDefinition != null)
                return false;
            _partitionArmorDefinition = definition;
            return true;
        }

        public bool TryGetPartitionArmor(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            state = null;
            if (_partitionArmorDefinition == null || !BastionPartitionTopology.IsPartition(this, boundary))
                return false;
            if (!_partitionArmorDamage.TryGetValue(boundary, out state))
                state = new ArmorLayerState(_partitionArmorDefinition);
            return true;
        }

        public bool TryApplyPartitionArmorDamage(GridBoundarySegment boundary, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (!TryGetPartitionArmor(boundary, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            if (!state.IsIntact)
                _partitionArmorDamage[boundary] = state;
            return true;
        }

        public bool TryInstallPartitionReinforcement(GridBoundarySegment boundary, ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if (_turnSessionOwner != null || !BastionPartitionTopology.IsPartition(this, boundary) ||
                _partitionReinforcements.ContainsKey(boundary))
                return false;
            _partitionReinforcements.Add(boundary, new ArmorLayerState(definition));
            return true;
        }

        public bool TryGetPartitionReinforcement(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            state = null;
            return BastionPartitionTopology.IsPartition(this, boundary) &&
                _partitionReinforcements.TryGetValue(boundary, out state);
        }

        public bool TryApplyPartitionReinforcementDamage(GridBoundarySegment boundary, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (!TryGetPartitionReinforcement(boundary, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            _partitionReinforcements[boundary] = state;
            return true;
        }

        // Construction may explicitly remove a stored reinforcement even if a
        // multi-cell module currently hides its edge. No live-session reset.
        public bool TryRemovePartitionReinforcement(GridBoundarySegment boundary, out ArmorLayerState state)
        {
            state = null;
            if (_turnSessionOwner != null || !_partitionReinforcements.TryGetValue(boundary, out state))
                return false;
            return _partitionReinforcements.Remove(boundary);
        }

        // One full-face additional plate per exterior face. Its integrity is
        // independent of the base layer and the equipment behind the face.
        private readonly Dictionary<BastionHullFace, ArmorLayerState> _additionalArmorPlates = new();

        public int AdditionalArmorPlateCount => _additionalArmorPlates.Count;

        public bool TryInstallAdditionalArmorPlate(BastionHullFace face, ArmorLayerDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            // Construction only. Do not allow a live session to replace a damaged plate.
            if (_turnSessionOwner != null || !HullMask.IsExteriorFace(face) ||
                _additionalArmorPlates.ContainsKey(face) ||
                (TryGetEmergencySeal(face, out var seal) && !seal.IsDestroyed) ||
                _exteriorOpenings.Values.Any(opening => opening.Face == face))
                return false;

            _additionalArmorPlates.Add(face, new ArmorLayerState(definition));
            return true;
        }

        public bool TryGetAdditionalArmorPlate(BastionHullFace face, out ArmorLayerState state) =>
            _additionalArmorPlates.TryGetValue(face, out state);

        public bool TryApplyAdditionalArmorDamage(BastionHullFace face, long amount, out ArmorLayerState state)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (!TryGetAdditionalArmorPlate(face, out state))
                return false;
            state = state.WithIntegrityDamage(amount);
            _additionalArmorPlates[face] = state;
            return true;
        }

        public bool TryRemoveAdditionalArmorPlate(BastionHullFace face, out ArmorLayerState state)
        {
            state = null;
            if (_turnSessionOwner != null || !TryGetAdditionalArmorPlate(face, out state))
                return false;
            return _additionalArmorPlates.Remove(face);
        }

        private readonly Dictionary<Guid, BastionExteriorAttachment> _exteriorAttachments = new();

        public int ExteriorAttachmentCount => _exteriorAttachments.Count;
        public IReadOnlyList<BastionExteriorAttachment> ExteriorAttachments =>
            Array.AsReadOnly(_exteriorAttachments.Values.OrderBy(attachment => attachment.Id).ToArray());

        public bool TryInstallExteriorAttachment(BastionExteriorAttachment attachment)
        {
            if (attachment == null)
                throw new ArgumentNullException(nameof(attachment));
            if (_exteriorAttachments.ContainsKey(attachment.Id) ||
                attachment.MountingFaces.Any(face => !HullMask.IsExteriorFace(face)))
                return false;

            if (attachment.SocketBinding != null &&
                (!attachment.MountingFaces.Contains(attachment.SocketBinding.Face) ||
                 !CanReserveExteriorSocket(attachment.SocketBinding, ExteriorSocketFunction.WeaponMount)))
                return false;

            // Reservations are explicit and independent of contact or fire geometry.
            foreach (var existing in _exteriorAttachments.Values)
                foreach (var zone in attachment.MountingZones)
                    foreach (var occupied in existing.MountingZones)
                        if (zone.OverlapsArea(occupied))
                            return false;

            _exteriorAttachments.Add(attachment.Id, attachment);
            return true;
        }

        public bool TryGetExteriorAttachment(Guid id, out BastionExteriorAttachment attachment) =>
            _exteriorAttachments.TryGetValue(id, out attachment);

        public bool TryRemoveExteriorAttachment(Guid id, out BastionExteriorAttachment attachment)
        {
            if (!_exteriorAttachments.TryGetValue(id, out attachment))
                return false;
            return _exteriorAttachments.Remove(id);
        }

        private readonly Dictionary<Guid, BastionExteriorOpening> _exteriorOpenings = new();

        // A missing entry is unresolved legacy protection, not an open hole.
        private readonly Dictionary<Guid, BastionExteriorOpeningProtection> _exteriorOpeningProtection = new();

        /// <summary>Construction-only configuration. Null cover explicitly
        /// describes a permanently uncovered opening and requires initiallyOpen.</summary>
        public bool TryConfigureExteriorOpeningProtection(Guid openingId,
            ArmorLayerDefinition coverDefinition, bool initiallyOpen)
        {
            if (coverDefinition == null && !initiallyOpen)
                throw new ArgumentException("An uncovered opening cannot be closed.", nameof(initiallyOpen));
            if (_turnSessionOwner != null || _exteriorOpeningProtection.ContainsKey(openingId) ||
                !TryGetExteriorOpening(openingId, out var opening))
                return false;
            var cover = coverDefinition == null ? null : new ArmorLayerState(coverDefinition);
            _exteriorOpeningProtection.Add(openingId,
                new BastionExteriorOpeningProtection(opening, cover, initiallyOpen));
            return true;
        }

        public bool TryGetExteriorOpeningProtection(Guid openingId, out BastionExteriorOpeningProtection protection) =>
            _exteriorOpeningProtection.TryGetValue(openingId, out protection);

        public bool TrySetExteriorOpeningCoverOpen(Guid openingId, bool isOpen)
        {
            if (!TryGetExteriorOpeningProtection(openingId, out var protection) ||
                protection.Cover == null || protection.Cover.IsDestroyed)
                return false;
            _exteriorOpeningProtection[openingId] = protection.WithOpen(isOpen);
            return true;
        }

        // Damage to a cover across the opening, not damage to a retracted
        // cover elsewhere. Accept only already calculated integrity loss.
        public bool TryApplyExteriorOpeningCoverDamage(Guid openingId, long amount,
            out BastionExteriorOpeningProtection protection)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            protection = null;
            if (!TryGetExteriorOpeningProtection(openingId, out var current) ||
                current.Status != BastionExteriorOpeningProtectionStatus.Closed)
                return false;
            protection = current.WithDamage(amount);
            _exteriorOpeningProtection[openingId] = protection;
            return true;
        }

        public int ExteriorOpeningCount => _exteriorOpenings.Count;

        public IReadOnlyList<BastionExteriorOpening> ExteriorOpenings =>
            Array.AsReadOnly(_exteriorOpenings.Values
                .OrderBy(opening => opening.Face.Cell.Deck)
                .ThenBy(opening => opening.Face.Cell.X)
                .ThenBy(opening => opening.Face.Direction)
                .ThenBy(opening => opening.StartOffset)
                .ThenBy(opening => opening.Id).ToArray());

        public bool TryInstallExteriorOpening(BastionExteriorOpening opening)
        {
            if (opening == null)
                throw new ArgumentNullException(nameof(opening));
            if (_exteriorOpenings.ContainsKey(opening.Id) || !HullMask.IsExteriorFace(opening.Face) ||
                _additionalArmorPlates.ContainsKey(opening.Face) ||
                (TryGetEmergencySeal(opening.Face, out var seal) && !seal.IsDestroyed) ||
                _exteriorOpenings.Values.Any(existing => existing.Overlaps(opening)))
                return false;

            if (opening.SocketBinding != null &&
                (opening.SocketBinding.Face != opening.Face ||
                 !CanReserveExteriorSocket(opening.SocketBinding, opening.Type.ToSocketFunction())))
                return false;

            _exteriorOpenings.Add(opening.Id, opening);
            return true;
        }

        public bool TryGetExteriorOpening(Guid id, out BastionExteriorOpening opening) =>
            _exteriorOpenings.TryGetValue(id, out opening);

        public IReadOnlyList<BastionExteriorOpening> GetExteriorOpenings(BastionHullFace face) =>
            Array.AsReadOnly(_exteriorOpenings.Values.Where(opening => opening.Face == face)
                .OrderBy(opening => opening.StartOffset).ThenBy(opening => opening.Id).ToArray());

        public bool TryRemoveExteriorOpening(Guid id, out BastionExteriorOpening opening)
        {
            // Prevent demolition/reinstallation from resetting configured
            // protection in a live simulation. Legacy openings retain their API.
            if (_turnSessionOwner != null && _exteriorOpeningProtection.ContainsKey(id))
            {
                opening = null;
                return false;
            }
            if (!_exteriorOpenings.TryGetValue(id, out opening))
                return false;
            _exteriorOpeningProtection.Remove(id);
            return _exteriorOpenings.Remove(id);
        }

        // Reservations are derived from installed elements, never duplicated in a registry.
        public bool IsExteriorSocketReserved(Guid moduleId, string socketKey) =>
            _exteriorAttachments.Values.Any(item => item.SocketBinding != null &&
                item.SocketBinding.Matches(moduleId, socketKey)) ||
            _exteriorOpenings.Values.Any(item => item.SocketBinding != null &&
                item.SocketBinding.Matches(moduleId, socketKey));

        private bool CanReserveExteriorSocket(BastionExteriorSocketBinding binding, ExteriorSocketFunction function) =>
            !IsExteriorSocketReserved(binding.ModuleId, binding.SocketKey) &&
            BastionExteriorSocketCompatibility.Assess(this, binding.ModuleId, binding.SocketKey,
                function, binding.Face) == BastionExteriorSocketCompatibilityResult.Compatible;

        private bool HasExteriorSocketBindings(Guid moduleId) =>
            _exteriorAttachments.Values.Any(item => item.SocketBinding?.ModuleId == moduleId) ||
            _exteriorOpenings.Values.Any(item => item.SocketBinding?.ModuleId == moduleId);

        public int ModuleCount => _grid.ModuleCount;

        public IReadOnlyCollection<ModuleInstance> Modules =>
            _grid.Modules;

        private readonly Dictionary<Guid, Brigade> _brigadesById =
            new();

        private readonly Dictionary<Guid, Guid>
            _locationModuleIdByBrigadeId = new();

        // One independent external spatial participant per deployed brigade.
        // The brigade itself stays in the owning roster.
        private readonly Dictionary<Guid, Guid> _externalParticipantIdByBrigadeId = new();

        private readonly HashSet<Guid>
            _workingBrigadeIds = new();

        public int BrigadeCount =>
            _brigadesById.Count;

        public IReadOnlyCollection<Brigade> Brigades =>
            _brigadesById.Values.ToArray();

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
            if (HasExteriorSocketBindings(moduleId))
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
                ClearBrigadePlacement(
                    brigadeId,
                    existingModule);
            }

            return _grid.TryRemoveModule(
                moduleId,
                out removedModule);
        }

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

        public BastionDesignStatistics CalculateDesignStatistics()
        {
            long occupiedCellCount = 0;

            long totalMassKg = 0;
            long totalCost = 0;
            long totalMaxDurability = 0;

            long totalIdlePowerConsumption = 0;
            long totalActivePowerConsumption = 0;
            long totalHeatGeneration = 0;

            long minimumPersonnel = 0;
            long optimalPersonnel = 0;
            long maximumUsefulPersonnel = 0;

            long totalHorsePower = 0;

            foreach (ModuleInstance module in Modules)
            {
                ModuleDefinition definition =
                    module.Definition;

                occupiedCellCount +=
                    definition.Size.CellCount;

                totalMassKg +=
                    definition.MassKg;

                totalCost +=
                    definition.Cost;

                totalMaxDurability +=
                    definition.MaxDurability;

                totalIdlePowerConsumption +=
                    definition.IdlePowerConsumption;

                totalActivePowerConsumption +=
                    definition.ActivePowerConsumption;

                totalHeatGeneration +=
                    definition.HeatGeneration;

                minimumPersonnel +=
                    definition.CrewRequirement.MinimumPersonnel;

                optimalPersonnel +=
                    definition.CrewRequirement.OptimalPersonnel;

                maximumUsefulPersonnel +=
                    definition.CrewRequirement.MaximumUsefulPersonnel;

                IReadOnlyList<PropulsionFeatureDefinition>
                    propulsionFeatures =
                        definition.GetFeatures<
                            PropulsionFeatureDefinition>();

                foreach (
                    PropulsionFeatureDefinition propulsion
                    in propulsionFeatures)
                {
                    totalHorsePower +=
                        propulsion.HorsePower;
                }
            }

            return new BastionDesignStatistics(
                moduleCount: ModuleCount,
                occupiedCellCount: checked((int)occupiedCellCount),
                totalMassKg: totalMassKg,
                totalCost: totalCost,
                totalMaxDurability: totalMaxDurability,
                totalIdlePowerConsumption:
                    totalIdlePowerConsumption,
                totalActivePowerConsumption:
                    totalActivePowerConsumption,
                totalHeatGeneration: totalHeatGeneration,
                minimumPersonnel: checked((int)minimumPersonnel),
                optimalPersonnel: checked((int)optimalPersonnel),
                maximumUsefulPersonnel: checked((int)maximumUsefulPersonnel),
                totalHorsePower: totalHorsePower);
        }

        public BastionPowerBalance CalculateDesignPowerBalance()
        {
            long totalPowerGeneration = 0;
            long totalIdlePowerDemand = 0;
            long totalActivePowerDemand = 0;

            foreach (ModuleInstance module in Modules)
            {
                ModuleDefinition definition =
                    module.Definition;

                totalIdlePowerDemand +=
                    definition.IdlePowerConsumption;

                totalActivePowerDemand +=
                    definition.ActivePowerConsumption;

                IReadOnlyList<PowerGenerationFeatureDefinition>
                    generationFeatures =
                        definition.GetFeatures<
                            PowerGenerationFeatureDefinition>();

                foreach (
                    PowerGenerationFeatureDefinition generation
                    in generationFeatures)
                {
                    totalPowerGeneration +=
                        generation.MaximumPowerOutput;
                }
            }

            return new BastionPowerBalance(
                totalPowerGeneration:
                    totalPowerGeneration,
                totalIdlePowerDemand:
                    totalIdlePowerDemand,
                totalActivePowerDemand:
                    totalActivePowerDemand);
        }

        public BastionOperationalPowerBalance
            CalculateOperationalPowerBalance()
        {
            long availablePowerGeneration = 0;
            long currentPowerDemand = 0;

            foreach (ModuleInstance module in Modules)
            {
                if (!IsAvailableForPowerOperation(module))
                {
                    continue;
                }

                currentPowerDemand +=
                    module.CurrentContinuousPowerDemand;

                if (module.PowerMode != ModulePowerMode.Active)
                {
                    continue;
                }

                IReadOnlyList<PowerGenerationFeatureDefinition>
                    generationFeatures =
                        module.Definition.GetFeatures<
                            PowerGenerationFeatureDefinition>();

                foreach (
                    PowerGenerationFeatureDefinition generation
                    in generationFeatures)
                {
                    availablePowerGeneration +=
                        generation.MaximumPowerOutput;
                }
            }

            return new BastionOperationalPowerBalance(
                availablePowerGeneration:
                    availablePowerGeneration,
                currentPowerDemand:
                    currentPowerDemand);
        }

        private static bool IsAvailableForPowerOperation(
            ModuleInstance module)
        {
            return module.TechnicalState !=
                    ModuleTechnicalState.Destroyed &&
                module.ControlState ==
                    ModuleControlState.Friendly;
        }

        /// <summary>
        /// Calculates the current distribution without changing any module mode.
        /// The coordinator can validate movement against these grants before commit.
        /// </summary>
        public BastionPowerDistributionResult PreviewPowerDistribution()
        {
            var allocations = new List<ModulePowerAllocation>();
            ModuleInstance[] availableModules = Modules.Where(IsAvailableForPowerOperation).ToArray();
            long grossPowerGeneration = 0;
            long totalRequestedDemand = 0;
            long totalGrantedDemand = 0;
            var activeGeneratorIds = new HashSet<Guid>();

            foreach (ModuleInstance module in availableModules)
            {
                totalRequestedDemand += module.RequestedContinuousPowerDemand;

                if (module.RequestedPowerMode == ModulePowerMode.Offline)
                {
                    allocations.Add(CreatePowerAllocation(module, ModulePowerMode.Offline));
                    continue;
                }

                IReadOnlyList<PowerGenerationFeatureDefinition> generationFeatures =
                    module.Definition.GetFeatures<PowerGenerationFeatureDefinition>();

                if (module.RequestedPowerMode != ModulePowerMode.Active || generationFeatures.Count == 0)
                    continue;

                activeGeneratorIds.Add(module.Id);

                foreach (PowerGenerationFeatureDefinition generation in generationFeatures)
                    grossPowerGeneration += generation.MaximumPowerOutput;

                ModulePowerAllocation allocation = CreatePowerAllocation(module, ModulePowerMode.Active);
                totalGrantedDemand += allocation.GrantedDemand;
                allocations.Add(allocation);
            }

            long remainingPower = grossPowerGeneration - totalGrantedDemand;
            IEnumerable<ModuleInstance> consumers = availableModules
                .Where(module => module.RequestedPowerMode != ModulePowerMode.Offline && !activeGeneratorIds.Contains(module.Id))
                .OrderBy(module => module.PowerPriority)
                .ThenBy(module => module.Id);

            foreach (ModuleInstance module in consumers)
            {
                ModulePowerMode grantedMode = ResolveGrantedPowerMode(module, remainingPower);
                ModulePowerAllocation allocation = CreatePowerAllocation(module, grantedMode);
                totalGrantedDemand += allocation.GrantedDemand;
                remainingPower -= allocation.GrantedDemand;
                allocations.Add(allocation);
            }

            return new BastionPowerDistributionResult(grossPowerGeneration, totalRequestedDemand, totalGrantedDemand, allocations);
        }

        public BastionPowerDistributionResult ResolvePowerDistribution()
        {
            // An open managed budget is the phase's only allocation. Reapplying
            // it may respect a manual shutdown or loss of control, but must not
            // replace it with a new live distribution before phase completion.
            BastionPowerDistributionResult distribution =
                _turnSessionOwner != null && _phaseGridEnergyBudget != null && !_phaseGridEnergyBudget.IsClosed
                    ? _phaseGridEnergyBudget.PowerDistribution
                    : PreviewPowerDistribution();
            ApplyPowerDistribution(distribution);
            return distribution;
        }

        // A frozen phase grant is an upper bound. A manual shutdown or an
        // unavailable module cannot be revived by the old allocation.
        internal static ModulePowerMode ResolveProjectedPowerMode(ModuleInstance module, ModulePowerAllocation allocation)
        {
            if (allocation == null || !IsAvailableForPowerOperation(module))
                return ModulePowerMode.Offline;

            return allocation.EffectiveMode > module.RequestedPowerMode ? module.RequestedPowerMode : allocation.EffectiveMode;
        }

        private void ApplyPowerDistribution(BastionPowerDistributionResult distribution)
        {
            var allocations = distribution.Allocations.ToDictionary(item => item.ModuleId);

            foreach (ModuleInstance module in Modules)
            {
                allocations.TryGetValue(module.Id, out ModulePowerAllocation allocation);
                module.ApplyPowerAllocation(ResolveProjectedPowerMode(module, allocation));
            }
        }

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
            int turnNumber, int actionPhase, long energyUnitsPerPowerUnitPerPhase, object authority)
        {
            ValidateGridEnergyPhase(
                turnNumber,
                actionPhase,
                energyUnitsPerPowerUnitPerPhase);

            if (IsCurrentGridEnergyPhase(turnNumber, actionPhase))
            {
                if (_phaseGridEnergyBudget
                        .EnergyUnitsPerPowerUnitPerPhase !=
                    energyUnitsPerPowerUnitPerPhase)
                {
                    throw new InvalidOperationException(
                        "Cannot change the conversion factor of an existing budget.");
                }

                return _phaseGridEnergyBudget;
            }

            if (turnNumber == _lastAccumulatorChargeTurnNumber &&
                actionPhase == _lastAccumulatorChargeActionPhase)
            {
                throw new InvalidOperationException(
                    "Cannot open a budget for a completed Action Phase.");
            }

            // Reading an existing budget is permitted; creating a new one is a phase mutation.
            RequireTurnSessionAuthority(authority);
            var distribution = PreviewPowerDistribution();
            var budget = new PhaseGridEnergyBudget(
                distribution,
                turnNumber,
                actionPhase,
                energyUnitsPerPowerUnitPerPhase,
                RequireTurnSessionAuthority);

            // Validate conversion before publishing either the modes or the budget.
            ApplyPowerDistribution(distribution);
            _phaseGridEnergyBudget = budget;
            return budget;
        }

        // Preview the same allocation that the phase will spend from. If a
        // budget has already been opened, it cannot be regenerated on retry.
        internal BastionPowerDistributionResult PreviewPhasePowerDistribution(int turnNumber, int actionPhase, long factor)
        {
            ValidateGridEnergyPhase(turnNumber, actionPhase, factor);

            // Validate every installed accumulator before any participant commits
            // power, fire or a local phase. Even an offline accumulator must not
            // carry a timeline from the future of this battle.
            // This read-only check intentionally does not reserve charging energy:
            // approved shots may discharge accumulators before final charging.
            foreach (var accumulator in Modules.SelectMany(module => module.EnergyAccumulators))
                accumulator.GetRemainingChargeCapacityForPhase(turnNumber, actionPhase);

            if (IsCurrentGridEnergyPhase(turnNumber, actionPhase))
            {
                if (_phaseGridEnergyBudget.IsClosed || _phaseGridEnergyBudget.EnergyUnitsPerPowerUnitPerPhase != factor)
                    throw new InvalidOperationException("The active phase budget is closed or incompatible.");

                return _phaseGridEnergyBudget.PowerDistribution;
            }

            if (turnNumber == _lastAccumulatorChargeTurnNumber && actionPhase == _lastAccumulatorChargeActionPhase)
                throw new InvalidOperationException("Cannot prepare power for a completed Action Phase.");

            return PreviewPowerDistribution();
        }

        // Only the battle coordinator commits the read-only prepared snapshot.
        // No user callbacks are run between preparation and this operation.
        internal void CommitPreparedPhasePower(int turnNumber, int actionPhase, long factor,
            BastionPowerDistributionResult distribution)
        {
            ValidateGridEnergyPhase(turnNumber, actionPhase, factor);

            if (IsCurrentGridEnergyPhase(turnNumber, actionPhase))
            {
                if (_phaseGridEnergyBudget.IsClosed || _phaseGridEnergyBudget.EnergyUnitsPerPowerUnitPerPhase != factor ||
                    !ReferenceEquals(_phaseGridEnergyBudget.PowerDistribution, distribution))
                    throw new InvalidOperationException("Prepared power does not match the existing phase budget.");

                ApplyPowerDistribution(distribution);
                return;
            }

            if (turnNumber == _lastAccumulatorChargeTurnNumber && actionPhase == _lastAccumulatorChargeActionPhase)
                throw new InvalidOperationException("Cannot open power for a completed Action Phase.");

            var budget = new PhaseGridEnergyBudget(distribution, turnNumber, actionPhase, factor,
                RequireTurnSessionAuthority);
            ApplyPowerDistribution(distribution);
            _phaseGridEnergyBudget = budget;
        }

        internal bool OwnsPhaseGridEnergyBudget(
            PhaseGridEnergyBudget budget)
        {
            return budget != null &&
                ReferenceEquals(_phaseGridEnergyBudget, budget);
        }

        // An incompatible budget cannot be regenerated: it may already contain spent energy.
        internal bool HasIncompatibleCurrentPhaseBudget(int turnNumber, int actionPhase, long factor)
        {
            return IsCurrentGridEnergyPhase(turnNumber, actionPhase) &&
                (_phaseGridEnergyBudget.IsClosed || _phaseGridEnergyBudget.EnergyUnitsPerPowerUnitPerPhase != factor);
        }

        private bool IsCurrentGridEnergyPhase(
            int turnNumber,
            int actionPhase)
        {
            return _phaseGridEnergyBudget != null &&
                _phaseGridEnergyBudget.TurnNumber == turnNumber &&
                _phaseGridEnergyBudget.ActionPhase == actionPhase;
        }

        private void ValidateGridEnergyPhase(
            int turnNumber,
            int actionPhase,
            long energyUnitsPerPowerUnitPerPhase)
        {
            if (turnNumber < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));

            if (actionPhase < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(actionPhase));

            if (energyUnitsPerPowerUnitPerPhase <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(energyUnitsPerPowerUnitPerPhase));

            var requestedPhase = (turnNumber, actionPhase);

            var lastCompletedPhase = (
                _lastAccumulatorChargeTurnNumber,
                _lastAccumulatorChargeActionPhase);

            if (requestedPhase.CompareTo(lastCompletedPhase) < 0)
            {
                throw new InvalidOperationException(
                    "Cannot access an earlier Action Phase.");
            }

            if (_phaseGridEnergyBudget == null)
                return;

            var currentBudgetPhase = (
                _phaseGridEnergyBudget.TurnNumber,
                _phaseGridEnergyBudget.ActionPhase);

            int comparison =
                requestedPhase.CompareTo(currentBudgetPhase);

            if (comparison < 0)
            {
                throw new InvalidOperationException(
                    "Cannot access an earlier energy budget.");
            }

            if (comparison > 0 && !_phaseGridEnergyBudget.IsClosed)
            {
                throw new InvalidOperationException(
                    "The previous phase energy budget is still open.");
            }
        }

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
            ValidateGridEnergyPhase(
                turnNumber,
                actionPhase,
                energyUnitsPerPowerUnitPerPhase);

            bool alreadyResolved =
                turnNumber == _lastAccumulatorChargeTurnNumber &&
                actionPhase == _lastAccumulatorChargeActionPhase;

            if (alreadyResolved)
                return 0;

            long totalChargedEnergy = 0;

            bool requiresBudget =
                IsCurrentGridEnergyPhase(turnNumber, actionPhase) ||
                Modules.Any(module =>
                    module.EnergyAccumulators.Count > 0 || module.Shield != null);

            if (requiresBudget)
            {
                PhaseGridEnergyBudget budget =
                    GetOrCreatePhaseGridEnergyBudget(
                        turnNumber,
                        actionPhase,
                        energyUnitsPerPowerUnitPerPhase,
                        authority);

                if (!budget.IsClosed)
                {
                    EnergyAccumulatorState[] accumulators = Modules
                        .Where(module =>
                            IsAvailableForPowerOperation(module) &&
                            module.EffectivePowerMode !=
                                ModulePowerMode.Offline &&
                            budget.WasGrantedChargingPower(module.Id))
                        .OrderBy(module => module.Id)
                        .SelectMany(module =>
                            module.EnergyAccumulators.OrderBy(
                                accumulator => accumulator.AccumulatorKey,
                                StringComparer.Ordinal))
                        .ToArray();

                    IReadOnlyList<long> grants =
                        EnergyAccumulatorChargeAllocator.CalculateFromEnergy(
                            budget.RemainingEnergyUnits,
                            accumulators,
                            turnNumber,
                            actionPhase);

                    foreach (long grant in grants)
                        totalChargedEnergy += grant;

                    if (totalChargedEnergy > 0 &&
                        !budget.TrySpendForCharging(totalChargedEnergy))
                    {
                        throw new InvalidOperationException(
                            "The phase budget rejected the calculated charge.");
                    }

                    for (int i = 0; i < accumulators.Length; i++)
                    {
                        long grantedEnergy = grants[i];

                        if (grantedEnergy == 0)
                            continue;

                        bool charged =
                            accumulators[i].TryChargeForPhase(
                                turnNumber,
                                actionPhase,
                                grantedEnergy);

                        if (!charged)
                        {
                            throw new InvalidOperationException(
                                "Accumulator rejected a previously calculated charge.");
                        }
                    }

                    // Preserve existing weapon and accumulator allocations.
                    // Shields use the remaining surplus in stable priority order.
                    foreach (var module in Modules.Where(module => module.Shield != null)
                        .OrderBy(module => module.PowerPriority).ThenBy(module => module.Id))
                        module.ResolveShieldPhase(budget);

                    budget.Close(authority);
                }
            }

            _lastAccumulatorChargeTurnNumber = turnNumber;
            _lastAccumulatorChargeActionPhase = actionPhase;

            return totalChargedEnergy;
        }
        
        private static ModulePowerMode ResolveGrantedPowerMode(
            ModuleInstance module,
            long remainingPower)
        {
            int requestedDemand =
                module.RequestedContinuousPowerDemand;

            // Орудия и другие механические системы с нулевым
            // потреблением могут работать без электроснабжения.
            if (requestedDemand == 0)
            {
                return module.RequestedPowerMode;
            }

            if (remainingPower >= requestedDemand)
            {
                return module.RequestedPowerMode;
            }

            if (module.RequestedPowerMode ==
                ModulePowerMode.Active)
            {
                int standbyDemand =
                    module.Definition.IdlePowerConsumption;

                if (standbyDemand == 0 ||
                    remainingPower >= standbyDemand)
                {
                    return ModulePowerMode.Standby;
                }
            }

            return ModulePowerMode.Offline;
        }

        private static ModulePowerAllocation CreatePowerAllocation(ModuleInstance module, ModulePowerMode grantedMode)
        {
            int grantedDemand = grantedMode == ModulePowerMode.Active ? module.Definition.ActivePowerConsumption :
                grantedMode == ModulePowerMode.Standby ? module.Definition.IdlePowerConsumption : 0;

            return new ModulePowerAllocation(module.Id, module.RequestedPowerMode, grantedMode,
                module.PowerPriority, module.RequestedContinuousPowerDemand, grantedDemand);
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

            if (_brigadesById.ContainsKey(brigade.Id))
            {
                return false;
            }

            if (!brigade.TryClaimRoster(this))
                return false;

            _brigadesById.Add(
                brigade.Id,
                brigade);

            return true;
        }

        public bool TryGetBrigade(
            Guid brigadeId,
            out Brigade brigade)
        {
            return _brigadesById.TryGetValue(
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

            if (!_brigadesById.TryGetValue(
                    brigadeId,
                    out removedBrigade))
            {
                return false;
            }

            if (_locationModuleIdByBrigadeId.TryGetValue(
                    brigadeId,
                    out Guid moduleId))
            {
                if (_grid.TryGetModule(
                        moduleId,
                        out ModuleInstance module))
                {
                    ClearBrigadePlacement(
                        brigadeId,
                        module);
                }
                else
                {
                    ClearStaleBrigadePlacement(
                        brigadeId);
                }
            }

            _brigadesById.Remove(
                brigadeId);
            removedBrigade.ReleaseRoster(this);

            return true;
        }

        public BrigadeOperationalResult TryDeployBrigadeToModule(
            Guid brigadeId,
            Guid moduleId)
        {
            if (!_brigadesById.TryGetValue(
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

            if (_locationModuleIdByBrigadeId.ContainsKey(
                    brigadeId))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeAlreadyDeployed);
            }

            return PlaceBrigadeInModule(brigade, module);
        }

        private BrigadeOperationalResult PlaceBrigadeInModule(Brigade brigade, ModuleInstance module)
        {
            if (!module.AddOccupyingBrigade(
                    brigade.Id))
            {
                throw new InvalidOperationException(
                    "Module occupancy state is inconsistent.");
            }

            _locationModuleIdByBrigadeId.Add(
                brigade.Id,
                module.Id);

            return BrigadeOperationalResult.Success(
                brigade,
                module);
        }

        public BrigadeOperationalResult TryStartBrigadeWork(
            Guid brigadeId)
        {
            if (!_brigadesById.TryGetValue(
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

            if (!_locationModuleIdByBrigadeId.TryGetValue(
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
                ClearStaleBrigadePlacement(
                    brigadeId);

                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .ModuleNotFound);
            }

            if (_workingBrigadeIds.Contains(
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

            if (!module.StartBrigadeWork(
                    brigadeId))
            {
                throw new InvalidOperationException(
                    "Module work state is inconsistent.");
            }

            _workingBrigadeIds.Add(
                brigadeId);

            return BrigadeOperationalResult.Success(
                brigade,
                module);
        }

        public BrigadeOperationalResult TryStopBrigadeWork(
            Guid brigadeId)
        {
            if (!_brigadesById.TryGetValue(
                    brigadeId,
                    out Brigade brigade))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotFound);
            }

            if (!_locationModuleIdByBrigadeId.TryGetValue(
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
                ClearStaleBrigadePlacement(
                    brigadeId);

                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .ModuleNotFound);
            }

            if (!_workingBrigadeIds.Contains(
                    brigadeId))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotWorking);
            }

            module.StopBrigadeWork(
                brigadeId);

            _workingBrigadeIds.Remove(
                brigadeId);

            return BrigadeOperationalResult.Success(
                brigade,
                module);
        }

        public BrigadeOperationalResult TryUndeployBrigade(
            Guid brigadeId)
        {
            if (!_brigadesById.TryGetValue(
                    brigadeId,
                    out Brigade brigade))
            {
                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .BrigadeNotFound);
            }

            if (!_locationModuleIdByBrigadeId.TryGetValue(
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
                ClearStaleBrigadePlacement(
                    brigadeId);

                return BrigadeOperationalResult.Failure(
                    BrigadeOperationalFailureReason
                        .ModuleNotFound);
            }

            ClearBrigadePlacement(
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

            if (!_brigadesById.TryGetValue(brigadeId, out Brigade brigade))
            {
                return Reject(BrigadeMoveFailureReason.BrigadeNotFound);
            }

            if (brigade.IsDisbanded)
            {
                return Reject(BrigadeMoveFailureReason.BrigadeDisbanded);
            }

            if (!_locationModuleIdByBrigadeId.TryGetValue(
                    brigadeId, out Guid actualModuleId))
            {
                return Reject(BrigadeMoveFailureReason.BrigadeNotDeployed);
            }

            if (actualModuleId != sourceModuleId)
            {
                return Reject(BrigadeMoveFailureReason.SourceMismatch);
            }

            if (!_grid.TryGetModule(sourceModuleId, out ModuleInstance source))
            {
                return Reject(BrigadeMoveFailureReason.SourceModuleNotFound);
            }

            if (!_grid.TryGetModule(targetModuleId, out ModuleInstance target))
            {
                return Reject(BrigadeMoveFailureReason.TargetModuleNotFound);
            }

            if (sourceModuleId == targetModuleId)
            {
                return Reject(BrigadeMoveFailureReason.SameModule);
            }

            if (!_grid.TryGetModuleAdjacency(sourceModuleId, targetModuleId, out _))
            {
                return Reject(BrigadeMoveFailureReason.ModulesNotAdjacent);
            }

            if (!source.OccupyingBrigadeIds.Contains(brigadeId))
            {
                return Reject(BrigadeMoveFailureReason.SourceOccupancyMissing);
            }

            bool registeredWorking = _workingBrigadeIds.Contains(brigadeId);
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

            if (!_grid.TryGetPassage(passageId, out _))
            {
                return Reject(BrigadeMoveFailureReason.PassageNotFound);
            }

            ModulePassageTraversalAssessment traversal =
                _grid.AssessPassageTraversal(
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
            IEnumerable<BrigadeWorkStartRequest> workStarts)
        {
            var (validatedMoves, requestedStarts) = PrepareBrigadePhaseActions(assessments, workStarts);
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
            IEnumerable<BrigadeMoveAssessment> assessments, IEnumerable<BrigadeWorkStartRequest> workStarts)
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
                .Select(item => AssessBrigadeMove(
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
                if (!_brigadesById.TryGetValue(
                        request.BrigadeId, out Brigade brigade) ||
                    brigade.IsDisbanded)
                {
                    throw new InvalidOperationException(
                        "Work-start brigade is unavailable.");
                }

                if (!_locationModuleIdByBrigadeId.TryGetValue(
                        request.BrigadeId, out Guid actualModuleId) ||
                    actualModuleId != request.ModuleId)
                {
                    throw new InvalidOperationException(
                        "Work-start brigade is not in the expected module.");
                }

                if (!_grid.TryGetModule(
                        request.ModuleId, out ModuleInstance module) ||
                    !module.OccupyingBrigadeIds.Contains(request.BrigadeId) ||
                    _workingBrigadeIds.Contains(request.BrigadeId) ||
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

        private void ApplyAssessedBrigadeMove(BrigadeMoveAssessment assessment)
        {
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

            Guid brigadeId = assessment.BrigadeId;

            if (!target.AddOccupyingBrigade(brigadeId))
            {
                throw new InvalidOperationException(
                    "Target occupancy state is inconsistent.");
            }

            if (!source.RemoveOccupyingBrigade(brigadeId))
            {
                target.RemoveOccupyingBrigade(brigadeId);

                throw new InvalidOperationException(
                    "Source occupancy state changed during move.");
            }

            _workingBrigadeIds.Remove(brigadeId);
            _locationModuleIdByBrigadeId[brigadeId] =
                assessment.TargetModuleId;
        }

        public bool TryGetBrigadeLocation(
            Guid brigadeId,
            out ModuleInstance module)
        {
            if (!_locationModuleIdByBrigadeId.TryGetValue(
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
            return _externalParticipantIdByBrigadeId.ContainsKey(brigadeId);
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

            if (!_brigadesById.TryGetValue(brigadeId, out Brigade brigade))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotFound);

            if (brigade.IsDisbanded)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeDisbanded);

            if (IsBrigadeExternal(brigadeId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeAlreadyExternal);

            if (_externalParticipantIdByBrigadeId.ContainsValue(externalParticipantId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ExternalParticipantAlreadyAssigned);

            if (!_locationModuleIdByBrigadeId.TryGetValue(brigadeId, out Guid actualModuleId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotDeployed);

            if (actualModuleId != sourceModuleId)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.SourceModuleMismatch);

            if (!_grid.TryGetModule(sourceModuleId, out ModuleInstance module))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleNotFound);

            if (module.TechnicalState == ModuleTechnicalState.Destroyed || module.ControlState != ModuleControlState.Friendly)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleUnavailable);

            ClearBrigadePlacement(brigadeId, module);
            _externalParticipantIdByBrigadeId.Add(brigadeId, externalParticipantId);
            return BrigadeOperationalResult.Success(brigade, module);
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

            if (!_brigadesById.TryGetValue(brigadeId, out Brigade brigade))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotFound);

            if (!_externalParticipantIdByBrigadeId.TryGetValue(brigadeId, out Guid actualParticipantId))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeNotExternal);

            if (actualParticipantId != externalParticipantId)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ExternalParticipantMismatch);

            if (brigade.IsDisbanded)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.BrigadeDisbanded);

            if (!_grid.TryGetModule(targetModuleId, out ModuleInstance module))
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleNotFound);

            if (module.TechnicalState == ModuleTechnicalState.Destroyed || module.ControlState != ModuleControlState.Friendly)
                return BrigadeOperationalResult.Failure(BrigadeOperationalFailureReason.ModuleUnavailable);

            if (_locationModuleIdByBrigadeId.ContainsKey(brigadeId))
                throw new InvalidOperationException("External brigade has an internal placement.");

            BrigadeOperationalResult result = PlaceBrigadeInModule(brigade, module);
            _externalParticipantIdByBrigadeId.Remove(brigadeId);
            return result;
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

            if (!_brigadesById.TryGetValue(brigadeId, out Brigade brigade) || !brigade.IsDisbanded ||
                !_externalParticipantIdByBrigadeId.TryGetValue(brigadeId, out Guid actualParticipantId) ||
                actualParticipantId != externalParticipantId)
                return false;

            return _externalParticipantIdByBrigadeId.Remove(brigadeId);
        }

        public bool TryGetBrigadeOperationalState(
            Guid brigadeId,
            out BrigadeOperationalState state)
        {
            if (!_brigadesById.ContainsKey(
                    brigadeId))
            {
                state = null;
                return false;
            }

            Guid? currentModuleId = null;

            if (_locationModuleIdByBrigadeId.TryGetValue(
                    brigadeId,
                    out Guid moduleId))
            {
                currentModuleId = moduleId;
            }

            Guid? externalParticipantId = _externalParticipantIdByBrigadeId.TryGetValue(brigadeId, out Guid participantId)
                ? participantId : (Guid?)null;

            state = new BrigadeOperationalState(
                brigadeId,
                currentModuleId,
                _workingBrigadeIds.Contains(brigadeId),
                externalParticipantId);

            return true;
        }

        private void ClearBrigadePlacement(
            Guid brigadeId,
            ModuleInstance module)
        {
            module.StopBrigadeWork(
                brigadeId);

            module.RemoveOccupyingBrigade(
                brigadeId);

            _workingBrigadeIds.Remove(
                brigadeId);

            _locationModuleIdByBrigadeId.Remove(
                brigadeId);
        }

        private void ClearStaleBrigadePlacement(
            Guid brigadeId)
        {
            _workingBrigadeIds.Remove(
                brigadeId);

            _locationModuleIdByBrigadeId.Remove(
                brigadeId);
        }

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

            int occupyingBrigadeCount = 0;
            int workingBrigadeCount = 0;

            int totalOccupyingPersonnel = 0;
            int totalWorkingPersonnel = 0;

            long totalExperience = 0;
            long totalMorale = 0;
            long totalFatigue = 0;

            foreach (
                Guid brigadeId
                in module.OccupyingBrigadeIds)
            {
                if (!_brigadesById.TryGetValue(
                        brigadeId,
                        out Brigade brigade) ||
                    brigade.IsDisbanded)
                {
                    continue;
                }

                occupyingBrigadeCount++;
                totalOccupyingPersonnel +=
                    brigade.CurrentPersonnel;
            }

            foreach (
                Guid brigadeId
                in module.WorkingBrigadeIds)
            {
                if (!_brigadesById.TryGetValue(
                        brigadeId,
                        out Brigade brigade) ||
                    brigade.WorkCapablePersonnel == 0)
                {
                    continue;
                }

                workingBrigadeCount++;

                int personnel =
                    brigade.WorkCapablePersonnel;

                totalWorkingPersonnel +=
                    personnel;

                totalExperience +=
                    (long)brigade.Experience *
                    personnel;

                totalMorale +=
                    (long)brigade.Morale *
                    personnel;

                totalFatigue +=
                    (long)brigade.Fatigue *
                    personnel;
            }

            int averageExperience =
                totalWorkingPersonnel > 0
                    ? (int)(
                        totalExperience /
                        totalWorkingPersonnel)
                    : 0;

            int averageMorale =
                totalWorkingPersonnel > 0
                    ? (int)(
                        totalMorale /
                        totalWorkingPersonnel)
                    : 0;

            int averageFatigue =
                totalWorkingPersonnel > 0
                    ? (int)(
                        totalFatigue /
                        totalWorkingPersonnel)
                    : 0;

            CrewRequirement requirement =
                module.Definition.CrewRequirement;

            return new ModuleStaffingAssessment(
                moduleId: module.Id,
                occupyingBrigadeCount:
                    occupyingBrigadeCount,
                workingBrigadeCount:
                    workingBrigadeCount,
                totalOccupyingPersonnel:
                    totalOccupyingPersonnel,
                totalWorkingPersonnel:
                    totalWorkingPersonnel,
                minimumPersonnel:
                    requirement.MinimumPersonnel,
                optimalPersonnel:
                    requirement.OptimalPersonnel,
                maximumUsefulPersonnel:
                    requirement.MaximumUsefulPersonnel,
                averageExperience:
                    averageExperience,
                averageMorale:
                    averageMorale,
                averageFatigue:
                    averageFatigue);
        }
        public BastionCrewRequirements CalculateCrewRequirements()
        {
            var totals =
                new Dictionary<
                    WorkType,
                    (long Minimum, long Optimal, long MaximumUseful)>();

            foreach (ModuleInstance module in Modules)
            {
                foreach (
                    ModuleWorkRequirement requirement
                    in module.Definition
                        .CrewRequirement
                        .WorkRequirements)
                {
                    if (!totals.TryGetValue(
                            requirement.WorkType,
                            out var current))
                    {
                        current = (0, 0, 0);
                    }

                    totals[requirement.WorkType] =
                    (
                        current.Minimum +
                            requirement.MinimumPersonnel,

                        current.Optimal +
                            requirement.OptimalPersonnel,

                        current.MaximumUseful +
                            requirement.MaximumUsefulPersonnel
                    );
                }
            }

            // Each requirement is non-negative and Minimum <= Optimal <= MaximumUseful.
            // Validate the aggregate before publishing summaries, even across different work types.
            if (totals.Values.Sum(item => item.MaximumUseful) > int.MaxValue)
                throw new OverflowException("Total crew requirements exceed Int32 capacity.");

            IEnumerable<WorkRequirementSummary> summaries =
                totals
                    .OrderBy(pair => pair.Key)
                    .Select(pair =>
                        new WorkRequirementSummary(
                            pair.Key,
                            checked((int)pair.Value.Minimum),
                            checked((int)pair.Value.Optimal),
                            checked((int)pair.Value.MaximumUseful)));

            return new BastionCrewRequirements(summaries);
        }

        public BastionCrewCapacity CalculateCrewCapacity()
        {
            long totalBerths = 0;
            long nominalAccommodationCapacity = 0;
            long emergencyAccommodationCapacity = 0;
            long ventilationPersonnelCapacity = 0;

            foreach (ModuleInstance module in Modules)
            {
                IReadOnlyList<CrewAccommodationFeatureDefinition>
                    accommodationFeatures =
                        module.Definition.GetFeatures<
                            CrewAccommodationFeatureDefinition>();

                foreach (
                    CrewAccommodationFeatureDefinition accommodation
                    in accommodationFeatures)
                {
                    totalBerths +=
                        accommodation.BerthCount;

                    nominalAccommodationCapacity +=
                        accommodation.NominalPersonnelCapacity;

                    emergencyAccommodationCapacity +=
                        accommodation.EmergencyPersonnelCapacity;
                }

                IReadOnlyList<VentilationFeatureDefinition>
                    ventilationFeatures =
                        module.Definition.GetFeatures<
                            VentilationFeatureDefinition>();

                foreach (
                    VentilationFeatureDefinition ventilation
                    in ventilationFeatures)
                {
                    ventilationPersonnelCapacity +=
                        ventilation.SupportedPersonnelCapacity;
                }
            }

            return new BastionCrewCapacity(
                checked((int)totalBerths),
                checked((int)nominalAccommodationCapacity),
                checked((int)emergencyAccommodationCapacity),
                checked((int)ventilationPersonnelCapacity));
        }

        public BastionCrewRosterSummary CalculateCrewRosterSummary()
        {
            IEnumerable<BrigadeTypePersonnelSummary> summaries =
                Brigades
                    .Where(brigade => !brigade.IsDisbanded)
                    .GroupBy(brigade => brigade.Type)
                    .OrderBy(group => group.Key)
                    .Select(group =>
                        new BrigadeTypePersonnelSummary(
                            brigadeType: group.Key,
                            brigadeCount: group.Count(),
                            personnel: group.Sum(
                                brigade => brigade.CurrentPersonnel)));

            return new BastionCrewRosterSummary(summaries);
        }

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

            List<Brigade> workingBrigades =
                module.WorkingBrigadeIds
                    .Select(brigadeId =>
                        _brigadesById.TryGetValue(
                            brigadeId,
                            out Brigade brigade)
                                ? brigade
                                : null)
                    .Where(brigade =>
                        brigade != null &&
                        !brigade.IsDisbanded)
                    .ToList();

            int totalOccupyingPersonnel =
                module.OccupyingBrigadeIds
                    .Select(brigadeId =>
                        _brigadesById.TryGetValue(
                            brigadeId,
                            out Brigade brigade)
                                ? brigade
                                : null)
                    .Where(brigade =>
                        brigade != null &&
                        !brigade.IsDisbanded)
                    .Sum(brigade =>
                        brigade.CurrentPersonnel);

            return ModuleWorkEfficiencyCalculator.Calculate(
                module,
                workingBrigades,
                totalOccupyingPersonnel,
                profileCatalog);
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

            ModuleWorkEfficiencyAssessment workEfficiency =
                CalculateModuleWorkEfficiency(
                    moduleId,
                    profileCatalog);

            return ModuleOperationalEfficiencyCalculator.Calculate(
                module,
                workEfficiency);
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