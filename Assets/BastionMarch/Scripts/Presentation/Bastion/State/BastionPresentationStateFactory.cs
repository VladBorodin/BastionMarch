using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Turns.Activities;

namespace BastionMarch.Presentation.Bastions.State
{
    /// <summary>
    /// Преобразует текущее изменяемое состояние Simulation
    /// в неизменяемый снимок для Presentation.
    /// </summary>
    public static class BastionPresentationStateFactory
    {
        public static BastionPresentationState Capture(
            Bastion bastion)
        {
            if (bastion == null)
            {
                throw new ArgumentNullException(
                    nameof(bastion));
            }

            IEnumerable<ModulePresentationState>
                moduleStates =
                    bastion.Modules
                        .OrderBy(module =>
                            module.Position.Deck)
                        .ThenBy(module =>
                            module.Position.X)
                        .ThenBy(module =>
                            module.Id)
                        .Select(CaptureModule);

            IEnumerable<PassagePresentationState>
                passageStates =
                    bastion.Passages
                        .OrderBy(passage =>
                            passage.Boundary.CellA.Deck)
                        .ThenBy(passage =>
                            passage.Boundary.CellA.X)
                        .ThenBy(passage =>
                            passage.Boundary.CellB.Deck)
                        .ThenBy(passage =>
                            passage.Boundary.CellB.X)
                        .ThenBy(passage =>
                            passage.Id)
                        .Select(CapturePassage);

            IEnumerable<BrigadePresentationState>
                brigadeStates =
                    bastion.Brigades
                        .OrderBy(brigade =>
                            brigade.Number)
                        .ThenBy(brigade =>
                            brigade.Id)
                        .Select(brigade =>
                            CaptureBrigade(
                                bastion,
                                brigade));

            var hullFaces = bastion.HullMask.EnumerateExteriorFaces().ToArray();
            var partitionBoundaries = BastionPartitionTopology.Capture(bastion);

            return new BastionPresentationState(
                bastionId: bastion.Id,
                name: bastion.Name,
                width: bastion.Width,
                deckCount: bastion.DeckCount,
                modules: moduleStates,
                passages: passageStates,
                brigades: brigadeStates,
                hullFaces: hullFaces,
                partitionBoundaries: partitionBoundaries,
                exteriorAttachments: bastion.ExteriorAttachments
                    .OrderBy(attachment => attachment.Id).Select(CaptureExteriorAttachment),
                exteriorSockets: CaptureExteriorSockets(bastion),
                hullFaceProtection: hullFaces.Select(face => CaptureHullFaceProtection(bastion, face)),
                partitionProtection: partitionBoundaries.Select(boundary => CapturePartitionProtection(bastion, boundary)),
                shields: CaptureShields(bastion),
                cargoShaftCorridors: bastion.CargoShaftCorridorPassages.Select(CapturePassage),
                cargoShaftLadders: bastion.CargoShaftLadderPassages.Select(CapturePassage),
                compartments: bastion.CaptureCompartments(),
                compartmentDoors: bastion.CompartmentDoors.Select(door => new CompartmentDoorPresentationState(door)));
        }

        private static IEnumerable<ShieldPresentationState> CaptureShields(Bastion bastion)
        {
            var modules = bastion.Modules.Where(module => module.Shield != null)
                .OrderBy(module => module.Position.Deck).ThenBy(module => module.Position.X)
                .ThenBy(module => module.Id).ToArray();
            if (modules.Length == 0)
                return Array.Empty<ShieldPresentationState>();

            // Use the domain geometry query with an identity cell-space pose:
            // right-facing, one battle unit per grid cell, lower-left at (0,0).
            // No real battle participant/side/position is being created in a roster.
            // Query endpoints are therefore already bastion-local cell coordinates.
            var cellSpace = BattleParticipant.FromBastion(bastion, bastion.Id,
                new BattlePosition(bastion.Width / 2m, 0m),
                new BattleGeometry(bastion.Width, bastion.DeckCount, BattleFacing.Right));
            return modules.Select(module => new ShieldPresentationState(bastion.Id, module,
                BattleShieldGeometryQuery.Capture(cellSpace, module.Id))).ToArray();
        }

        private static PartitionProtectionPresentationState CapturePartitionProtection(Bastion bastion,
            GridBoundarySegment boundary)
        {
            var armor = BastionArmorBreachQuery.AssessPartition(bastion, boundary);
            Guid? passageId = bastion.TryGetPassageAtBoundary(boundary, out var passage)
                ? passage.Id : (Guid?)null;
            bastion.TryGetPartitionIsolation(boundary, out var declared);
            var effective = BattlePartitionIsolationQuery.Assess(bastion, boundary, declared);
            return new PartitionProtectionPresentationState(armor, passageId, declared, effective);
        }

        private static HullFaceProtectionPresentationState CaptureHullFaceProtection(Bastion bastion,
            BastionHullFace face)
        {
            // Armor-stack semantics remain owned by Simulation. The intervals
            // and covers of declared openings are a separate geometry channel.
            var armor = BastionArmorBreachQuery.AssessExterior(bastion, face);
            var openings = armor.HasOpening
                ? bastion.GetExteriorOpenings(face).Select(opening =>
                {
                    bastion.TryGetExteriorOpeningProtection(opening.Id, out var protection);
                    return new ExteriorOpeningPresentationState(opening, protection);
                })
                : Enumerable.Empty<ExteriorOpeningPresentationState>();
            return new HullFaceProtectionPresentationState(armor, openings);
        }

        private static IEnumerable<ExteriorSocketPresentationState> CaptureExteriorSockets(Bastion bastion)
        {
            foreach (var module in bastion.Modules.OrderBy(item => item.Id))
            {
                foreach (var socket in module.Definition.GetFeatures<ExteriorSocketFeatureDefinition>()
                    .OrderBy(item => item.SocketKey, StringComparer.Ordinal))
                {
                    var face = new BastionHullFace(new GridPosition(
                        module.Position.X + socket.LocalCell.X, module.Position.Deck + socket.LocalCell.Deck),
                        socket.Direction);
                    if (BastionExteriorSocketCompatibility.Assess(bastion, module.Id, socket.SocketKey,
                        socket.Function, face) != BastionExteriorSocketCompatibilityResult.Compatible)
                        continue;

                    yield return new ExteriorSocketPresentationState(module.Id, socket.SocketKey,
                        socket.Function, face, bastion.IsExteriorSocketReserved(module.Id, socket.SocketKey));
                }
            }
        }

        public static ExteriorAttachmentPresentationState CaptureExteriorAttachment(BastionExteriorAttachment attachment)
        {
            if (attachment == null)
                throw new ArgumentNullException(nameof(attachment));

            var binding = attachment.SocketBinding;
            return new ExteriorAttachmentPresentationState(
                attachment.Id, attachment.MountingFaces, attachment.ContactBounds,
                attachment.FireObstructionBounds, attachment.MountingZones,
                binding?.ModuleId, binding?.SocketKey, binding?.Face, attachment.Kind);
        }

        public static ModulePresentationState CaptureModule(
            ModuleInstance module)
        {
            if (module == null)
            {
                throw new ArgumentNullException(
                    nameof(module));
            }

            return new ModulePresentationState(
                moduleId: module.Id,
                definitionId:
                    module.Definition.Id,
                nameLocalizationKey:
                    module.Definition
                        .NameLocalizationKey,
                category:
                    module.Definition.Category,
                type:
                    module.Definition.Type,
                position:
                    module.Position,
                size:
                    module.Definition.Size,
                currentDurability:
                    module.CurrentDurability,
                maximumDurability:
                    module.Definition.MaxDurability,
                technicalState:
                    module.TechnicalState,
                controlState:
                    module.ControlState,
                requestedPowerMode:
                    module.RequestedPowerMode,
                effectivePowerMode:
                    module.EffectivePowerMode,
                powerPriority:
                    module.PowerPriority,
                occupyingBrigadeCount:
                    module.OccupyingBrigadeIds.Count,
                workingBrigadeCount:
                    module.WorkingBrigadeIds.Count,
                hasShield: module.Shield != null);
        }

        public static PassagePresentationState
            CapturePassage(
                ModulePassage passage)
        {
            if (passage == null)
            {
                throw new ArgumentNullException(
                    nameof(passage));
            }

            return new PassagePresentationState(
                passageId: passage.Id,
                sourceModuleId:
                    passage.SourceModuleId,
                targetModuleId:
                    passage.TargetModuleId,
                boundary:
                    passage.Boundary,
                type:
                    passage.Type,
                traversalMode:
                    passage.TraversalMode,
                state:
                    passage.State,
                startOffset: passage.StartOffset,
                endOffset: passage.EndOffset,
                cover: ArmorLayerPresentationState.Capture(passage.Cover),
                corridorSection: passage.CorridorSection,
                ladderSection: passage.LadderSection);
        }

        public static BrigadePresentationState
            CaptureBrigade(
                Bastion bastion,
                Brigade brigade)
        {
            if (bastion == null)
            {
                throw new ArgumentNullException(
                    nameof(bastion));
            }

            if (brigade == null)
            {
                throw new ArgumentNullException(
                    nameof(brigade));
            }

            Guid? currentModuleId = null;
            bool isWorking = false;

            if (bastion.TryGetBrigadeLocation(
                    brigade.Id,
                    out ModuleInstance currentModule))
            {
                currentModuleId =
                    currentModule.Id;

                isWorking =
                    currentModule
                        .WorkingBrigadeIds
                        .Contains(
                            brigade.Id);
            }

            bastion.TryGetBrigadeTraversalPosition(brigade.Id, out var position);

            return new BrigadePresentationState(
                brigadeId:
                    brigade.Id,
                number:
                    brigade.Number,
                type:
                    brigade.Type,
                currentPersonnel:
                    brigade.CurrentPersonnel,
                maximumUsefulPersonnel:
                    brigade.MaximumPersonnel,
                experience:
                    brigade.Experience,
                peakExperience:
                    brigade.PeakExperience,
                morale:
                    brigade.Morale,
                fatigue:
                    brigade.Fatigue,
                nickname:
                    brigade.Nickname,
                hasVeteranTradition:
                    brigade.HasVeteranTradition,
                isDisbanded:
                    brigade.IsDisbanded,
                currentModuleId:
                    currentModuleId,
                isWorking:
                    isWorking,
                ladderLanding: position.LadderLanding,
                emptyCompartment: position.EmptyCompartment,
                canPerformAssignedWork: isWorking &&
                    ModuleWorkActivityResolver.Resolve(bastion, brigade.Id) != null,
                lightlyWoundedPersonnel: brigade.LightlyWoundedPersonnel,
                severelyWoundedPersonnel: brigade.SeverelyWoundedPersonnel);
        }
    }
}