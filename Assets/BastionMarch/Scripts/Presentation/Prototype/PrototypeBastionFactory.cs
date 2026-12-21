using System;
using System.Linq;
using System.Collections.Generic;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Power;

namespace BastionMarch.Presentation.Prototype
{
    /// <summary>
    /// Создаёт временную модель бастиона для разработки
    /// Presentation-слоя.
    ///
    /// Это не каталог игрового контента и не сохранение.
    /// </summary>
    public static class PrototypeBastionFactory
    {
        private const int PrototypeWidth = 9;
        private const int PrototypeDeckCount = 4;
        private const int PrototypeDriveDeck = 0;
        private const int PrototypeFirstCrewDeck = 1;
        private const int PrototypeCargoShaftColumn = PrototypeWidth / 2;

        public static Bastion Create()
        {
            ModuleDefinitionCatalog catalog =
                InitialModuleDefinitions.CreateCatalog();

            var bastion =
                new Bastion(
                    name: "presentation-prototype",
                    width: PrototypeWidth,
                    deckCount: PrototypeDeckCount);

            var installedModules =
                new List<ModuleInstance>();

            installedModules.Add(
                InstallFirstAvailable(
                    bastion,
                    WithPrototypeShield(WithPrototypeSockets(catalog.GetRequired(
                        ModuleDefinitionIds.LargeMachineRoom)), true, null)));

            installedModules.Add(
                InstallFirstAvailable(
                    bastion,
                    catalog.GetRequired(
                        ModuleDefinitionIds
                            .StandardGeneratorRoom)));

            // Reserve the central column before placing the forward rooms.
            // Keep the forward columns available for future heavy weapon installations.
            InstallPrototypeCargoShaft(bastion);

            installedModules.Add(
                InstallFirstAvailable(
                    bastion,
                    catalog.GetRequired(
                        ModuleDefinitionIds
                            .StandardRepairBay)));

            installedModules.Add(
                InstallFirstAvailable(
                    bastion,
                    catalog.GetRequired(
                        ModuleDefinitionIds
                            .StandardAmmoStorage)));

            installedModules.Add(
                InstallFirstAvailable(
                    bastion,
                    catalog.GetRequired(
                        ModuleDefinitionIds
                            .StandardCrewQuarters)));

            installedModules.Add(
                InstallFirstAvailable(
                    bastion,
                    catalog.GetRequired(
                        ModuleDefinitionIds
                            .StandardVentilation)));

            installedModules.Add(
                InstallFirstAvailable(
                    bastion,
                    WithPrototypeShield(catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom),
                        false, new GridPosition(0, 0))));

            // Keep four actual hull decks. The two drives occupy one interior
            // cell each; their running gear has independent exterior geometry.
            var drives = InstallPrototypeRunningGear(bastion, catalog);

            PreparePowerState(
                bastion,
                installedModules);

            ApplyPrototypeDamage(
                installedModules);

            InstallPrototypePassages(
                bastion,
                installedModules);

            InstallPrototypeDriveAccess(bastion, drives);
            InstallPrototypeExteriorAttachments(bastion);
            InstallPrototypeSocketBinding(bastion, installedModules[0]);
            ConfigurePrototypeHullProtection(bastion);
            ConfigurePrototypePartitionProtection(bastion);

            InstallPrototypeBrigades(
                bastion,
                installedModules);

            return bastion;
        }

        private static void InstallPrototypeCargoShaft(Bastion bastion)
        {
            // Technical stand only: no production balance, staffing, or
            // module-level passages until deck-aware traversal is implemented.
            var definition = new ModuleDefinition("prototype.cargo-shaft",
                ModuleLocalizationKeys.CargoShaftName, ModuleCategory.Logistics,
                ModuleType.CargoShaft, new GridSize(1, bastion.DeckCount),
                1, 1, 100, 60, 25, 0, 0, 0, new CrewRequirement(0, 0, 0), null);
            if (!bastion.TryInstallModule(definition, new GridPosition(PrototypeCargoShaftColumn, 0)).IsSuccess)
                throw new InvalidOperationException("Prototype cargo shaft could not be installed.");
        }

        private static ModuleInstance[] InstallPrototypeRunningGear(Bastion bastion, ModuleDefinitionCatalog catalog)
        {
            const string socketKey = "prototype.running-gear";
            var source = catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("prototype.tracked-drive",
                ModuleLocalizationKeys.TrackedDriveMotorName, source.Category, ModuleType.MachineRoom,
                new GridSize(1, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold,
                source.IdlePowerConsumption, source.ActivePowerConsumption, source.HeatGeneration,
                source.CrewRequirement, source.Features.Concat(new IModuleFeatureDefinition[]
                {
                    new ExteriorSocketFeatureDefinition(socketKey, ExteriorSocketFunction.RunningGearMount,
                        new GridPosition(0, 0), GridDirection.Down)
                }));

            var result = new List<ModuleInstance>();
            for (int i = 0; i < 2; i++)
            {
                int motorX = PrototypeCargoShaftColumn + (i == 0 ? -1 : 1);
                var motorPosition = new GridPosition(motorX, PrototypeDriveDeck);
                var installed = bastion.TryInstallModule(definition, motorPosition);
                if (!installed.IsSuccess)
                    throw new InvalidOperationException("Prototype tracked drive motor could not be installed.");
                // The prototype is stationary. Do not change the existing
                // powered equipment fixtures merely by adding the motors.
                installed.Module.SetPowerMode(ModulePowerMode.Offline);

                int startX = i == 0 ? 0 : PrototypeCargoShaftColumn + 1;
                int endX = i == 0 ? PrototypeCargoShaftColumn : bastion.Width;
                var mounts = Enumerable.Range(startX, endX - startX).Select(x =>
                    new BastionHullFace(new GridPosition(x, PrototypeDriveDeck), GridDirection.Down));
                // Continuous local exterior coordinates, not cells on an invented
                // fifth deck. Keep the central shaft landing clear.
                var body = new BastionAttachmentLocalBounds(startX + 0.06m, -0.78m,
                    endX - 0.06m, 0m);
                var attachment = new BastionExteriorAttachment(Guid.NewGuid(), mounts, new[] { body },
                    Array.Empty<BastionAttachmentLocalBounds>(), new[] { body },
                    new BastionExteriorSocketBinding(installed.Module.Id, socketKey,
                        new BastionHullFace(motorPosition, GridDirection.Down)),
                    BastionExteriorAttachmentKind.TrackedRunningGear);
                if (!bastion.TryInstallExteriorAttachment(attachment))
                    throw new InvalidOperationException("Prototype exterior tracked running gear could not be installed.");
                result.Add(installed.Module);
            }
            return result.ToArray();
        }

        private static void InstallPrototypeDriveAccess(Bastion bastion, IReadOnlyList<ModuleInstance> drives)
        {
            // Access to the internal motors, never to the external track belt.
            foreach (var drive in drives)
            {
                var lower = drive.Position;
                var upper = new GridPosition(lower.X, PrototypeFirstCrewDeck);
                if (!bastion.TryGetModuleAt(upper, out var crewRoom))
                    throw new InvalidOperationException("Prototype drive motor requires a service access room.");
                var result = bastion.TryInstallPassage(drive.Id, crewRoom.Id,
                    new GridBoundarySegment(lower, upper), ModulePassageType.Ladder,
                    ModulePassageTraversalMode.Bidirectional);
                if (!result.IsSuccess)
                    throw new InvalidOperationException("Prototype drive access ladder could not be installed.");
                result.Passage.SetState(ModulePassageState.Open);
            }
        }

        private static void ConfigurePrototypeHullProtection(Bastion bastion)
        {
            // Fixed regression examples, not production armor or balance values.
            var armor = new ArmorLayerDefinition("prototype-hull", 100L, 0L, 0L, 0);
            var plate = new ArmorLayerDefinition("prototype-plate", 80L, 0L, 0L, 0);
            var cover = new ArmorLayerDefinition("prototype-exterior-cover", 60L, 0L, 0L, 0);
            BastionHullFace Roof(int x) =>
                new BastionHullFace(new GridPosition(x, bastion.DeckCount - 1), GridDirection.Up);
            BastionHullFace Bottom(int x) =>
                new BastionHullFace(new GridPosition(x, 0), GridDirection.Down);

            if (!bastion.TryConfigureBaseArmor(armor) ||
                !bastion.TryApplyBaseArmorDamage(Roof(1), 40L, out _) ||
                !bastion.TryInstallAdditionalArmorPlate(Roof(3), plate) ||
                !bastion.TryApplyBaseArmorDamage(Roof(3), 100L, out _) ||
                !bastion.TryApplyAdditionalArmorDamage(Roof(3), 20L, out _) ||
                !bastion.TryApplyBaseArmorDamage(Roof(6), 100L, out _) ||
                !bastion.TryApplyBaseArmorDamage(Roof(7), 100L, out _) ||
                !bastion.TryInstallEmergencySeal(Roof(7), 40L, out _) ||
                !bastion.TryApplyEmergencySealDamage(Roof(7), 10L, out _) ||
                !bastion.TryApplyBaseArmorDamage(Roof(8), 100L, out _) ||
                !bastion.TryInstallEmergencySeal(Roof(8), 40L, out _) ||
                !bastion.TryApplyEmergencySealDamage(Roof(8), 40L, out _))
                throw new InvalidOperationException("Prototype exterior armor could not be configured.");

            // Keep the existing named socket examples independent of the
            // unbound aperture fixtures; no new traversal or weapons.
            for (int i = 0; i < 5; i++)
            {
                // A vertical gate begins at the floor; hatches here are
                // side-wall protection fixtures, not a path to the ground.
                // Keep the new underside clear except for the shaft landing.
                // Two small independent regression openings share the upper
                // right face without overlapping one another.
                var face = i == 0
                    ? new BastionHullFace(new GridPosition(0, bastion.DeckCount - 1), GridDirection.Left)
                    : new BastionHullFace(new GridPosition(bastion.Width - 1,
                        Math.Min(i, bastion.DeckCount - 1)), GridDirection.Right);
                var type = i == 0 ? BastionExteriorOpeningType.GarageGate : BastionExteriorOpeningType.Hatch;
                decimal start = i == 0 ? 0m : i == 4 ? 0.55m : 0.15m;
                decimal end = i == 3 ? 0.45m : 0.85m;
                var opening = new BastionExteriorOpening(Guid.NewGuid(), face, type, start, end);
                if (!bastion.TryInstallExteriorOpening(opening))
                    throw new InvalidOperationException("Prototype exterior opening could not be installed.");
                if (i == 4) // Unresolved protection, not an open or uncovered aperture.
                    continue;
                if (!bastion.TryConfigureExteriorOpeningProtection(opening.Id, i == 2 ? null : cover, i == 1 || i == 2))
                    throw new InvalidOperationException("Prototype exterior cover could not be configured.");
                if ((i == 0 || i == 3) &&
                    !bastion.TryApplyExteriorOpeningCoverDamage(opening.Id, i == 0 ? 20L : 60L, out _))
                    throw new InvalidOperationException("Prototype exterior cover damage could not be applied.");
            }

            // The through-shaft has actual exterior apertures at its two ends.
            // They are closed armored covers, not implicit traversal endpoints.
            foreach (var face in new[] { Roof(PrototypeCargoShaftColumn), Bottom(PrototypeCargoShaftColumn) })
            {
                var hatch = new BastionExteriorOpening(Guid.NewGuid(), face,
                    BastionExteriorOpeningType.Hatch, 0.05m, 0.95m);
                if (!bastion.TryInstallExteriorOpening(hatch) ||
                    !bastion.TryConfigureExteriorOpeningProtection(hatch.Id, cover, false))
                    throw new InvalidOperationException("Prototype cargo shaft hatch could not be configured.");
            }
        }

        private static void ConfigurePrototypePartitionProtection(Bastion bastion)
        {
            // Fixed samples on the upper deck, away from the working crew routes.
            // Keep every installed passage open in the prototype.
            var armor = new ArmorLayerDefinition("prototype-partition", 100L, 0L, 0L, 0);
            var reinforcement = new ArmorLayerDefinition("prototype-reinforcement", 80L, 0L, 0L, 0);
            GridBoundarySegment UpperWall(int x) => new GridBoundarySegment(
                new GridPosition(x, bastion.DeckCount - 1), new GridPosition(x + 1, bastion.DeckCount - 1));

            if (!bastion.TryConfigurePartitionArmor(armor) ||
                !bastion.TryApplyPartitionArmorDamage(UpperWall(1), 40L, out _) ||
                !bastion.TryInstallPartitionReinforcement(UpperWall(5), reinforcement) ||
                !bastion.TryApplyPartitionArmorDamage(UpperWall(5), 100L, out _) ||
                !bastion.TryApplyPartitionReinforcementDamage(UpperWall(5), 20L, out _) ||
                !bastion.TryApplyPartitionArmorDamage(UpperWall(6), 100L, out _))
                throw new InvalidOperationException("Prototype partition armor could not be configured.");

            foreach (int x in new[] { 0, 1, 5, 6 })
            {
                if (!bastion.TryConfigurePartitionIsolation(UpperWall(x), BattleInteriorIsolationState.Isolated))
                    throw new InvalidOperationException("Prototype partition isolation could not be configured.");
            }
        }

        private static ModuleDefinition WithPrototypeShield(ModuleDefinition source, bool supportsGlobal,
            GridPosition? localEmitterOffset)
        {
            // Demonstration features on existing modules only; the catalog,
            // footprint, crew and power parameters stay unchanged.
            var shield = new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100L, 25L, 1L, 3L, 1L),
                supportsGlobal, localEmitterOffset, 2, 20L);
            return new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold,
                source.IdlePowerConsumption, source.ActivePowerConsumption, source.HeatGeneration,
                source.CrewRequirement, source.Features.Concat(new IModuleFeatureDefinition[] { shield }));
        }

        private static ModuleDefinition WithPrototypeSockets(ModuleDefinition source)
        {
            // Local to the regression fixture: keep the catalog, footprint,
            // propulsion and all other original module parameters intact.
            var sockets = new IModuleFeatureDefinition[]
            {
                new ExteriorSocketFeatureDefinition("prototype.mount", ExteriorSocketFunction.WeaponMount,
                    new GridPosition(0, 1), GridDirection.Left),
                new ExteriorSocketFeatureDefinition("prototype.port", ExteriorSocketFunction.WeaponPort,
                    new GridPosition(0, 1), GridDirection.Left),
                new ExteriorSocketFeatureDefinition("prototype.hatch", ExteriorSocketFunction.InfantryHatch,
                    new GridPosition(0, 0), GridDirection.Left),
                new ExteriorSocketFeatureDefinition("prototype.internal", ExteriorSocketFunction.WeaponMount,
                    new GridPosition(1, 0), GridDirection.Right)
            };
            return new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                source.Size, source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold,
                source.IdlePowerConsumption, source.ActivePowerConsumption, source.HeatGeneration,
                source.CrewRequirement, source.Features.Concat(sockets));
        }

        private static void InstallPrototypeSocketBinding(Bastion bastion, ModuleInstance module)
        {
            var face = new BastionHullFace(new GridPosition(module.Position.X, module.Position.Deck + 1),
                GridDirection.Left);
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face },
                Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>(),
                Array.Empty<BastionAttachmentLocalBounds>(),
                new BastionExteriorSocketBinding(module.Id, "prototype.mount", face));
            if (!bastion.TryInstallExteriorAttachment(attachment))
                throw new InvalidOperationException("Prototype named socket could not be reserved.");
        }

        private static void InstallPrototypeExteriorAttachments(Bastion bastion)
        {
            // Geometry-only fixtures, not a weapon catalog or socket placements.
            decimal roof = bastion.DeckCount;
            BastionHullFace RoofFace(int x) =>
                new BastionHullFace(new GridPosition(x, bastion.DeckCount - 1), GridDirection.Up);

            var mountOnly = new BastionExteriorAttachment(Guid.NewGuid(), new[] { RoofFace(0) });
            var antenna = new BastionExteriorAttachment(Guid.NewGuid(), new[] { RoofFace(2) },
                new[] { new BastionAttachmentLocalBounds(2.42m, roof, 2.58m, roof + 0.8m) },
                Array.Empty<BastionAttachmentLocalBounds>(),
                new[] { new BastionAttachmentLocalBounds(2.32m, roof, 2.68m, roof + 0.12m) });
            // Keep the roof hatch free of the turret and its mounting zone.
            int turretColumn = PrototypeCargoShaftColumn + 1;
            var body = new BastionAttachmentLocalBounds(turretColumn + 0.05m, roof,
                turretColumn + 0.90m, roof + 0.55m);
            var extension = new BastionAttachmentLocalBounds(turretColumn + 0.90m, roof + 0.22m,
                turretColumn + 1.45m, roof + 0.36m);
            var turret = new BastionExteriorAttachment(Guid.NewGuid(), new[] { RoofFace(turretColumn) },
                new[] { body, extension }, new[] { body },
                new[] { new BastionAttachmentLocalBounds(turretColumn, roof, turretColumn + 1m, roof + 0.1m) });

            foreach (var attachment in new[] { mountOnly, antenna, turret })
            {
                if (!bastion.TryInstallExteriorAttachment(attachment))
                    throw new InvalidOperationException("Prototype exterior attachment could not be installed.");
            }
        }

        private static ModuleInstance InstallFirstAvailable(
            Bastion bastion,
            ModuleDefinition definition)
        {
            for (int deck = PrototypeFirstCrewDeck;
                 deck < bastion.DeckCount;
                 deck++)
            {
                for (int x = 0;
                     x < bastion.Width;
                     x++)
                {
                    ModulePlacementResult result =
                        bastion.TryInstallModule(
                            definition,
                            new GridPosition(
                                x,
                                deck));

                    if (result.IsSuccess)
                    {
                        return result.Module;
                    }
                }
            }

            throw new InvalidOperationException(
                $"Prototype module '{definition.Id}' " +
                "could not be installed.");
        }

        private static void InstallPrototypePassages(
            Bastion bastion,
            IReadOnlyList<ModuleInstance> modules)
        {
            if (bastion == null)
            {
                throw new ArgumentNullException(
                    nameof(bastion));
            }

            if (modules == null)
            {
                throw new ArgumentNullException(
                    nameof(modules));
            }

            int verticalPassageIndex = 0;

            for (int sourceIndex = 0;
                sourceIndex < modules.Count;
                sourceIndex++)
            {
                for (int targetIndex = sourceIndex + 1;
                    targetIndex < modules.Count;
                    targetIndex++)
                {
                    ModuleInstance source =
                        modules[sourceIndex];

                    ModuleInstance target =
                        modules[targetIndex];

                    bool adjacencyFound =
                        bastion.TryGetModuleAdjacency(
                            source.Id,
                            target.Id,
                            out ModuleAdjacency adjacency);

                    if (!adjacencyFound ||
                        adjacency.SharedBoundaries.Count == 0)
                    {
                        continue;
                    }

                    foreach (
                        GridBoundarySegment boundary
                        in adjacency.SharedBoundaries)
                    {
                        ModulePassageType passageType =
                            GetPrototypePassageType(
                                boundary,
                                verticalPassageIndex);

                        ModulePassagePlacementResult result =
                            bastion.TryInstallPassage(
                                source.Id,
                                target.Id,
                                boundary,
                                passageType,
                                ModulePassageTraversalMode
                                    .Bidirectional);

                        if (!result.IsSuccess)
                        {
                            continue;
                        }

                        // Свободное перемещение по тестовому бастиону.
                        // Состояния закрытых и повреждённых переходов
                        // проверяются в отдельных тестах Simulation.
                        result.Passage.SetState(ModulePassageState.Open);
                        ConfigurePrototypeOpening(bastion, result.Passage);

                        if (boundary.IsVerticalPassage)
                        {
                            verticalPassageIndex++;
                        }

                        // Для соседних модулей на одном этаже
                        // достаточно одной двери.
                        if (boundary.IsHorizontalPassage)
                        {
                            break;
                        }
                    }
                }
            }

            if (bastion.Passages.Count == 0)
            {
                throw new InvalidOperationException(
                    "Prototype bastion did not produce any passages.");
            }
        }

        private static void ConfigurePrototypeOpening(Bastion bastion, ModulePassage passage)
        {
            // Demo-only geometry; retain the proportions of the technical markers.
            // These values are not a production armor or passage-size catalog.
            if (passage.Type != ModulePassageType.Door)
                return;

            var cover = new ArmorLayerDefinition("prototype-passage-cover", 100, 0, 0, 0);
            if (!bastion.TryConfigurePassageProtection(passage.Id, 0m, 0.55m, cover))
                throw new InvalidOperationException("Prototype door could not be configured.");
        }

        private static ModulePassageType GetPrototypePassageType(
            GridBoundarySegment boundary,
            int verticalPassageIndex)
        {
            if (boundary.IsHorizontalPassage)
            {
                return ModulePassageType.Door;
            }

            switch (verticalPassageIndex % 4)
            {
                // Preserve the existing Stairway fixture positions, but
                // neither legacy Elevator nor Hatch represents the new shaft.
                case 0:
                case 1:
                case 3:
                    return ModulePassageType.Ladder;

                case 2:
                    return ModulePassageType.Stairway;

                default:
                    throw new InvalidOperationException(
                        "Unsupported prototype passage index.");
            }
        }
        
        private static void InstallPrototypeBrigades(
            Bastion bastion,
            IReadOnlyList<ModuleInstance> modules)
        {
            if (bastion == null)
            {
                throw new ArgumentNullException(
                    nameof(bastion));
            }

            if (modules == null)
            {
                throw new ArgumentNullException(
                    nameof(modules));
            }

            if (modules.Count < 5)
            {
                throw new InvalidOperationException(
                    "Prototype requires at least five modules " +
                    "for brigade placement.");
            }

            // Две бригады намеренно находятся
            // в одном ремонтном отсеке:
            // одна работает, вторая остаётся свободной.
            AddPrototypeBrigade(
                bastion,
                modules[2],
                new Brigade(
                    number: 1,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 6,
                    maximumPersonnel: 6,
                    experience: 65,
                    morale: 85,
                    fatigue: 20,
                    nickname: string.Empty),
                startWorking: true);

            AddPrototypeBrigade(
                bastion,
                modules[2],
                new Brigade(
                    number: 2,
                    type: BrigadeType.Recruit,
                    currentPersonnel: 4,
                    maximumPersonnel: 6,
                    experience: 20,
                    morale: 70,
                    fatigue: 10),
                startWorking: false);

            AddPrototypeBrigade(
                bastion,
                modules[3],
                new Brigade(
                    number: 3,
                    type: BrigadeType.Gunner,
                    currentPersonnel: 6,
                    maximumPersonnel: 6,
                    experience: 55,
                    morale: 80,
                    fatigue: 15),
                startWorking: false);

            ModuleInstance routeDemoModule =
                FindPrototypeRouteSourceModule(
                    bastion,
                    modules[4]);

            AddPrototypeBrigade(
                bastion,
                routeDemoModule,
                new Brigade(
                    number: 4,
                    type: BrigadeType.Signal,
                    currentPersonnel: 3,
                    maximumPersonnel: 4,
                    experience: 40,
                    morale: 75,
                    fatigue: 25),
                startWorking: false);
        }

        private static ModuleInstance
            FindPrototypeRouteSourceModule(
                Bastion bastion,
                ModuleInstance fallbackModule)
        {
            if (bastion == null)
            {
                throw new ArgumentNullException(
                    nameof(bastion));
            }

            if (fallbackModule == null)
            {
                throw new ArgumentNullException(
                    nameof(fallbackModule));
            }

            ModulePassage openPassage =
                bastion.Passages
                    .Where(passage =>
                        passage.State ==
                        ModulePassageState.Open &&
                        passage.Boundary.CellA.Deck >= PrototypeFirstCrewDeck)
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
                    .FirstOrDefault();

            if (openPassage == null)
            {
                return fallbackModule;
            }

            if (!bastion.TryGetModule(
                    openPassage.SourceModuleId,
                    out ModuleInstance sourceModule))
            {
                throw new InvalidOperationException(
                    "Prototype open passage references " +
                    "a missing source module.");
            }

            return sourceModule;
        }

        private static void AddPrototypeBrigade(
            Bastion bastion,
            ModuleInstance module,
            Brigade brigade,
            bool startWorking)
        {
            if (!bastion.TryAddBrigade(
                    brigade))
            {
                throw new InvalidOperationException(
                    $"Prototype brigade #{brigade.Number} " +
                    "could not be added.");
            }

            BrigadeOperationalResult deployment =
                bastion.TryDeployBrigadeToModule(
                    brigade.Id,
                    module.Id);

            if (!deployment.IsSuccess)
            {
                throw new InvalidOperationException(
                    $"Prototype brigade #{brigade.Number} " +
                    "could not be deployed.");
            }

            if (!startWorking)
            {
                return;
            }

            BrigadeOperationalResult work =
                bastion.TryStartBrigadeWork(
                    brigade.Id);

            if (!work.IsSuccess)
            {
                throw new InvalidOperationException(
                    $"Prototype brigade #{brigade.Number} " +
                    "could not start work.");
            }
        }

        private static void PreparePowerState(
            Bastion bastion,
            IReadOnlyList<ModuleInstance> modules)
        {
            foreach (
                ModuleInstance module
                in modules)
            {
                module.SetPowerMode(
                    ModulePowerMode.Active);
            }

            bastion.ResolvePowerDistribution();
        }

        private static void ApplyPrototypeDamage(
            IReadOnlyList<ModuleInstance> modules)
        {
            if (modules.Count < 3)
            {
                return;
            }

            ModuleInstance damagedModule =
                modules[1];

            int damagedStateDamage =
                Math.Max(
                    0,
                    damagedModule.Definition.MaxDurability -
                    damagedModule.Definition
                        .DamagedDurabilityThreshold);

            damagedModule.ApplyDamage(
                damagedStateDamage);

            ModuleInstance criticalModule =
                modules[2];

            int criticalStateDamage =
                Math.Max(
                    0,
                    criticalModule.Definition.MaxDurability -
                    criticalModule.Definition
                        .CriticalDurabilityThreshold);

            criticalModule.ApplyDamage(
                criticalStateDamage);
        }
    }
}