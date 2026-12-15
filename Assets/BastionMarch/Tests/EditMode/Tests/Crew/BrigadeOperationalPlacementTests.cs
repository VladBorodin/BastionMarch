using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Crew
{
    [TestFixture]
    public sealed class BrigadeOperationalPlacementTests
    {
        private ModuleDefinitionCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog =
                InitialModuleDefinitions.CreateCatalog();
        }

        [Test]
        public void DeploymentDoesNotAutomaticallyStartWork()
        {
            Bastion bastion =
                CreateBastion();

            ModuleInstance repairBay =
                InstallRepairBay(bastion);

            Brigade brigade =
                CreateMechanics(
                    personnel: 6);

            bastion.TryAddBrigade(
                brigade);

            BrigadeOperationalResult result =
                bastion.TryDeployBrigadeToModule(
                    brigade.Id,
                    repairBay.Id);

            Assert.That(result.IsSuccess, Is.True);

            Assert.That(
                repairBay.OccupyingBrigadeIds,
                Does.Contain(brigade.Id));

            CollectionAssert.DoesNotContain(
                repairBay.WorkingBrigadeIds,
                brigade.Id);

            bastion.TryGetBrigadeOperationalState(
                brigade.Id,
                out BrigadeOperationalState state);

            Assert.That(state.IsDeployed, Is.True);
            Assert.That(state.IsWorking, Is.False);
        }

        [Test]
        public void DeployedBrigadeCanStartWork()
        {
            Bastion bastion =
                CreateBastion();

            ModuleInstance repairBay =
                InstallRepairBay(bastion);

            Brigade brigade =
                CreateMechanics(
                    personnel: 6);

            bastion.TryAddBrigade(brigade);

            bastion.TryDeployBrigadeToModule(
                brigade.Id,
                repairBay.Id);

            BrigadeOperationalResult result =
                bastion.TryStartBrigadeWork(
                    brigade.Id);

            Assert.That(result.IsSuccess, Is.True);

            Assert.That(
                repairBay.WorkingBrigadeIds,
                Does.Contain(brigade.Id));
        }

        [Test]
        public void UndeployedBrigadeCannotStartWork()
        {
            Bastion bastion =
                CreateBastion();

            Brigade brigade =
                CreateMechanics(
                    personnel: 6);

            bastion.TryAddBrigade(
                brigade);

            BrigadeOperationalResult result =
                bastion.TryStartBrigadeWork(
                    brigade.Id);

            Assert.That(result.IsSuccess, Is.False);

            Assert.That(
                result.FailureReason,
                Is.EqualTo(
                    BrigadeOperationalFailureReason
                        .BrigadeNotDeployed));
        }

        [Test]
        public void UndeployingBrigadeAlsoStopsWork()
        {
            Bastion bastion =
                CreateBastion();

            ModuleInstance repairBay =
                InstallRepairBay(bastion);

            Brigade brigade =
                CreateMechanics(
                    personnel: 6);

            bastion.TryAddBrigade(brigade);

            bastion.TryDeployBrigadeToModule(
                brigade.Id,
                repairBay.Id);

            bastion.TryStartBrigadeWork(
                brigade.Id);

            bastion.TryUndeployBrigade(
                brigade.Id);

            Assert.That(
                repairBay.OccupyingBrigadeIds,
                Is.Empty);

            Assert.That(
                repairBay.WorkingBrigadeIds,
                Is.Empty);

            bastion.TryGetBrigadeOperationalState(
                brigade.Id,
                out BrigadeOperationalState state);

            Assert.That(state.IsDeployed, Is.False);
            Assert.That(state.IsWorking, Is.False);
        }

        [Test]
        public void OccupyingButIdleBrigadeDoesNotStaffModule()
        {
            Bastion bastion =
                CreateBastion();

            ModuleInstance repairBay =
                InstallRepairBay(bastion);

            Brigade brigade =
                CreateMechanics(
                    personnel: 6);

            bastion.TryAddBrigade(brigade);

            bastion.TryDeployBrigadeToModule(
                brigade.Id,
                repairBay.Id);

            ModuleStaffingAssessment assessment =
                bastion.CalculateModuleStaffing(
                    repairBay.Id);

            Assert.That(
                assessment.TotalOccupyingPersonnel,
                Is.EqualTo(6));

            Assert.That(
                assessment.TotalWorkingPersonnel,
                Is.Zero);

            Assert.That(
                assessment.State,
                Is.EqualTo(
                    ModuleStaffingState.Unstaffed));
        }

        [Test]
        public void StartingWorkMakesPersonnelCountForStaffing()
        {
            Bastion bastion =
                CreateBastion();

            ModuleInstance repairBay =
                InstallRepairBay(bastion);

            Brigade brigade =
                CreateMechanics(
                    personnel: 6);

            bastion.TryAddBrigade(brigade);

            bastion.TryDeployBrigadeToModule(
                brigade.Id,
                repairBay.Id);

            bastion.TryStartBrigadeWork(
                brigade.Id);

            ModuleStaffingAssessment assessment =
                bastion.CalculateModuleStaffing(
                    repairBay.Id);

            Assert.That(
                assessment.TotalWorkingPersonnel,
                Is.EqualTo(6));

            Assert.That(
                assessment.State,
                Is.EqualTo(
                    ModuleStaffingState.Optimal));
        }

        [Test]
        public void IdleOccupantsCanCauseOvercrowding()
        {
            Bastion bastion =
                CreateBastion();

            ModuleInstance repairBay =
                InstallRepairBay(bastion);

            Brigade workers =
                CreateMechanics(
                    number: 1,
                    personnel: 6);

            Brigade idleOccupants =
                CreateMechanics(
                    number: 2,
                    personnel: 6);

            bastion.TryAddBrigade(workers);
            bastion.TryAddBrigade(idleOccupants);

            bastion.TryDeployBrigadeToModule(
                workers.Id,
                repairBay.Id);

            bastion.TryDeployBrigadeToModule(
                idleOccupants.Id,
                repairBay.Id);

            bastion.TryStartBrigadeWork(
                workers.Id);

            ModuleStaffingAssessment assessment =
                bastion.CalculateModuleStaffing(
                    repairBay.Id);

            Assert.That(
                assessment.TotalOccupyingPersonnel,
                Is.EqualTo(12));

            Assert.That(
                assessment.TotalWorkingPersonnel,
                Is.EqualTo(6));

            Assert.That(
                assessment.IsOvercrowded,
                Is.True);

            Assert.That(
                assessment.State,
                Is.EqualTo(
                    ModuleStaffingState.Optimal));
        }

        [Test]
        public void RemovingModuleClearsPresenceAndWork()
        {
            Bastion bastion =
                CreateBastion();

            ModuleInstance repairBay =
                InstallRepairBay(bastion);

            Brigade brigade =
                CreateMechanics(
                    personnel: 6);

            bastion.TryAddBrigade(brigade);

            bastion.TryDeployBrigadeToModule(
                brigade.Id,
                repairBay.Id);

            bastion.TryStartBrigadeWork(
                brigade.Id);

            bastion.TryRemoveModule(
                repairBay.Id,
                out _);

            bastion.TryGetBrigadeOperationalState(
                brigade.Id,
                out BrigadeOperationalState state);

            Assert.That(state.IsDeployed, Is.False);
            Assert.That(state.IsWorking, Is.False);
        }

        [Test]
        public void RetainedMembershipViewsTrackLegalMovementAndRemoval()
        {
            var bastion = CreateBastion();
            var definition = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var sourcePlacement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var targetPlacement = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(sourcePlacement.IsSuccess && targetPlacement.IsSuccess, Is.True);
            var source = sourcePlacement.Module;
            var target = targetPlacement.Module;
            Assert.That(bastion.TryGetModuleAdjacency(source.Id, target.Id, out var adjacency), Is.True);
            var passage = bastion.TryInstallPassage(source.Id, target.Id, adjacency.SharedBoundaries[0],
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(passage.IsSuccess, Is.True);
            var brigade = CreateMechanics(6);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            var sourceOccupants = source.OccupyingBrigadeIds;
            var sourceWorkers = source.WorkingBrigadeIds;
            var targetOccupants = target.OccupyingBrigadeIds;
            var targetWorkers = target.WorkingBrigadeIds;

            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, source.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(brigade.Id).IsSuccess, Is.True);
            foreach (var view in new[] { sourceOccupants, sourceWorkers })
            {
                var collection = (ICollection<Guid>)view;
                Assert.That(collection.Contains(brigade.Id), Is.True);
                Assert.Throws<NotSupportedException>(() => collection.Remove(brigade.Id));
                Assert.Throws<NotSupportedException>(() => collection.Clear());
                Assert.Throws<NotSupportedException>(() => collection.Add(Guid.NewGuid()));
                CollectionAssert.AreEqual(new[] { brigade.Id }, view);
            }
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var initial), Is.True);
            Assert.That(initial, Is.SameAs(source));
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var before), Is.True);
            Assert.That(before.IsWorking, Is.True);

            Assert.That(bastion.TryMoveBrigade(brigade.Id, source.Id, target.Id, passage.Passage.Id).IsSuccess, Is.True);
            Assert.That(sourceOccupants, Is.Empty);
            Assert.That(sourceWorkers, Is.Empty);
            CollectionAssert.AreEqual(new[] { brigade.Id }, targetOccupants);
            Assert.That(targetWorkers, Is.Empty);
            Assert.That(targetOccupants.Contains(brigade.Id), Is.True);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(target));
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var moved), Is.True);
            Assert.That(moved.CurrentModuleId, Is.EqualTo(target.Id));
            Assert.That(moved.IsWorking, Is.False);

            Assert.That(bastion.TryStartBrigadeWork(brigade.Id).IsSuccess, Is.True);
            CollectionAssert.AreEqual(new[] { brigade.Id }, targetWorkers);
            Assert.That(bastion.TryRemoveModule(target.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(target));
            Assert.That(targetOccupants, Is.Empty);
            Assert.That(targetWorkers, Is.Empty);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var after), Is.True);
            Assert.That(after.IsDeployed || after.IsWorking, Is.False);
            Assert.That(bastion.TryGetBrigade(brigade.Id, out var registered), Is.True);
            Assert.That(registered, Is.SameAs(brigade));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AssessedSwapKeepsBothPlacementIndexesConsistent(bool rejectLast)
        {
            var bastion = CreateBastion();
            var definition = _catalog.GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var leftPlacement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var rightPlacement = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(leftPlacement.IsSuccess && rightPlacement.IsSuccess, Is.True);
            var left = leftPlacement.Module;
            var right = rightPlacement.Module;
            Assert.That(bastion.TryGetModuleAdjacency(left.Id, right.Id, out var adjacency), Is.True);
            var passage = bastion.TryInstallPassage(left.Id, right.Id, adjacency.SharedBoundaries[0],
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(passage.IsSuccess, Is.True);
            var first = CreateMechanics(6, 1);
            var second = CreateMechanics(6, 2);
            Assert.That(bastion.TryAddBrigade(first) && bastion.TryAddBrigade(second), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(first.Id, left.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(second.Id, right.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(first.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(second.Id).IsSuccess, Is.True);
            var leftOccupants = left.OccupyingBrigadeIds;
            var rightOccupants = right.OccupyingBrigadeIds;
            var leftWorkers = left.WorkingBrigadeIds;
            var rightWorkers = right.WorkingBrigadeIds;
            var firstMove = bastion.AssessBrigadeMove(first.Id, left.Id, right.Id, passage.Passage.Id);
            var secondMove = bastion.AssessBrigadeMove(second.Id, right.Id, left.Id, passage.Passage.Id);
            Assert.That(firstMove.IsAllowed && secondMove.IsAllowed, Is.True);
            var moves = new[] { firstMove, secondMove };

            if (rejectLast)
            {
                second.ApplyCasualties(second.CurrentPersonnel);
                Assert.Throws<InvalidOperationException>(() => bastion.CommitAssessedBrigadeMoves(moves));
                CollectionAssert.AreEqual(new[] { first.Id }, leftOccupants);
                CollectionAssert.AreEqual(new[] { second.Id }, rightOccupants);
                CollectionAssert.AreEqual(new[] { first.Id }, leftWorkers);
                CollectionAssert.AreEqual(new[] { second.Id }, rightWorkers);
            }
            else
            {
                var results = bastion.CommitAssessedBrigadeMoves(moves);
                Assert.That(results.Count, Is.EqualTo(2));
                CollectionAssert.AreEqual(new[] { second.Id }, leftOccupants);
                CollectionAssert.AreEqual(new[] { first.Id }, rightOccupants);
                Assert.That(leftWorkers, Is.Empty);
                Assert.That(rightWorkers, Is.Empty);
            }

            Assert.That(bastion.TryGetBrigadeLocation(first.Id, out var firstLocation), Is.True);
            Assert.That(firstLocation, Is.SameAs(rejectLast ? left : right));
            Assert.That(bastion.TryGetBrigadeLocation(second.Id, out var secondLocation), Is.True);
            Assert.That(secondLocation, Is.SameAs(rejectLast ? right : left));
            Assert.That(bastion.TryGetBrigadeOperationalState(first.Id, out var firstState), Is.True);
            Assert.That(bastion.TryGetBrigadeOperationalState(second.Id, out var secondState), Is.True);
            Assert.That(firstState.CurrentModuleId, Is.EqualTo(firstLocation.Id));
            Assert.That(secondState.CurrentModuleId, Is.EqualTo(secondLocation.Id));
            Assert.That(firstState.IsWorking, Is.EqualTo(rejectLast));
            Assert.That(secondState.IsWorking, Is.EqualTo(rejectLast));
        }

        [Test]
        public void DisbandedInternalBrigadeRemainsRegisteredUntilExplicitRemoval()
        {
            var bastion = CreateBastion();
            var module = InstallRepairBay(bastion);
            var brigade = CreateMechanics(6);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(brigade.Id).IsSuccess, Is.True);
            var occupants = module.OccupyingBrigadeIds;
            var workers = module.WorkingBrigadeIds;

            brigade.ApplyCasualties(brigade.CurrentPersonnel);
            Assert.That(brigade.IsDisbanded, Is.True);
            Assert.That(bastion.BrigadeCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetBrigade(brigade.Id, out var registered), Is.True);
            Assert.That(registered, Is.SameAs(brigade));
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var location), Is.True);
            Assert.That(location, Is.SameAs(module));
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var state), Is.True);
            Assert.That(state.CurrentModuleId, Is.EqualTo(module.Id));
            Assert.That(state.IsWorking, Is.True);
            CollectionAssert.AreEqual(new[] { brigade.Id }, occupants);
            CollectionAssert.AreEqual(new[] { brigade.Id }, workers);
            var roster = bastion.CalculateCrewRosterSummary();
            Assert.That(roster.ActiveBrigadeCount, Is.Zero);
            Assert.That(roster.TotalPersonnel, Is.Zero);
            var staffing = bastion.CalculateModuleStaffing(module.Id);
            Assert.That(staffing.OccupyingBrigadeCount, Is.Zero);
            Assert.That(staffing.WorkingBrigadeCount, Is.Zero);
            Assert.That(staffing.TotalOccupyingPersonnel, Is.Zero);
            Assert.That(staffing.TotalWorkingPersonnel, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => brigade.Reinforce(3));

            Assert.That(bastion.TryRemoveBrigade(brigade.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(brigade));
            Assert.That(bastion.BrigadeCount, Is.Zero);
            Assert.That(occupants, Is.Empty);
            Assert.That(workers, Is.Empty);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out _), Is.False);
        }

        private static Bastion CreateBastion()
        {
            return new Bastion(
                name: "brigade-placement-test",
                width: 8,
                deckCount: 3);
        }

        private ModuleInstance InstallRepairBay(
            Bastion bastion)
        {
            return bastion.TryInstallModule(
                    _catalog.GetRequired(
                        ModuleDefinitionIds
                            .StandardRepairBay),
                    new GridPosition(0, 0))
                .Module;
        }

        private static Brigade CreateMechanics(
            int personnel,
            int number = 1)
        {
            return new Brigade(
                number: number,
                type: BrigadeType.Mechanic,
                currentPersonnel: personnel,
                maximumPersonnel: personnel,
                experience: 50);
        }
    }
}