using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using BastionMarch.Presentation.Prototype;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;

namespace BastionMarch.Presentation.Battle
{
    public enum TechnicalBattleScenarioKind
    {
        BastionDuel,
        AssaultBase,
        DefendBase
    }

    // Test inputs, NOT the difficulty/visibility setting or a detector.
    public enum TechnicalBattleIntelMode
    {
        KnownContact,
        SuspectedArea,
        Unobserved
    }

    /// <summary>
    /// Owns a fresh technical battle and its initial disclosed observations.
    /// Scene views receive only Capture(); no arbitrary side capture, local
    /// session, live participant, coordinator or true enemy roster is exposed.
    /// Scenario initialization does not confirm orders or advance phases.
    /// </summary>
    public sealed class TechnicalBattleScenario
    {
        public const string ExternalVisualProfileKey = "technical.external.light";

        private const int PhaseCount = 2;
        private const decimal CellWidth = 3m;
        private const decimal DeckHeight = 2m;
        private static readonly BattlePosition OwnPosition = new BattlePosition(-45m, 0m);
        private static readonly BattlePosition OpponentPosition = new BattlePosition(45m, 0m);

        private readonly BattleTurnCoordinator _coordinator;
        private readonly Guid _viewingSideId;
        private readonly Guid[] _ownExternalIds;
        private readonly BattleIntelSnapshot _initialIntel;
        private readonly IReadOnlyList<TechnicalBattleGridLayout> _ownGridLayouts;
        private readonly IReadOnlyDictionary<Guid, string> _ownExternalVisualProfiles;

        private TechnicalBattleScenario(BattleTurnCoordinator coordinator, Guid viewingSideId,
            BattleParticipant ownExternal, BattleIntelSnapshot initialIntel, BastionBattleGridMapping ownMapping)
        {
            _coordinator = coordinator;
            _viewingSideId = viewingSideId;
            _ownExternalIds = new[] { ownExternal.Id };
            _initialIntel = initialIntel;
            _ownGridLayouts = Array.AsReadOnly(new[] { new TechnicalBattleGridLayout(ownMapping) });
            _ownExternalVisualProfiles = new ReadOnlyDictionary<Guid, string>(
                new Dictionary<Guid, string> { { ownExternal.Id, ExternalVisualProfileKey } });
        }

        public static TechnicalBattleScenario Create(
            TechnicalBattleScenarioKind kind = TechnicalBattleScenarioKind.BastionDuel,
            TechnicalBattleIntelMode intelMode = TechnicalBattleIntelMode.KnownContact)
        {
            if (!Enum.IsDefined(typeof(TechnicalBattleScenarioKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (!Enum.IsDefined(typeof(TechnicalBattleIntelMode), intelMode))
                throw new ArgumentOutOfRangeException(nameof(intelMode));

            Guid owner = Guid.NewGuid();
            Guid opponent = Guid.NewGuid();
            bool ownIsBase = kind == TechnicalBattleScenarioKind.DefendBase;
            bool opponentIsBase = kind == TechnicalBattleScenarioKind.AssaultBase;

            BattleGeometry ownGeometry = GeometryFor(ownIsBase, BattleFacing.Right);
            BattleGeometry opponentGeometry = GeometryFor(opponentIsBase, BattleFacing.Left);
            var own = CreateStructure(ownIsBase, owner, "technical-own", OwnPosition,
                ownGeometry, out var ownMapping);
            var enemy = CreateStructure(opponentIsBase, opponent, "technical-opponent", OpponentPosition,
                opponentGeometry, out _);

            // Explicit independent scenario participants, not newly detached
            // brigades. Their type, sprite and gameplay will be configured later.
            var ownExternal = CreateExternal(owner, "technical-own-external", -20m, BattleFacing.Right);
            var enemyExternal = CreateExternal(opponent, "technical-opponent-external", 20m, BattleFacing.Left);

            // These are deliberate scenario disclosures at the initial reference
            // phase, not observations produced by inspecting a live battle.
            var contacts = intelMode == TechnicalBattleIntelMode.KnownContact
                ? new[] { new BattleIntelContact(enemy.Id, OpponentPosition, 1, 1, opponentGeometry) }
                : Array.Empty<BattleIntelContact>();
            var areas = intelMode == TechnicalBattleIntelMode.SuspectedArea
                ? new[] { new BattleIntelAreaObservation(Guid.NewGuid(),
                    new BattleBounds(new BattlePosition(25m, 0m), new BattlePosition(70m, 15m)),
                    1, 1, BattleIntelAreaSource.Reconnaissance) }
                : Array.Empty<BattleIntelAreaObservation>();

            var intel = new BattleIntelSnapshot(owner, 1, 1, contacts, areas);
            var coordinator = new BattleTurnCoordinator(
                new BattleSpace(new[] { own, enemy, ownExternal, enemyExternal }),
                InitialBrigadeWorkProfiles.CreateCatalog(), PhaseCount, randomSeed: 0UL);

            return new TechnicalBattleScenario(coordinator, owner, ownExternal, intel, ownMapping);
        }

        public TechnicalBattleScenarioSnapshot Capture()
        {
            var owned = OwnedBattlePresentationState.Capture(_coordinator, _viewingSideId, _ownExternalIds);
            var intel = BattleIntelPresentationState.Capture(_viewingSideId, _initialIntel);
            return new TechnicalBattleScenarioSnapshot(owned, intel, _ownGridLayouts, _ownExternalVisualProfiles);
        }

        private static BattleGeometry GeometryFor(bool stationaryBase, BattleFacing facing) =>
            stationaryBase ? new BattleGeometry(24m, 8m, facing) : new BattleGeometry(30m, 12m, facing);

        private static BattleParticipant CreateStructure(bool stationaryBase, Guid side, string name,
            BattlePosition position, BattleGeometry geometry, out BastionBattleGridMapping mapping)
        {
            var structure = stationaryBase ? CreateBase(name) : PrototypeBastionFactory.Create(name);
            var participant = stationaryBase
                ? BattleParticipant.FromStationaryBase(structure, side, position, geometry)
                : BattleParticipant.FromBastion(structure, side, position, geometry);

            // Declared placement, not envelope inference. Mobile hull floor
            // is above its exterior tracks; the base floor starts on the datum.
            var gridOrigin = new BattlePosition(1.5m, stationaryBase ? 0m : 2m);
            mapping = new BastionBattleGridMapping(participant, CellWidth, DeckHeight, gridOrigin);
            return participant;
        }

        private static Bastion CreateBase(string name)
        {
            var structure = new Bastion(name, 7, 3);
            var catalog = InitialModuleDefinitions.CreateCatalog();
            ModuleInstance Install(string definitionId, int x, int deck)
            {
                var placement = structure.TryInstallModule(catalog.GetRequired(definitionId), new GridPosition(x, deck));
                if (!placement.IsSuccess)
                    throw new InvalidOperationException("Technical base fixture module could not be installed: " + definitionId);

                return placement.Module;
            }

            // Fixed technical layout, no drive or exterior running gear. This
            // is not the procedural base generator or special module catalog.
            Install(ModuleDefinitionIds.StandardGeneratorRoom, 0, 0);
            Install(ModuleDefinitionIds.StandardAmmoStorage, 2, 0);
            Install(ModuleDefinitionIds.StandardRepairBay, 4, 0);
            var quarters = Install(ModuleDefinitionIds.StandardCrewQuarters, 0, 1);
            Install(ModuleDefinitionIds.StandardVentilation, 2, 1);

            var brigade = new Brigade(number: 1, type: BrigadeType.Recruit,
                currentPersonnel: 4, maximumPersonnel: 6, experience: 20, morale: 70, fatigue: 10);
            if (!structure.TryAddBrigade(brigade) ||
                !structure.TryDeployBrigadeToModule(brigade.Id, quarters.Id).IsSuccess)
                throw new InvalidOperationException("Technical base fixture brigade could not be deployed.");

            return structure;
        }

        private static BattleParticipant CreateExternal(Guid side, string name, decimal x, BattleFacing facing) =>
            new BattleParticipant(Guid.NewGuid(), side, name, new BattlePosition(x, 0m),
                new BattleGeometry(2m, 1.5m, facing));
    }
}
