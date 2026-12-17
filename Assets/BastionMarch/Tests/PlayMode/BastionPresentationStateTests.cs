using System;
using System.Linq;
using BastionMarch.Presentation.Bastions.State;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BastionPresentationStateTests
    {
        private ModuleDefinitionCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog =
                InitialModuleDefinitions.CreateCatalog();
        }

        [Test]
        public void CapturesHullMaskFacesIndependentlyOfModuleOccupancy()
        {
            var mask = new BastionHullMask(2, 2, new[]
            {
                new GridPosition(0, 0), new GridPosition(1, 0), new GridPosition(0, 1)
            });
            var bastion = new Bastion("hull-test", 2, 2, mask);
            var empty = BastionPresentationStateFactory.Capture(bastion);
            Assert.That(empty.Modules, Is.Empty);
            Assert.That(empty.HullFaces.Count, Is.EqualTo(8));
            CollectionAssert.AreEqual(mask.EnumerateExteriorFaces().ToArray(), empty.HullFaces);
            Assert.That(empty.HullFaces.Contains(new BastionHullFace(
                new GridPosition(0, 1), GridDirection.Right)), Is.True);
            Assert.That(empty.HullFaces.Contains(new BastionHullFace(
                new GridPosition(1, 0), GridDirection.Up)), Is.True);
            Assert.That(empty.HullFaces.Contains(new BastionHullFace(
                new GridPosition(0, 0), GridDirection.Right)), Is.False);

            var module = bastion.TryInstallModule(_catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom),
                new GridPosition(0, 0)).Module;
            Assert.That(module, Is.Not.Null);
            var occupied = BastionPresentationStateFactory.Capture(bastion);
            CollectionAssert.AreEqual(empty.HullFaces, occupied.HullFaces);
            Assert.That(bastion.TryRemoveModule(module.Id, out _), Is.True);
            CollectionAssert.AreEqual(empty.HullFaces, BastionPresentationStateFactory.Capture(bastion).HullFaces);
            Assert.That(empty.Modules, Is.Empty);
        }

        [Test]
        public void CapturesEnclosedVoidBoundaryWithoutInventingInteriorFaces()
        {
            var cells = from deck in Enumerable.Range(0, 3)
                        from x in Enumerable.Range(0, 3)
                        where x != 1 || deck != 1
                        select new GridPosition(x, deck);
            var mask = new BastionHullMask(3, 3, cells);
            var state = BastionPresentationStateFactory.Capture(new Bastion("void", 3, 3, mask));
            Assert.That(state.HullFaces.Count, Is.EqualTo(16));
            CollectionAssert.AreEquivalent(new[]
            {
                new BastionHullFace(new GridPosition(0, 1), GridDirection.Right),
                new BastionHullFace(new GridPosition(2, 1), GridDirection.Left),
                new BastionHullFace(new GridPosition(1, 0), GridDirection.Up),
                new BastionHullFace(new GridPosition(1, 2), GridDirection.Down)
            }, state.HullFaces.Where(face => face.AdjacentCell == new GridPosition(1, 1)).ToArray());
        }

        [Test]
        public void HullSnapshotCopiesSuppliedFacesAndRejectsDuplicateOrOutOfBoundsKeys()
        {
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Left);
            var faces = new[] { face };
            var modules = Array.Empty<ModulePresentationState>();
            var passages = Array.Empty<PassagePresentationState>();
            var brigades = Array.Empty<BrigadePresentationState>();
            var state = new BastionPresentationState(Guid.NewGuid(), "test", 2, 2,
                modules, passages, brigades, faces);
            faces[0] = new BastionHullFace(new GridPosition(1, 1), GridDirection.Up);
            Assert.That(state.HullFaces[0], Is.EqualTo(face));

            Assert.Throws<ArgumentException>(() => new BastionPresentationState(Guid.NewGuid(),
                "test", 2, 2, modules, passages, brigades, new[] { face, face }));
            var outside = new BastionHullFace(new GridPosition(2, 0), GridDirection.Right);
            Assert.Throws<ArgumentException>(() => new BastionPresentationState(Guid.NewGuid(),
                "test", 2, 2, modules, passages, brigades, new[] { outside }));
        }

        [Test]
        public void SnapshotWithoutHullDataDoesNotInventRectangle()
        {
            var state = new BastionPresentationState(Guid.NewGuid(), "test", 2, 2,
                Array.Empty<ModulePresentationState>());
            Assert.That(state.HullFaces, Is.Empty);
        }

        [Test]
        public void CapturesBastionAndModuleState()
        {
            var bastion =
                new Bastion(
                    name: "snapshot-test",
                    width: 6,
                    deckCount: 3);

            ModuleInstance module =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .StandardGeneratorRoom),
                        new GridPosition(1, 0))
                    .Module;

            module.SetPowerMode(
                ModulePowerMode.Active);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            Assert.That(
                state.BastionId,
                Is.EqualTo(bastion.Id));

            Assert.That(
                state.Name,
                Is.EqualTo(bastion.Name));

            Assert.That(
                state.Width,
                Is.EqualTo(6));

            Assert.That(
                state.DeckCount,
                Is.EqualTo(3));

            Assert.That(
                state.ModuleCount,
                Is.EqualTo(1));

            ModulePresentationState moduleState =
                state.Modules[0];

            Assert.That(
                moduleState.ModuleId,
                Is.EqualTo(module.Id));

            Assert.That(
                moduleState.DefinitionId,
                Is.EqualTo(
                    module.Definition.Id));

            Assert.That(
                moduleState.Position,
                Is.EqualTo(
                    module.Position));

            Assert.That(
                moduleState.CurrentDurability,
                Is.EqualTo(
                    module.CurrentDurability));

            Assert.That(
                moduleState.RequestedPowerMode,
                Is.EqualTo(
                    ModulePowerMode.Active));
        }

        [Test]
        public void CapturedStateDoesNotChangeWithSimulation()
        {
            var bastion =
                new Bastion(
                    name: "immutable-snapshot-test",
                    width: 6,
                    deckCount: 3);

            ModuleInstance module =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .SmallMachineRoom),
                        new GridPosition(0, 0))
                    .Module;

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            ModulePresentationState captured =
                state.Modules[0];

            int capturedDurability =
                captured.CurrentDurability;

            ModulePowerMode capturedPowerMode =
                captured.RequestedPowerMode;

            module.ApplyDamage(
                module.Definition.MaxDurability);

            module.SetPowerMode(
                ModulePowerMode.Offline);

            Assert.That(
                captured.CurrentDurability,
                Is.EqualTo(
                    capturedDurability));

            Assert.That(
                captured.RequestedPowerMode,
                Is.EqualTo(
                    capturedPowerMode));

            Assert.That(
                module.TechnicalState,
                Is.EqualTo(
                    ModuleTechnicalState.Destroyed));

            Assert.That(
                module.RequestedPowerMode,
                Is.EqualTo(
                    ModulePowerMode.Offline));
        }

        [Test]
        public void ModulesAreCapturedInDeterministicGridOrder()
        {
            var bastion =
                new Bastion(
                    name: "ordering-test",
                    width: 6,
                    deckCount: 3);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance upperRight =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(3, 1))
                    .Module;

            ModuleInstance lower =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            ModuleInstance upperLeft =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 1))
                    .Module;

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            CollectionAssert.AreEqual(
                new[]
                {
                    lower.Id,
                    upperLeft.Id,
                    upperRight.Id
                },
                state.Modules
                    .Select(module =>
                        module.ModuleId)
                    .ToArray());
        }

        [Test]
        public void CapturesPassageState()
        {
            var bastion =
                new Bastion(
                    name: "passage-snapshot-test",
                    width: 4,
                    deckCount: 2);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance left =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 0))
                    .Module;

            ModuleInstance right =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            bool adjacencyFound =
                bastion.TryGetModuleAdjacency(
                    left.Id,
                    right.Id,
                    out ModuleAdjacency adjacency);

            Assert.That(
                adjacencyFound,
                Is.True);

            ModulePassagePlacementResult placement =
                bastion.TryInstallPassage(
                    left.Id,
                    right.Id,
                    adjacency.SharedBoundaries[0],
                    ModulePassageType.Door,
                    ModulePassageTraversalMode
                        .Bidirectional);

            Assert.That(
                placement.IsSuccess,
                Is.True);

            placement.Passage.SetState(
                ModulePassageState.Locked);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            Assert.That(
                state.PassageCount,
                Is.EqualTo(1));

            PassagePresentationState passageState =
                state.Passages[0];

            Assert.That(
                passageState.PassageId,
                Is.EqualTo(
                    placement.Passage.Id));

            Assert.That(
                passageState.SourceModuleId,
                Is.EqualTo(left.Id));

            Assert.That(
                passageState.TargetModuleId,
                Is.EqualTo(right.Id));

            Assert.That(
                passageState.Type,
                Is.EqualTo(
                    ModulePassageType.Door));

            Assert.That(
                passageState.State,
                Is.EqualTo(
                    ModulePassageState.Locked));

            Assert.That(
                passageState.IsHorizontal,
                Is.True);
        }

        [Test]
        public void CapturedPassageDoesNotChangeWithSimulation()
        {
            var bastion =
                new Bastion(
                    name: "immutable-passage-test",
                    width: 4,
                    deckCount: 2);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance left =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 0))
                    .Module;

            ModuleInstance right =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            bastion.TryGetModuleAdjacency(
                left.Id,
                right.Id,
                out ModuleAdjacency adjacency);

            ModulePassage passage =
                bastion.TryInstallPassage(
                        left.Id,
                        right.Id,
                        adjacency.SharedBoundaries[0],
                        ModulePassageType.Door,
                        ModulePassageTraversalMode
                            .Bidirectional)
                    .Passage;

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            PassagePresentationState captured =
                state.Passages[0];

            passage.SetState(
                ModulePassageState.Blocked);

            Assert.That(
                captured.State,
                Is.EqualTo(
                    ModulePassageState.Open));

            Assert.That(
                passage.State,
                Is.EqualTo(
                    ModulePassageState.Blocked));
        }

        [Test]
        public void PassagesAreCapturedInDeterministicBoundaryOrder()
        {
            var bastion =
                new Bastion(
                    name: "passage-order-test",
                    width: 4,
                    deckCount: 2);

            ModuleDefinition definition =
                _catalog.GetRequired(
                    ModuleDefinitionIds
                        .SmallMachineRoom);

            ModuleInstance first =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(0, 0))
                    .Module;

            ModuleInstance second =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(1, 0))
                    .Module;

            ModuleInstance third =
                bastion.TryInstallModule(
                        definition,
                        new GridPosition(2, 0))
                    .Module;

            ModulePassage rightPassage =
                AddDoor(
                    bastion,
                    second,
                    third);

            ModulePassage leftPassage =
                AddDoor(
                    bastion,
                    first,
                    second);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            CollectionAssert.AreEqual(
                new[]
                {
                    leftPassage.Id,
                    rightPassage.Id
                },
                state.Passages
                    .Select(passage =>
                        passage.PassageId)
                    .ToArray());
        }

        private static ModulePassage AddDoor(
            Bastion bastion,
            ModuleInstance source,
            ModuleInstance target)
        {
            bool adjacencyFound =
                bastion.TryGetModuleAdjacency(
                    source.Id,
                    target.Id,
                    out ModuleAdjacency adjacency);

            Assert.That(
                adjacencyFound,
                Is.True);

            ModulePassagePlacementResult result =
                bastion.TryInstallPassage(
                    source.Id,
                    target.Id,
                    adjacency.SharedBoundaries[0],
                    ModulePassageType.Door,
                    ModulePassageTraversalMode
                        .Bidirectional);

            Assert.That(
                result.IsSuccess,
                Is.True);

            return result.Passage;
        }

        [Test]
        public void CapturesBrigadeStateAndOperationalPlacement()
        {
            var bastion =
                new Bastion(
                    name: "brigade-snapshot-test",
                    width: 6,
                    deckCount: 2);

            ModuleInstance repairBay =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .StandardRepairBay),
                        new GridPosition(0, 0))
                    .Module;

            var brigade =
                new Brigade(
                    number: 7,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 5,
                    maximumPersonnel: 6,
                    experience: 65,
                    morale: 80,
                    fatigue: 15,
                    nickname: "Стальные руки");

            Assert.That(
                bastion.TryAddBrigade(
                    brigade),
                Is.True);

            BrigadeOperationalResult deployment =
                bastion.TryDeployBrigadeToModule(
                    brigade.Id,
                    repairBay.Id);

            Assert.That(
                deployment.IsSuccess,
                Is.True);

            BrigadeOperationalResult work =
                bastion.TryStartBrigadeWork(
                    brigade.Id);

            Assert.That(
                work.IsSuccess,
                Is.True);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            Assert.That(
                state.BrigadeCount,
                Is.EqualTo(1));

            BrigadePresentationState brigadeState =
                state.Brigades[0];

            Assert.That(
                brigadeState.BrigadeId,
                Is.EqualTo(brigade.Id));

            Assert.That(
                brigadeState.Number,
                Is.EqualTo(7));

            Assert.That(
                brigadeState.Type,
                Is.EqualTo(
                    BrigadeType.Mechanic));

            Assert.That(
                brigadeState.CurrentPersonnel,
                Is.EqualTo(5));

            Assert.That(
                brigadeState.MaximumUsefulPersonnel,
                Is.EqualTo(6));

            Assert.That(
                brigadeState.Experience,
                Is.EqualTo(65));

            Assert.That(
                brigadeState.Morale,
                Is.EqualTo(80));

            Assert.That(
                brigadeState.Fatigue,
                Is.EqualTo(15));

            Assert.That(
                brigadeState.Nickname,
                Is.EqualTo(
                    "Стальные руки"));

            Assert.That(
                brigadeState.CurrentModuleId,
                Is.EqualTo(
                    repairBay.Id));

            Assert.That(
                brigadeState.IsDeployed,
                Is.True);

            Assert.That(
                brigadeState.IsWorking,
                Is.True);
        }

        [Test]
        public void CapturedBrigadeDoesNotChangeWithSimulation()
        {
            var bastion =
                new Bastion(
                    name: "immutable-brigade-test",
                    width: 6,
                    deckCount: 2);

            ModuleInstance module =
                bastion.TryInstallModule(
                        _catalog.GetRequired(
                            ModuleDefinitionIds
                                .StandardRepairBay),
                        new GridPosition(0, 0))
                    .Module;

            var brigade =
                new Brigade(
                    number: 1,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 6,
                    maximumPersonnel: 6,
                    experience: 50,
                    morale: 90,
                    fatigue: 10);

            bastion.TryAddBrigade(
                brigade);

            bastion.TryDeployBrigadeToModule(
                brigade.Id,
                module.Id);

            bastion.TryStartBrigadeWork(
                brigade.Id);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            BrigadePresentationState captured =
                state.Brigades[0];

            brigade.ApplyCasualties(2);
            brigade.ChangeMorale(-30);
            brigade.ChangeFatigue(25);

            bastion.TryStopBrigadeWork(
                brigade.Id);

            Assert.That(
                captured.CurrentPersonnel,
                Is.EqualTo(6));

            Assert.That(
                captured.Morale,
                Is.EqualTo(90));

            Assert.That(
                captured.Fatigue,
                Is.EqualTo(10));

            Assert.That(
                captured.IsWorking,
                Is.True);

            Assert.That(
                brigade.CurrentPersonnel,
                Is.EqualTo(4));

            Assert.That(
                brigade.Morale,
                Is.EqualTo(60));

            Assert.That(
                brigade.Fatigue,
                Is.EqualTo(35));
        }

        [Test]
        public void BrigadesAreCapturedInDeterministicOrder()
        {
            var bastion =
                new Bastion(
                    name: "brigade-order-test",
                    width: 4,
                    deckCount: 2);

            var firstId =
                Guid.Parse(
                    "00000000-0000-0000-0000-000000000001");

            var secondId =
                Guid.Parse(
                    "00000000-0000-0000-0000-000000000002");

            var thirdId =
                Guid.Parse(
                    "00000000-0000-0000-0000-000000000003");

            var laterNumber =
                new Brigade(
                    id: thirdId,
                    number: 3,
                    type: BrigadeType.Gunner,
                    currentPersonnel: 6,
                    maximumPersonnel: 6);

            var sameNumberSecond =
                new Brigade(
                    id: secondId,
                    number: 2,
                    type: BrigadeType.Recruit,
                    currentPersonnel: 6,
                    maximumPersonnel: 6);

            var sameNumberFirst =
                new Brigade(
                    id: firstId,
                    number: 2,
                    type: BrigadeType.Mechanic,
                    currentPersonnel: 6,
                    maximumPersonnel: 6);

            // Добавляем в намеренно перемешанном порядке.
            bastion.TryAddBrigade(
                laterNumber);

            bastion.TryAddBrigade(
                sameNumberSecond);

            bastion.TryAddBrigade(
                sameNumberFirst);

            BastionPresentationState state =
                BastionPresentationStateFactory
                    .Capture(bastion);

            CollectionAssert.AreEqual(
                new[]
                {
                    sameNumberFirst.Id,
                    sameNumberSecond.Id,
                    laterNumber.Id
                },
                state.Brigades
                    .Select(brigade =>
                        brigade.BrigadeId)
                    .ToArray());
        }
    }
}