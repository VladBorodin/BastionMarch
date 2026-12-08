using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleBastionBoundaryContactQueryTests
    {
        [TestCase(BattleFacing.Right)]
        [TestCase(BattleFacing.Left)]
        public void ContactsFollowTrajectoryAndPreserveLocalKeys(BattleFacing facing)
        {
            var participant = Participant(new Bastion("Hull", 3, 1), facing);
            var hits = Query(participant, -10m, 5m, 40m, 5m);
            CollectionAssert.AreEqual(new[] { 0m, 10m, 20m, 30m }, hits.Select(h => h.Contact.EntryPoint.X));
            Assert.That(hits.All(h => h.ParticipantId == participant.Id), Is.True);
            Assert.That(hits[0].ExteriorFace.Value.Direction, Is.EqualTo(facing == BattleFacing.Right ? GridDirection.Left : GridDirection.Right));
            Assert.That(hits[1].Partition.HasValue, Is.True);
            Assert.That(hits[2].Partition.HasValue, Is.True);
            Assert.That(hits[3].ExteriorFace.Value.Direction, Is.EqualTo(facing == BattleFacing.Right ? GridDirection.Right : GridDirection.Left));
            var reverse = Query(participant, 40m, 5m, -10m, 5m);
            CollectionAssert.AreEqual(hits.Select(h => h.Contact.EntryPoint).Reverse(), reverse.Select(h => h.Contact.EntryPoint));
        }

        [Test]
        public void LargeModuleHasNoArtificialInternalContact()
        {
            var bastion = new Bastion("Hull", 3, 2);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.LargeMachineRoom);
            Assert.That(bastion.TryInstallModule(definition, new GridPosition(0, 0)).IsSuccess, Is.True);
            var hits = Query(Participant(bastion), -1m, 5m, 31m, 5m);
            CollectionAssert.AreEqual(new[] { 0m, 20m, 30m }, hits.Select(h => h.Contact.EntryPoint.X));
        }

        [Test]
        public void MaskVoidIsNotSolidEnvelopeOrInternalPartition()
        {
            var mask = new BastionHullMask(2, 2, new[] { new GridPosition(0, 0), new GridPosition(0, 1), new GridPosition(1, 0) });
            var participant = Participant(new Bastion("Hull", 2, 2, mask));
            var hits = Query(participant, 11m, 15m, 25m, 15m);
            Assert.That(hits, Is.Empty);
            hits = Query(participant, -1m, 15m, 25m, 15m);
            CollectionAssert.AreEqual(new[] { 0m, 10m }, hits.Select(h => h.Contact.EntryPoint.X));
            Assert.That(hits.All(h => h.ExteriorFace.HasValue && !h.Partition.HasValue), Is.True);
        }

        [TestCase(BattleFacing.Right)]
        [TestCase(BattleFacing.Left)]
        public void ExteriorOpeningIsMetadataOnlyWhenItsIntervalIsContacted(BattleFacing facing)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Down);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0.2m, 0.4m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            var participant = Participant(bastion, facing);
            decimal x = facing == BattleFacing.Right ? 3m : 7m;
            var hit = Query(participant, x, -5m, x, 5m).Single();
            Assert.That(hit.ExteriorFace.Value, Is.EqualTo(face));
            Assert.That(hit.ExteriorOpenings.Single().Opening, Is.SameAs(opening));
            Assert.That(hit.ExteriorOpenings.Single().Contact.EntryPoint, Is.EqualTo(hit.Contact.EntryPoint));
            Assert.That(Query(participant, 5m, -5m, 5m, 5m).Single().ExteriorOpenings, Is.Empty);
            Assert.That(bastion.TryRemoveExteriorOpening(opening.Id, out _), Is.True);
            Assert.That(Query(participant, x, -5m, x, 5m).Single().ExteriorOpenings, Is.Empty);
            Assert.That(hit.ExteriorOpenings.Count, Is.EqualTo(1));
        }

        [Test]
        public void CollinearContactRetainsSeveralOpeningIntervalsInTravelOrder()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Down);
            var first = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0.1m, 0.2m);
            var second = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0.6m, 0.8m);
            Assert.That(bastion.TryInstallExteriorOpening(second), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(first), Is.True);
            var hit = Query(Participant(bastion), 9m, 0m, 1m, 0m).Single();
            Assert.That(hit.Contact.Kind, Is.EqualTo(BattleBoundaryContactKind.CollinearOverlap));
            CollectionAssert.AreEqual(new[] { second, first }, hit.ExteriorOpenings.Select(h => h.Opening));
            Assert.That(hit.ExteriorOpenings[0].Contact.EntryPoint.X, Is.EqualTo(8m));
            Assert.That(hit.ExteriorOpenings[0].Contact.ExitPoint.X, Is.EqualTo(6m));
        }

        [Test]
        public void PassageStateIsCapturedWithoutInferringDoorHitOrRemovingPartition()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var a = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var b = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(a.IsSuccess && b.IsSuccess, Is.True);
            var edge = new GridBoundarySegment(new GridPosition(0, 0), new GridPosition(1, 0));
            var result = bastion.TryInstallPassage(a.Module.Id, b.Module.Id, edge, ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(result.IsSuccess, Is.True);
            var participant = Participant(bastion);
            var before = Query(participant, 1m, 5m, 19m, 5m).Single();
            Assert.That(before.PartitionOpening.PassageId, Is.EqualTo(result.Passage.Id));
            result.Passage.SetState(ModulePassageState.Closed);
            var after = Query(participant, 1m, 5m, 19m, 5m).Single();
            Assert.That(before.PartitionOpening.State, Is.EqualTo(ModulePassageState.Open));
            Assert.That(after.PartitionOpening.State, Is.EqualTo(ModulePassageState.Closed));
            Assert.That(after.Partition.Value, Is.EqualTo(edge));
            Assert.That(bastion.TryRemovePassage(result.Passage.Id, out _), Is.True);
            Assert.That(Query(participant, 1m, 5m, 19m, 5m).Single().PartitionOpening, Is.Null);
        }

        [Test]
        public void CornerContactsRemainSeparateAndReadOnly()
        {
            var hits = Query(Participant(new Bastion("Hull", 1, 1)), -1m, -1m, 1m, 1m);
            Assert.That(hits.Count, Is.EqualTo(2));
            Assert.That(hits.All(h => h.Contact.Kind == BattleBoundaryContactKind.Touch), Is.True);
            Assert.That(hits[0].Contact.EntryPoint, Is.EqualTo(hits[1].Contact.EntryPoint));
            Assert.That(hits[0].ExteriorFace.Value.Direction, Is.EqualTo(GridDirection.Left));
            Assert.That(hits[1].ExteriorFace.Value.Direction, Is.EqualTo(GridDirection.Down));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleBastionBoundaryContact>)hits).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<BattleExteriorOpeningContact>)hits[0].ExteriorOpenings).Clear());
        }

        [Test]
        public void MissingBastionOrGeometryIsNotReportedAsMiss()
        {
            Assert.Throws<ArgumentNullException>(() => Query(null, 0m, 0m, 1m, 1m));
            var point = new BattlePosition(0m, 0m);
            var noGeometry = BattleParticipant.FromBastion(new Bastion("Hull", 1, 1), Guid.NewGuid(), point);
            Assert.Throws<ArgumentException>(() => Query(noGeometry, 0m, 0m, 1m, 1m));
            var noBastion = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Other", point, new BattleGeometry(10m, 10m, BattleFacing.Right));
            Assert.Throws<ArgumentException>(() => Query(noBastion, 0m, 0m, 1m, 1m));
        }

        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing = BattleFacing.Right) =>
            BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(bastion.Width * 5m, 0m),
                new BattleGeometry(bastion.Width * 10m, bastion.DeckCount * 10m, facing));

        private static IReadOnlyList<BattleBastionBoundaryContact> Query(BattleParticipant participant,
            decimal x1, decimal y1, decimal x2, decimal y2) => BattleBastionBoundaryContactQuery.Assess(participant,
                new BattlePosition(x1, y1), new BattlePosition(x2, y2));
    }
}
