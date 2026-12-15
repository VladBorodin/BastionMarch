using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionExteriorOpeningProtectionTests
    {
        private static ArmorLayerDefinition Cover() => new ArmorLayerDefinition("cover", 100L, 30L, 20L, 1);
        private static BastionExteriorOpening Opening(Bastion bastion, decimal start, decimal end)
        {
            var opening = new BastionExteriorOpening(Guid.NewGuid(),
                new BastionHullFace(new GridPosition(0, 0), GridDirection.Up),
                BastionExteriorOpeningType.Hatch, start, end);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            return opening;
        }

        [Test]
        public void UnconfiguredAndExplicitlyUncoveredAreDifferent()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var opening = Opening(bastion, 0.1m, 0.4m);
            Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out _), Is.False);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(Guid.NewGuid(), Cover(), false), Is.False);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id, null, true), Is.True);
            Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out var uncovered), Is.True);
            Assert.That(uncovered.Status, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Uncovered));
            Assert.That(uncovered.Opening, Is.SameAs(opening));
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(opening.Id, false), Is.False);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(opening.Id, 10L, out _), Is.False);
        }

        [Test]
        public void MovingCoverDoesNotRepairItAndDestroyedCoverCannotClose()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var opening = Opening(bastion, 0.1m, 0.4m);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id, Cover(), false), Is.True);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(opening.Id, 40L, out var damaged), Is.True);
            Assert.That(damaged.Status, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Closed));
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(opening.Id, true), Is.True);
            Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out var open), Is.True);
            Assert.That(open.Status, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Open));
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(opening.Id, 10L, out _), Is.False);
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(opening.Id, false), Is.True);
            Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out var closed), Is.True);
            Assert.That(closed.Cover, Is.SameAs(damaged.Cover));
            Assert.That(closed.Cover.CurrentIntegrity, Is.EqualTo(60L));
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(opening.Id, 60L, out var destroyed), Is.True);
            Assert.That(destroyed.Status, Is.EqualTo(BastionExteriorOpeningProtectionStatus.Destroyed));
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(opening.Id, true), Is.False);
            Assert.That(damaged.Cover.CurrentIntegrity, Is.EqualTo(60L));
        }

        [Test]
        public void CoversAreIndependentAndConstructionRemovalClearsOnlyItsOwnState()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var first = Opening(bastion, 0.1m, 0.4m);
            var second = Opening(bastion, 0.6m, 0.9m);
            var definition = Cover();
            Assert.That(bastion.TryConfigureBaseArmor(definition), Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(first.Id, definition, false), Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(second.Id, definition, false), Is.True);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(first.Id, 50L, out var damaged), Is.True);
            Assert.That(bastion.TryGetExteriorOpeningProtection(second.Id, out var other), Is.True);
            Assert.That(other.Cover.IsIntact, Is.True);
            Assert.That(bastion.TryGetBaseArmor(first.Face, out var armor), Is.True);
            Assert.That(armor.IsIntact, Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(first.Id, Cover(), false), Is.False);
            Assert.That(bastion.TryRemoveExteriorOpening(first.Id, out _), Is.True);
            Assert.That(bastion.TryGetExteriorOpeningProtection(first.Id, out _), Is.False);
            Assert.That(bastion.TryGetExteriorOpeningProtection(second.Id, out var remaining), Is.True);
            Assert.That(remaining, Is.SameAs(other));
            Assert.That(damaged.Cover.CurrentIntegrity, Is.EqualTo(50L));
        }

        [Test]
        public void OpeningSnapshotsKeepCanonicalOrderAfterIndependentRemoval()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var last = new BastionExteriorOpening(Guid.NewGuid(),
                new BastionHullFace(new GridPosition(1, 0), GridDirection.Up),
                BastionExteriorOpeningType.Hatch, 0.1m, 0.4m);
            Assert.That(bastion.TryInstallExteriorOpening(last), Is.True);
            var late = Opening(bastion, 0.6m, 0.9m);
            var early = Opening(bastion, 0.1m, 0.4m);
            var overlap = new BastionExteriorOpening(Guid.NewGuid(), early.Face,
                BastionExteriorOpeningType.Hatch, 0.3m, 0.7m);
            Assert.That(bastion.TryInstallExteriorOpening(overlap), Is.False);
            var all = bastion.ExteriorOpenings;
            var face = bastion.GetExteriorOpenings(early.Face);
            CollectionAssert.AreEqual(new[] { early, late, last }, all);
            CollectionAssert.AreEqual(new[] { early, late }, face);
            Assert.That(bastion.TryRemoveExteriorOpening(early.Id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(early));
            CollectionAssert.AreEqual(new[] { late, last }, bastion.ExteriorOpenings);
            CollectionAssert.AreEqual(new[] { late }, bastion.GetExteriorOpenings(early.Face));
            CollectionAssert.AreEqual(new[] { early, late, last }, all);
            CollectionAssert.AreEqual(new[] { early, late }, face);
        }

        [Test]
        public void LiveSessionCannotReplaceConfiguredProtection()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var configured = Opening(bastion, 0.1m, 0.4m);
            var legacy = Opening(bastion, 0.6m, 0.9m);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(configured.Id, Cover(), false), Is.True);
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.Bastion, Is.SameAs(bastion));
            Assert.That(bastion.TryRemoveExteriorOpening(configured.Id, out _), Is.False);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(legacy.Id, Cover(), false), Is.False);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(configured.Id, 10L, out var damaged), Is.True);
            Assert.That(bastion.TrySetExteriorOpeningCoverOpen(configured.Id, true), Is.True);
            Assert.That(damaged.Cover.CurrentIntegrity, Is.EqualTo(90L));
        }
    }
}
