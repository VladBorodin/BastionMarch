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
    public sealed class BattleProtectionPathQueryTests
    {
        private static BattlePosition P(decimal x, decimal y) => new BattlePosition(x, y);

        private static BattleParticipant Participant(Bastion bastion) =>
            BattleParticipant.FromBastion(bastion, Guid.NewGuid(), P(bastion.Width * 5m, 0m),
                new BattleGeometry(bastion.Width * 10m, bastion.DeckCount * 10m, BattleFacing.Right));

        private static ModuleInstance InstallShield(Bastion bastion)
        {
            var sample = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition("test.protection.shield", "test.protection.shield.name",
                sample.Category, sample.Type, new GridSize(1, 1), 1, 1, 10, 5, 2, 0, 1, 0,
                new CrewRequirement(0, 0, 0), new IModuleFeatureDefinition[]
                { new ShieldModuleFeatureDefinition(new ShieldFieldDefinition(100, 10, 1, 3, 1), true, null, 2, 10) });
            var placement = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(placement.IsSuccess, Is.True);
            return placement.Module;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ShieldAndStructuralCandidatesFollowEitherPathDirection(bool reverse)
        {
            var bastion = new Bastion("Hull", 2, 1);
            var shield = InstallShield(bastion);
            Configure(bastion, shield);
            var before = shield.Shield;
            var result = BattleProtectionPathQuery.Assess(Participant(bastion),
                reverse ? P(30m, 5m) : P(-10m, 5m), reverse ? P(-10m, 5m) : P(30m, 5m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Contacts.Select(item => item.Kind), Is.EqualTo(new[] {
                BattleProtectionContactKind.Shield, BattleProtectionContactKind.StructuralBoundary,
                BattleProtectionContactKind.StructuralBoundary, BattleProtectionContactKind.StructuralBoundary,
                BattleProtectionContactKind.Shield }));
            Assert.That(result.Contacts.Select(item => item.EntryFraction), Is.EqualTo(new[] { .125d, .25d, .5d, .75d, .875d }));
            Assert.That(result.Contacts[2].BastionContact.BoundaryContact.Partition.HasValue, Is.True);
            Assert.That(result.Contacts[0].ShieldContact.ModuleId, Is.EqualTo(shield.Id));
            Assert.That(shield.Shield, Is.SameAs(before));
        }

        [Test]
        public void EquipmentOutsideFieldPrecedesShieldAndHullOpeningRemainsNested()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var shield = InstallShield(bastion);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var opening = new BastionExteriorOpening(Guid.NewGuid(), face, BastionExteriorOpeningType.Hatch, 0m, 1m);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face },
                new[] { new BastionAttachmentLocalBounds(0m, 1m, 1m, 2m) },
                Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>());
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Configure(bastion, shield);
            var result = BattleProtectionPathQuery.Assess(Participant(bastion), P(5m, 25m), P(5m, 5m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Contacts.Select(item => item.Kind), Is.EqualTo(new[] {
                BattleProtectionContactKind.ExteriorAttachment, BattleProtectionContactKind.Shield,
                BattleProtectionContactKind.StructuralBoundary }));
            Assert.That(result.Contacts[0].BastionContact.AttachmentContact.AttachmentId, Is.EqualTo(attachment.Id));
            Assert.That(result.Contacts[2].BastionContact.BoundaryContact.ExteriorOpenings.Single().Opening, Is.SameAs(opening));
        }

        [Test]
        public void EqualEntryFractionsRetainIndependentShieldAndAttachmentCandidates()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var shield = InstallShield(bastion);
            var face = new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { face },
                new[] { new BastionAttachmentLocalBounds(0m, 1m, 1m, 1.5m) },
                Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>());
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Configure(bastion, shield);
            var result = BattleProtectionPathQuery.Assess(Participant(bastion), P(5m, 25m), P(5m, 5m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Contacts.Count, Is.EqualTo(3));
            Assert.That(result.Contacts[0].EntryFraction, Is.EqualTo(result.Contacts[1].EntryFraction));
            Assert.That(result.Contacts.Take(2).Select(item => item.Kind), Is.EquivalentTo(new[] {
                BattleProtectionContactKind.Shield, BattleProtectionContactKind.ExteriorAttachment }));
        }

        [Test]
        public void ShieldCornerIsOneGroupButStructuralCornerRetainsTwoCandidates()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var shield = InstallShield(bastion);
            Configure(bastion, shield);
            var result = BattleProtectionPathQuery.Assess(Participant(bastion), P(-15m, 25m), P(5m, 5m));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Contacts.Count, Is.EqualTo(3));
            Assert.That(result.Contacts[0].ShieldContact.Contacts.Count, Is.EqualTo(2));
            Assert.That(result.Contacts[0].ShieldContact.IsStrictCrossing, Is.False);
            Assert.That(result.Contacts.Skip(1).Select(item => item.EntryFraction), Is.All.EqualTo(.75d));
            Assert.That(result.Contacts.Skip(1).Select(item => item.BastionContact.BoundaryContact.Contact.Kind),
                Is.All.EqualTo(BattleBoundaryContactKind.Touch));
        }

        [Test]
        public void MissingPoseIsNotAnEmptySuccessfulPath()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var participant = BattleParticipant.FromBastion(bastion, Guid.NewGuid(), P(5m, 0m));
            var result = BattleProtectionPathQuery.Assess(participant, P(-5m, 5m), P(15m, 5m));
            Assert.That(result.Status, Is.EqualTo(BattleProtectionPathStatus.PoseUnavailable));
            Assert.That(result.IsComplete, Is.False);
            Assert.That(result.Contacts, Is.Empty);
        }

        private static void Configure(Bastion bastion, ModuleInstance shield)
        {
            var session = new BastionTurnSession(bastion, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.That(session.TryRequestShieldConfiguration(shield.Id, ShieldCoverageMode.Global, null), Is.True);
        }
    }
}
