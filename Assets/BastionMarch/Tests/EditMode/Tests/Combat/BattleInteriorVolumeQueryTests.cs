using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleInteriorVolumeQueryTests
    {
        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing = BattleFacing.Right) =>
            BattleParticipant.FromBastion(bastion, Guid.NewGuid(), new BattlePosition(100m, 10m),
                new BattleGeometry(30m, 8m, facing));

        private static ModuleInstance InstallWide(Bastion bastion)
        {
            var original = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.interior.wide", "test.interior.wide", original.Category,
                original.Type, new GridSize(2, 1), original.MassKg, original.Cost, original.MaxDurability,
                original.DamagedDurabilityThreshold, original.CriticalDurabilityThreshold,
                original.IdlePowerConsumption, original.ActivePowerConsumption, original.HeatGeneration,
                original.CrewRequirement, original.Features);
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            return placement.Module;
        }

        [TestCase(BattleFacing.Right)]
        [TestCase(BattleFacing.Left)]
        public void WideModuleIsOneRegionAndMirroringPreservesLocalIdentity(BattleFacing facing)
        {
            var bastion = new Bastion("Hull", 3, 2);
            var module = InstallWide(bastion);
            var participant = Participant(bastion, facing);
            var start = new BattlePosition(80m, 12m);
            var end = new BattlePosition(120m, 12m);
            var geometry = BattleInteriorVolumeQuery.Assess(participant, start, end);
            Assert.That(geometry.IsComplete, Is.True);
            Assert.That(geometry.Contacts.Count, Is.EqualTo(2));
            var occupied = geometry.Contacts.Single(item => item.ModuleId == module.Id);
            var empty = geometry.Contacts.Single(item => item.IsEmptyCell);
            Assert.That(occupied.Anchor, Is.EqualTo(new GridPosition(0, 0)));
            Assert.That(occupied.Size.Width, Is.EqualTo(2));
            Assert.That(occupied.Size.Height, Is.EqualTo(1));
            Assert.That(empty.Anchor, Is.EqualTo(new GridPosition(2, 0)));
            Assert.That(occupied.Kind, Is.EqualTo(BattleInteriorContactKind.InteriorSpan));
            Assert.That(empty.Kind, Is.EqualTo(BattleInteriorContactKind.InteriorSpan));
            Assert.That(occupied.EntryFraction, Is.EqualTo(facing == BattleFacing.Right ? 0.125m : 0.375m));
            Assert.That(occupied.ExitFraction, Is.EqualTo(facing == BattleFacing.Right ? 0.625m : 0.875m));
            Assert.That(geometry.Contacts[0], Is.SameAs(facing == BattleFacing.Right ? occupied : empty));
            Assert.That(module.CurrentDurability, Is.EqualTo(module.Definition.MaxDurability));
        }

        [Test]
        public void InternalCellSeamOfOneModuleIsNotABoundaryContact()
        {
            var bastion = new Bastion("Hull", 3, 2);
            var module = InstallWide(bastion);
            var geometry = BattleInteriorVolumeQuery.Assess(Participant(bastion),
                new BattlePosition(95m, 11m), new BattlePosition(95m, 13m));
            var contact = geometry.Contacts.Single();
            Assert.That(contact.ModuleId, Is.EqualTo(module.Id));
            Assert.That(contact.Kind, Is.EqualTo(BattleInteriorContactKind.InteriorSpan));
            Assert.That(contact.EntryFraction, Is.Zero);
            Assert.That(contact.ExitFraction, Is.EqualTo(1m));
        }

        [Test]
        public void MissingHullCellsAreNotCompartments()
        {
            var mask = new BastionHullMask(3, 2, new[] { new GridPosition(0, 0), new GridPosition(2, 0) });
            var bastion = new Bastion("Hull", 3, 2, mask);
            var geometry = BattleInteriorVolumeQuery.Assess(Participant(bastion),
                new BattlePosition(80m, 12m), new BattlePosition(120m, 12m));
            Assert.That(geometry.IsComplete, Is.True);
            CollectionAssert.AreEqual(new[] { new GridPosition(0, 0), new GridPosition(2, 0) },
                geometry.Contacts.Select(item => item.Anchor));
            Assert.That(geometry.Contacts.All(item => item.IsEmptyCell), Is.True);
            Assert.That(geometry.Contacts[0].ExitFraction, Is.LessThan(geometry.Contacts[1].EntryFraction));
        }

        [Test]
        public void BoundaryOnlyContactDoesNotClaimInteriorSpan()
        {
            var participant = Participant(new Bastion("Hull", 3, 2));
            var seam = BattleInteriorVolumeQuery.Assess(participant,
                new BattlePosition(95m, 11m), new BattlePosition(95m, 13m));
            Assert.That(seam.Contacts.Count, Is.EqualTo(2));
            Assert.That(seam.Contacts.All(item => item.Kind == BattleInteriorContactKind.BoundaryOnly), Is.True);
            var tangent = BattleInteriorVolumeQuery.Assess(participant,
                new BattlePosition(80m, 5m), new BattlePosition(85m, 10m));
            Assert.That(tangent.Contacts.Single().Kind, Is.EqualTo(BattleInteriorContactKind.BoundaryOnly));
            Assert.That(tangent.Contacts.Single().EntryFraction, Is.EqualTo(1m));
            Assert.That(tangent.Contacts.Single().ExitFraction, Is.EqualTo(1m));
        }

        [Test]
        public void PointAndInteriorSpanAreDistinct()
        {
            var participant = Participant(new Bastion("Hull", 3, 2));
            var point = new BattlePosition(90m, 12m);
            var geometry = BattleInteriorVolumeQuery.Assess(participant, point, point);
            Assert.That(geometry.Contacts.Single().Kind, Is.EqualTo(BattleInteriorContactKind.PointInside));
            Assert.That(geometry.Contacts.Single().EntryFraction, Is.Zero);
            Assert.That(geometry.Contacts.Single().ExitFraction, Is.Zero);
            var segment = BattleInteriorVolumeQuery.Assess(participant, point, new BattlePosition(100m, 12m));
            Assert.That(segment.Contacts.Count, Is.EqualTo(2));
            Assert.That(segment.Contacts[0].Kind, Is.EqualTo(BattleInteriorContactKind.InteriorSpan));
            Assert.That(segment.Contacts[0].EntryFraction, Is.Zero);
            Assert.That(segment.Contacts[0].ExitFraction, Is.EqualTo(0.5m));
            Assert.That(segment.Contacts[1].EntryFraction, Is.EqualTo(0.5m));
            Assert.That(segment.Contacts[1].ExitFraction, Is.EqualTo(1m));
        }

        [Test]
        public void InvalidPoseOrUnrepresentableGeometryCannotAuthorizePartialResult()
        {
            var hull = new Bastion("Hull", 1, 1);
            var missing = BattleParticipant.FromBastion(hull, Guid.NewGuid(), default);
            Assert.That(BattleInteriorVolumeQuery.Assess(missing, default, default).Status,
                Is.EqualTo(BattleInteriorGeometryStatus.PoseUnavailable));
            var small = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Other", default,
                new BattleGeometry(1m, 1m, BattleFacing.Right));
            Assert.That(BattleInteriorVolumeQuery.Assess(small, default, default).Status,
                Is.EqualTo(BattleInteriorGeometryStatus.UnsupportedParticipant));
            var collapsed = BattleParticipant.FromBastion(hull, Guid.NewGuid(),
                new BattlePosition(10000000000000000000000000000m, 0m),
                new BattleGeometry(0.1m, 1m, BattleFacing.Right));
            var result = BattleInteriorVolumeQuery.Assess(collapsed, default, new BattlePosition(1m, 1m));
            Assert.That(result.Status, Is.EqualTo(BattleInteriorGeometryStatus.GeometryUnavailable));
            Assert.That(result.Contacts, Is.Empty);
        }
    }
}
