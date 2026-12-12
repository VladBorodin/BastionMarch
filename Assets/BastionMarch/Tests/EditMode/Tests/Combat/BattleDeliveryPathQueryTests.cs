using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleDeliveryPathQueryTests
    {
        private static readonly Guid Side = Guid.NewGuid();
        private static BattlePosition P(decimal x, decimal y) => new BattlePosition(x, y);

        private static BattleParticipant Participant(Bastion bastion, decimal left) =>
            BattleParticipant.FromBastion(bastion, Side, P(left + bastion.Width * 5m, 0m),
                new BattleGeometry(bastion.Width * 10m, bastion.DeckCount * 10m, BattleFacing.Right));

        private static BattleParticipant Hull(decimal left) => Participant(new Bastion("Hull", 1, 1), left);

        [Test]
        public void ContactOrderPreservesOrdinaryEntryEvents()
        {
            var geometry = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { Hull(0m), Hull(20m) }),
                P(-10m, 5m), P(40m, 5m));
            var order = BattleDeliveryContactOrderQuery.Assess(geometry);
            Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.Ordered));
            Assert.That(order.Geometry, Is.SameAs(geometry));
            Assert.That(order.OrderedPrefix, Is.EqualTo(geometry.Contacts));
            Assert.That(order.BlockedGroup, Is.Null);
        }

        [Test]
        public void AmbiguousParticipantTiePreservesOnlyEarlierOrderedPrefix()
        {
            var near = Hull(0m);
            var geometry = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { near, Hull(20m), Hull(20m) }),
                P(-10m, 5m), P(40m, 5m));
            var order = BattleDeliveryContactOrderQuery.Assess(geometry);
            Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.AmbiguousOrder));
            Assert.That(order.IsComplete, Is.False);
            Assert.That(order.OrderedPrefix.Select(item => item.ParticipantId), Is.EqualTo(new[] { near.Id, near.Id }));
            Assert.That(order.BlockedGroup, Is.SameAs(geometry.ContactGroups[2]));
            Assert.That(order.BlockedGroup.Contacts.Count, Is.EqualTo(2));
        }

        [Test]
        public void ExactCoincidentIndependentShieldsHaveStableModuleOrder()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.order.shield", "test.order.shield.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                { new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 2, 10) });
            var a = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            var b = bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(a.IsSuccess && b.IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.TryRequestShieldConfiguration(a.Module.Id, ShieldCoverageMode.Global, null), Is.True);
            Assert.That(session.TryRequestShieldConfiguration(b.Module.Id, ShieldCoverageMode.Global, null), Is.True);
            var beforeA = a.Module.Shield;
            var beforeB = b.Module.Shield;
            var geometry = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { Participant(bastion, 0m) }),
                P(-10m, 5m), P(-2m, 5m));
            Assert.That(geometry.ContactGroups.Single().Contacts.Count, Is.EqualTo(2));
            var order = BattleDeliveryContactOrderQuery.Assess(geometry);
            Assert.That(order.IsComplete, Is.True);
            Assert.That(order.OrderedPrefix.Select(item => item.ProtectionContact.ShieldContact.ModuleId),
                Is.EqualTo(new[] { a.Module.Id, b.Module.Id }.OrderBy(id => id).ToArray()));
            Assert.That(a.Module.Shield, Is.SameAs(beforeA));
            Assert.That(b.Module.Shield, Is.SameAs(beforeB));
        }

        [Test]
        public void MixedSmallUnitAndHullTieDoesNotChooseByParticipantId()
        {
            var hull = Hull(0m);
            var small = new BattleParticipant(Guid.NewGuid(), Side, "Small unit", P(2m, 0m),
                new BattleGeometry(4m, 2m, BattleFacing.Right));
            var geometry = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { hull, small }),
                P(-10m, 1m), P(20m, 1m));
            var order = BattleDeliveryContactOrderQuery.Assess(geometry);
            Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.AmbiguousOrder));
            Assert.That(order.OrderedPrefix, Is.Empty);
            Assert.That(order.BlockedGroup.Contacts.Any(item => item.EnvelopeContact != null), Is.True);
            Assert.That(order.BlockedGroup.Contacts.Any(item => item.ProtectionContact != null), Is.True);
        }

        [Test]
        public void IncompleteGeometryDoesNotAuthorizeAnOrderedPrefix()
        {
            var missing = new BattleParticipant(Guid.NewGuid(), Side, "Unknown", P(50m, 0m));
            var geometry = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { Hull(0m), missing }),
                P(-10m, 5m), P(20m, 5m));
            var order = BattleDeliveryContactOrderQuery.Assess(geometry);
            Assert.That(order.Status, Is.EqualTo(BattleDeliveryContactOrderStatus.GeometryUnavailable));
            Assert.That(order.OrderedPrefix, Is.Empty);
            Assert.That(order.BlockedGroup, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ContactsFollowDistanceAcrossParticipantsRegardlessOfRosterOrSide(bool reverse)
        {
            var near = Hull(0m);
            var far = Hull(20m);
            var result = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { far, near }),
                reverse ? P(40m, 5m) : P(-10m, 5m), reverse ? P(-10m, 5m) : P(40m, 5m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.BastionPaths.Count, Is.EqualTo(2));
            var expected = new[] { near.Id, near.Id, far.Id, far.Id };
            Assert.That(result.Contacts.Select(item => item.ParticipantId),
                Is.EqualTo(reverse ? expected.Reverse().ToArray() : expected));
            Assert.That(result.Contacts.Select(item => item.EntryFraction), Is.Ordered);
            Assert.That(result.ContactGroups.Count, Is.EqualTo(4));
            Assert.That(result.Contacts.All(item => item.ProtectionContact != null), Is.True);
        }

        [Test]
        public void ShieldOutsideHullEnvelopeIsStillAContact()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.delivery.shield", "test.delivery.shield.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                { new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 2, 10) });
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.TryRequestShieldConfiguration(placement.Module.Id, ShieldCoverageMode.Global, null), Is.True);
            var participant = Participant(bastion, 0m);
            var before = placement.Module.Shield;
            var result = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { participant }), P(-10m, 5m), P(-2m, 5m));
            Assert.That(result.IsComplete, Is.True);
            var contact = result.Contacts.Single();
            Assert.That(contact.ProtectionContact.Kind, Is.EqualTo(BattleProtectionContactKind.Shield));
            Assert.That(contact.ProtectionContact.ShieldContact.ModuleId, Is.EqualTo(placement.Module.Id));
            Assert.That(placement.Module.Shield, Is.SameAs(before));
        }

        [Test]
        public void SmallParticipantRemainsCoarseCandidateBetweenBastions()
        {
            var near = Hull(0m);
            var far = Hull(30m);
            var small = new BattleParticipant(Guid.NewGuid(), Side, "Small unit", P(20m, 0m),
                new BattleGeometry(4m, 10m, BattleFacing.Right));
            var result = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { far, small, near }), P(-10m, 5m), P(50m, 5m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Contacts.Count, Is.EqualTo(5));
            var contact = result.Contacts[2];
            Assert.That(contact.ParticipantId, Is.EqualTo(small.Id));
            Assert.That(contact.EnvelopeContact, Is.Not.Null);
            Assert.That(contact.ProtectionContact, Is.Null);
        }

        [Test]
        public void EqualKeysFromDifferentParticipantsStaySeparateInOneGroup()
        {
            var first = Hull(0m);
            var second = Hull(0m);
            var result = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { second, first }), P(-10m, 5m), P(20m, 5m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.ContactGroups.Count, Is.EqualTo(2));
            foreach (var group in result.ContactGroups)
            {
                Assert.That(group.Contacts.Select(item => item.ParticipantId),
                    Is.EqualTo(new[] { first.Id, second.Id }.OrderBy(id => id).ToArray()));
                Assert.That(group.Contacts.Count, Is.EqualTo(2));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissingGeometryBlocksGlobalOrderRatherThanSilentlyDroppingParticipant(bool bastion)
        {
            var known = Hull(0m);
            var missing = bastion ? BattleParticipant.FromBastion(new Bastion("Unknown", 1, 1), Side, P(50m, 0m))
                : new BattleParticipant(Guid.NewGuid(), Side, "Unknown", P(50m, 0m));
            var result = BattleDeliveryPathQuery.Assess(new BattleSpace(new[] { known, missing }), P(-10m, 5m), P(20m, 5m));
            Assert.That(result.IsComplete, Is.False);
            Assert.That(result.UnresolvedParticipantIds, Is.EqualTo(new[] { missing.Id }));
            Assert.That(result.Contacts, Is.Empty);
            Assert.That(result.ContactGroups, Is.Empty);
            Assert.That(result.BastionPaths.Single(item => item.ParticipantId == known.Id).Contacts.Count, Is.EqualTo(2));
        }
    }
}
