using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BastionMarch.Presentation.Prototype;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;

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
        Unobserved,
        KnownPartialStructure,
        KnownFullStructure,
        MixedObservations
    }

    /// <summary>
    /// Owns a fresh technical battle and its initial disclosed observations.
    /// Scene views receive disclosed snapshots and can submit explicit own-side
    /// intentions; no arbitrary side capture, live local session, participant,
    /// coordinator or true enemy roster is exposed. Initialization does not
    /// confirm orders or advance phases.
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
        private readonly TechnicalBattleFirePlanning _firePlanning;
        private readonly TechnicalBattlePhaseProgression _phaseProgression;
        private TechnicalBattleScenarioSnapshot _published;
        private BattleTimeSnapshot _publishedTime;

        private TechnicalBattleScenario(BattleTurnCoordinator coordinator, Guid viewingSideId,
            BattleParticipant ownExternal, BattleIntelSnapshot initialIntel, BastionBattleGridMapping ownMapping,
            bool discloseDeliveries = false)
        {
            _coordinator = coordinator;
            _firePlanning = new TechnicalBattleFirePlanning(coordinator, ownMapping, viewingSideId);
            _phaseProgression = new TechnicalBattlePhaseProgression(coordinator, ownMapping.Participant.Id,
                discloseDeliveries: discloseDeliveries);
            _viewingSideId = viewingSideId;
            _ownExternalIds = ownExternal == null ? Array.Empty<Guid>() : new[] { ownExternal.Id };
            _initialIntel = initialIntel;
            _ownGridLayouts = Array.AsReadOnly(new[] { new TechnicalBattleGridLayout(ownMapping) });
            _ownExternalVisualProfiles = new ReadOnlyDictionary<Guid, string>(
                _ownExternalIds.ToDictionary(id => id, _ => ExternalVisualProfileKey));
        }

        public static TechnicalBattleScenario Create(
            TechnicalBattleScenarioKind kind = TechnicalBattleScenarioKind.BastionDuel,
            TechnicalBattleIntelMode intelMode = TechnicalBattleIntelMode.KnownContact,
            bool demoBrigadeRoute = false) =>
            CreateCore(kind, intelMode, 0, demoBrigadeRoute ? 1 : 0, TechnicalBattleWeaponSetup.None);

        public static TechnicalBattleScenario CreateWeaponSelectionScenario(
            TechnicalBattleScenarioKind kind = TechnicalBattleScenarioKind.BastionDuel,
            TechnicalBattleIntelMode intelMode = TechnicalBattleIntelMode.KnownContact,
            bool demoBrigadeRoute = false) =>
            CreateCore(kind, intelMode, 0, demoBrigadeRoute ? 1 : 0, TechnicalBattleWeaponSetup.Selection);

        /// <summary>Technical fixture with explicit deployed gun crews.
        /// No mount is pre-prepared and no ammunition is replenished by commands.</summary>
        public static TechnicalBattleScenario CreateWeaponExecutionScenario(
            TechnicalBattleScenarioKind kind = TechnicalBattleScenarioKind.BastionDuel,
            TechnicalBattleIntelMode intelMode = TechnicalBattleIntelMode.KnownContact,
            bool demoBrigadeRoute = false) =>
            CreateCore(kind, intelMode, 0, demoBrigadeRoute ? 1 : 0, TechnicalBattleWeaponSetup.Execution);

        /// <summary>Two initially loaded mounts with different work profiles and independent crews.</summary>
        public static TechnicalBattleScenario CreateIndependentWeaponScenario(
            TechnicalBattleScenarioKind kind = TechnicalBattleScenarioKind.BastionDuel,
            TechnicalBattleIntelMode intelMode = TechnicalBattleIntelMode.KnownContact,
            bool demoBrigadeRoute = false) =>
            CreateCore(kind, intelMode, 0, demoBrigadeRoute ? 1 : 0, TechnicalBattleWeaponSetup.IndependentCycles);

        /// <summary>Open observation range. Only this fixture authorizes disclosure of actual
        /// deliveries. A known layout in a regular scenario never confers this permission.</summary>
        public static TechnicalBattleScenario CreateDeliveryScenario(bool observeDeliveries = true)
        {
            // Structural launch anchors and armor use the entire battle envelope.
            // Keep the offset grids of the legacy demonstrations unchanged.
            BastionBattleGridMapping RangeBase(string name, BattlePosition position, BattleFacing facing)
            {
                var structure = CreateBase(name);
                var geometry = new BattleGeometry(structure.Width * CellWidth, structure.DeckCount * DeckHeight, facing);
                var participant = BattleParticipant.FromStationaryBase(structure, Guid.NewGuid(), position, geometry);
                return new BastionBattleGridMapping(participant, CellWidth, DeckHeight, default);
            }

            var source = RangeBase("technical-battery", OwnPosition, BattleFacing.Right);
            var target = RangeBase("technical-target", OpponentPosition, BattleFacing.Left);
            var own = source.Participant;
            var enemy = target.Participant;
            TechnicalBattleWeaponFixture.Install(own.Bastion, TechnicalBattleWeaponSetup.Delivery);
            if (!enemy.Bastion.TryConfigureBaseArmor(new ArmorLayerDefinition("technical.range", 100L, 5L, 5L, 1)))
                throw new InvalidOperationException("Technical range armor could not be installed.");

            var intel = new BattleIntelSnapshot(own.SideId, 1, 1,
                new[] { new BattleIntelContact(enemy.Id, enemy.Position, 1, 1, enemy.Geometry) },
                Array.Empty<BattleIntelAreaObservation>(), Array.Empty<BattleIntelThreatObservation>(),
                Array.Empty<BattleIntelCombatEventObservation>(), new[] { DiscloseStructure(target, true) });
            var coordinator = new BattleTurnCoordinator(new BattleSpace(new[] { own, enemy }),
                InitialBrigadeWorkProfiles.CreateCatalog(), PhaseCount, randomSeed: 0UL);
            return new TechnicalBattleScenario(coordinator, own.SideId, null, intel, source,
                discloseDeliveries: observeDeliveries);
        }

        /// <summary>
        /// Deliberate regression fixture: a busy own mobile hull, a partial
        /// enemy plan, another contact and one search area. Register multiple
        /// real routes near the end of the own roster. Never a campaign generator.
        /// </summary>
        public static TechnicalBattleScenario CreateRosterStressScenario() =>
            CreateCore(TechnicalBattleScenarioKind.AssaultBase, TechnicalBattleIntelMode.MixedObservations,
                23, 3, TechnicalBattleWeaponSetup.None);

        private static TechnicalBattleScenario CreateCore(TechnicalBattleScenarioKind kind,
            TechnicalBattleIntelMode intelMode, int additionalBrigades, int demoRoutes, TechnicalBattleWeaponSetup weapons)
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
                opponentGeometry, out var enemyMapping);

            if (weapons != TechnicalBattleWeaponSetup.None)
                TechnicalBattleWeaponFixture.Install(own.Bastion, weapons);

            if (additionalBrigades != 0)
                PopulateStressRoster(own.Bastion, additionalBrigades);

            // Explicit independent scenario participants, not newly detached
            // brigades. Their type, sprite and gameplay will be configured later.
            var ownExternal = CreateExternal(owner, "technical-own-external", -20m, BattleFacing.Right);
            var enemyExternal = CreateExternal(opponent, "technical-opponent-external", 20m, BattleFacing.Left);

            // These are deliberate scenario disclosures at the initial reference
            // phase, not observations produced by inspecting a live battle.
            bool mixed = intelMode == TechnicalBattleIntelMode.MixedObservations;
            bool discloseStructure = intelMode == TechnicalBattleIntelMode.KnownPartialStructure ||
                intelMode == TechnicalBattleIntelMode.KnownFullStructure || mixed;
            var contacts = new List<BattleIntelContact>();
            if (intelMode == TechnicalBattleIntelMode.KnownContact || discloseStructure)
                contacts.Add(new BattleIntelContact(enemy.Id, OpponentPosition, 1, 1, opponentGeometry));
            if (mixed)
                contacts.Add(new BattleIntelContact(enemyExternal.Id, enemyExternal.Position, 1, 1, enemyExternal.Geometry));
            // An independent area observation, not an id or predicted
            // position of another participant. Existing modes are unchanged.
            var areas = intelMode == TechnicalBattleIntelMode.SuspectedArea || mixed
                ? new[] { new BattleIntelAreaObservation(Guid.NewGuid(),
                    new BattleBounds(new BattlePosition(25m, 0m), new BattlePosition(70m, 15m)),
                    1, 1, BattleIntelAreaSource.Reconnaissance) }
                : Array.Empty<BattleIntelAreaObservation>();

            // The test scenario is the trusted producer. Only explicit
            // structural modes may read enemy layout, and no dynamic enemy
            // state or undisclosed footprint enters the returned snapshot.
            var structures = discloseStructure
                ? new[] { DiscloseStructure(enemyMapping, intelMode == TechnicalBattleIntelMode.KnownFullStructure) }
                : Array.Empty<BattleIntelStructureObservation>();
            var intel = new BattleIntelSnapshot(owner, 1, 1, contacts, areas,
                Array.Empty<BattleIntelThreatObservation>(), Array.Empty<BattleIntelCombatEventObservation>(), structures);
            var coordinator = new BattleTurnCoordinator(
                new BattleSpace(new[] { own, enemy, ownExternal, enemyExternal }),
                InitialBrigadeWorkProfiles.CreateCatalog(), PhaseCount, randomSeed: 0UL);

            // Optional technical fixture, not an order issued by the HUD.
            // Use the owning battle's real planning API; never fabricate a path.
            if (demoRoutes > 0 && !ownIsBase)
            {
                if (!coordinator.TryGetLocalSession(own.Id, out var session))
                    throw new InvalidOperationException("Technical own session is unavailable.");
                var snapshot = BastionPresentationStateFactory.Capture(session.Bastion);
                int planned = 0;
                var candidates = snapshot.Brigades.Where(item => item.CurrentModuleId.HasValue &&
                    item.HasVisibleRepresentative && !item.IsWorking);
                // Keep the original one-route fixture stable; the regression
                // fixture exercises pages beyond the first in the real HUD.
                candidates = additionalBrigades == 0 ? candidates.OrderBy(item => item.Number) :
                    candidates.OrderByDescending(item => item.Number);
                foreach (var brigade in candidates)
                {
                    foreach (var target in snapshot.Modules.OrderBy(item => item.Position.Deck).ThenBy(item => item.Position.X))
                    {
                        if (target.ModuleId != brigade.CurrentModuleId.Value &&
                            session.TryPlanRoute(brigade.BrigadeId, target.ModuleId, 1).IsSuccess)
                        {
                            planned++;
                            break;
                        }
                    }
                    if (planned == demoRoutes)
                        break;
                }
                if (planned != demoRoutes)
                    throw new InvalidOperationException("Not enough ordinary registered routes in the technical mobile fixture.");
            }

            return new TechnicalBattleScenario(coordinator, owner, ownExternal, intel, ownMapping);
        }

        private static void PopulateStressRoster(Bastion structure, int count)
        {
            var modules = structure.Modules.Where(module => !module.Definition.RequiresDeckAwareTraversal)
                .OrderBy(module => module.Position.Deck).ThenBy(module => module.Position.X).ToArray();
            if (modules.Length == 0)
                throw new InvalidOperationException("Technical stress fixture has no ordinary module.");
            int firstNumber = structure.Brigades.Max(brigade => brigade.Number) + 1;
            for (int i = 0; i < count; i++)
            {
                var brigade = new Brigade(number: firstNumber + i, type: BrigadeType.Recruit,
                    currentPersonnel: 3, maximumPersonnel: 3, experience: 20, morale: 70, fatigue: 10);
                if (!structure.TryAddBrigade(brigade) ||
                    !structure.TryDeployBrigadeToModule(brigade.Id, modules[i % modules.Length].Id).IsSuccess)
                    throw new InvalidOperationException("Technical stress brigade could not be deployed.");
            }
        }

        public TechnicalBattleScenarioSnapshot Capture()
        {
            var owned = OwnedBattlePresentationState.Capture(_coordinator, _viewingSideId, _ownExternalIds);
            var time = _coordinator.CurrentTime;
            // Keep the original disclosed observations, only age their
            // reference clock. Advancing does not silently refresh recon.
            int phase = time.CurrentActionPhase ?? (time.Stage == TurnStage.TurnEnd ? time.ActionPhaseCount : 1);
            var intel = BattleIntelPresentationState.Capture(_viewingSideId, new BattleIntelSnapshot(
                _viewingSideId, time.TurnNumber, phase, _initialIntel.Contacts, _initialIntel.Areas,
                _initialIntel.Threats, _initialIntel.CombatEvents, _initialIntel.Structures));
            bool confirmed = _coordinator.ConfirmedFirePlan != null && time.Stage != TurnStage.Planning;
            _publishedTime = time;
            _published = new TechnicalBattleScenarioSnapshot(owned, intel, _ownGridLayouts, _ownExternalVisualProfiles,
                _firePlanning.Capture(confirmed), confirmed, _firePlanning.CaptureWork(_phaseProgression.WorkResults),
                _phaseProgression.Capture(), _phaseProgression.LastDelivery, _phaseProgression.ContactHistory);
            return _published;
        }

        // View snapshots are optimistic command tokens, not domain clock tokens.
        // A successful edit/confirmation invalidates the previously published
        // snapshot immediately. No caller receives the live coordinator.
        private TechnicalBattlePlanningFailure CheckPlanning(TechnicalBattleScenarioSnapshot expected) =>
            CheckBoundary(expected, TurnStage.Planning);

        private TechnicalBattlePlanningFailure CheckBoundary(TechnicalBattleScenarioSnapshot expected, TurnStage stage)
        {
            if (expected == null || !ReferenceEquals(expected, _published) ||
                !ReferenceEquals(_publishedTime, _coordinator.CurrentTime))
                return TechnicalBattlePlanningFailure.StaleSnapshot;
            if (_coordinator.CurrentTime.Stage != stage)
                return stage == TurnStage.Planning ? TechnicalBattlePlanningFailure.NotPlanning :
                    TechnicalBattlePlanningFailure.WrongStage;
            return TechnicalBattlePlanningFailure.None;
        }

        private TechnicalBattlePlanningFailure CompletePlanningCommand(TechnicalBattlePlanningFailure result)
        {
            if (result == TechnicalBattlePlanningFailure.None)
            {
                _published = null;
                _publishedTime = null;
            }
            return result;
        }

        public TechnicalBattlePlanningFailure TryQueueFire(TechnicalBattleScenarioSnapshot expected,
            TechnicalBattleAimDraft draft, int actionPhase, Guid? brigadeId = null)
        {
            var check = CheckPlanning(expected);
            return check != TechnicalBattlePlanningFailure.None ? check :
                CompletePlanningCommand(_firePlanning.Queue(expected, draft, actionPhase, brigadeId));
        }

        public TechnicalBattlePlanningFailure TryCancelFire(TechnicalBattleScenarioSnapshot expected, Guid orderId)
        {
            var check = CheckPlanning(expected);
            return check != TechnicalBattlePlanningFailure.None ? check :
                CompletePlanningCommand(_firePlanning.Cancel(orderId));
        }

        public TechnicalBattlePlanningFailure TryConfirmPlanning(TechnicalBattleScenarioSnapshot expected)
        {
            var check = CheckPlanning(expected);
            return check != TechnicalBattlePlanningFailure.None ? check :
                CompletePlanningCommand(_firePlanning.Confirm(_publishedTime));
        }

        public TechnicalBattlePlanningFailure TryQueuePreparation(TechnicalBattleScenarioSnapshot expected,
            TechnicalBattleAimDraft draft, int actionPhase, Guid brigadeId)
        {
            var check = CheckPlanning(expected);
            return check != TechnicalBattlePlanningFailure.None ? check :
                CompletePlanningCommand(_firePlanning.QueuePreparation(expected, draft, actionPhase, brigadeId));
        }

        public TechnicalBattlePlanningFailure TryQueueReload(TechnicalBattleScenarioSnapshot expected,
            Guid sourceId, Guid moduleId, string mountKey, int actionPhase, Guid brigadeId)
        {
            var check = CheckPlanning(expected);
            return check != TechnicalBattlePlanningFailure.None ? check :
                CompletePlanningCommand(_firePlanning.QueueReload(expected, sourceId, moduleId, mountKey, actionPhase, brigadeId));
        }

        public TechnicalBattlePlanningFailure TryCancelWeaponWork(TechnicalBattleScenarioSnapshot expected, Guid orderId)
        {
            var check = CheckPlanning(expected);
            return check != TechnicalBattlePlanningFailure.None ? check :
                CompletePlanningCommand(_firePlanning.CancelWork(orderId));
        }

        public TechnicalBattlePlanningFailure TryAdvancePhase(TechnicalBattleScenarioSnapshot expected)
        {
            var check = CheckBoundary(expected, TurnStage.ActionResolution);
            if (check != TechnicalBattlePlanningFailure.None)
                return check;

            var time = _publishedTime;
            // Budget opening is a real mutation even if preflight rejects
            // the phase. Require a new snapshot after any attempted execution.
            _published = null;
            _publishedTime = null;
            return _phaseProgression.Advance(time, expected.OwnWeaponWork);
        }

        public TechnicalBattlePlanningFailure TryBeginNextTurn(TechnicalBattleScenarioSnapshot expected)
        {
            var check = CheckBoundary(expected, TurnStage.TurnEnd);
            if (check != TechnicalBattlePlanningFailure.None)
                return check;
            var time = _publishedTime;
            _published = null;
            _publishedTime = null;
            _phaseProgression.BeginNextTurn(time);
            return TechnicalBattlePlanningFailure.None;
        }

        private static BattleIntelStructureObservation DiscloseStructure(BastionBattleGridMapping mapping, bool full)
        {
            var structure = mapping.Participant.Bastion;
            var modules = structure.Modules.OrderBy(module => module.Position.Deck).ThenBy(module => module.Position.X);
            var disclosedModules = (full ? modules.AsEnumerable() : modules.Take(1))
                .Select(module => new BattleIntelModuleFootprint(module.Position, module.Definition.Size, module.Definition.Id))
                .ToArray();

            var compartments = structure.CaptureCompartments();
            var empty = compartments.Where(cell => cell.IsEmpty).Select(cell => cell.Cell)
                .OrderBy(cell => cell.Deck).ThenBy(cell => cell.X);
            var disclosedEmpty = (full ? empty.AsEnumerable() : empty.Take(1)).ToArray();
            var outside = new List<GridPosition>();
            if (full)
            {
                var hull = new HashSet<GridPosition>(compartments.Select(cell => cell.Cell));
                for (int deck = 0; deck < structure.DeckCount; deck++)
                    for (int x = 0; x < structure.Width; x++)
                    {
                        var cell = new GridPosition(x, deck);
                        if (!hull.Contains(cell))
                            outside.Add(cell);
                    }
            }

            var plan = new BattleIntelStructurePlan(structure.Width, structure.DeckCount, mapping.CellWidth,
                mapping.DeckHeight, mapping.LocalGridOrigin, disclosedModules, disclosedEmpty, outside);
            return BattleIntelStructureObservation.FromBattle(mapping.Participant.Id, plan,
                BattleIntelStructureSource.ScenarioDisclosure, 1, 1);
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
