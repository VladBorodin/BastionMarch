using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleExteriorWeaponPathQueryTests
    {
        private static BattlePosition P(decimal x, decimal y) => new BattlePosition(x, y);
        private static BastionHullFace Roof => new BastionHullFace(new GridPosition(0, 0), GridDirection.Up);
        private static BastionAttachmentLocalBounds R(decimal x1, decimal y1, decimal x2, decimal y2) =>
            new BastionAttachmentLocalBounds(x1, y1, x2, y2);
        private static Guid InstallModule(Bastion bastion)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                new GridSize(1, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration, source.CrewRequirement,
                new IModuleFeatureDefinition[] { new ExteriorSocketFeatureDefinition("turret", ExteriorSocketFunction.WeaponMount,
                    new GridPosition(0, 0), GridDirection.Up) });
            var result = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(result.IsSuccess, Is.True);
            return result.Module.Id;
        }

        private static BastionExteriorAttachment InstallAttachment(Bastion bastion, Guid? moduleId,
            BastionAttachmentLocalBounds[] blockers = null, BastionAttachmentLocalBounds[] contacts = null)
        {
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var item = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Roof }, contacts ?? empty,
                blockers ?? empty, empty, moduleId.HasValue
                    ? new BastionExteriorSocketBinding(moduleId.Value, "turret", Roof) : null);
            Assert.That(bastion.TryInstallExteriorAttachment(item), Is.True);
            return item;
        }

        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing = BattleFacing.Right) =>
            BattleParticipant.FromBastion(bastion, Guid.NewGuid(), P(bastion.Width * 5m, 0m),
                new BattleGeometry(bastion.Width * 10m, bastion.DeckCount * 10m, facing));

        private static BattleExteriorWeaponPathStatus Assess(BattleParticipant participant, Guid moduleId,
            BastionExteriorAttachment attachment, decimal x1, decimal y1, decimal x2, decimal y2) =>
            BattleExteriorWeaponPathQuery.Assess(participant, moduleId, attachment.Id, P(x1, y1), P(x2, y2));

        [TestCase(BattleFacing.Right, 6, 20)]
        [TestCase(BattleFacing.Left, 4, -10)]
        public void MuzzleMayLeaveOwnObstructionAtLaunchButNotTravelThroughIt(BattleFacing facing, int x, int endX)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var moduleId = InstallModule(bastion);
            var turret = InstallAttachment(bastion, moduleId, new[] { R(0.2m, 1m, 0.6m, 2m) });
            var p = Participant(bastion, facing);
            Assert.That(Assess(p, moduleId, turret, x, 15m, endX, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.ClearGeometry));
            Assert.That(Assess(p, moduleId, turret, x, 15m, 10m - x, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.AttachmentObstruction));
        }

        [TestCase(5, 5)]
        [TestCase(5, 10)]
        public void StartInOrOnHullIsRejected(int x, int y)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var turret = InstallAttachment(bastion, id);
            Assert.That(Assess(Participant(bastion), id, turret, x, y, 20m, 20m), Is.EqualTo(BattleExteriorWeaponPathStatus.StartInHull));
        }

        [Test]
        public void HullCrossingAndCornerTouchAreObstructions()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var turret = InstallAttachment(bastion, id);
            var p = Participant(bastion);
            Assert.That(Assess(p, id, turret, 5m, 15m, 5m, -5m), Is.EqualTo(BattleExteriorWeaponPathStatus.HullContact));
            Assert.That(Assess(p, id, turret, 5m, 15m, 15m, 5m), Is.EqualTo(BattleExteriorWeaponPathStatus.HullContact));
        }

        [Test]
        public void EmptyPartOfEnvelopeIsNotHull()
        {
            var mask = new BastionHullMask(2, 1, new[] { new GridPosition(0, 0) });
            var bastion = new Bastion("Hull", 2, 1, mask);
            var id = InstallModule(bastion);
            var turret = InstallAttachment(bastion, id);
            Assert.That(Assess(Participant(bastion), id, turret, 15m, 5m, 25m, 5m), Is.EqualTo(BattleExteriorWeaponPathStatus.ClearGeometry));
        }

        [Test]
        public void OtherEquipmentBlocksEvenAtLaunchAndContactOnlyDoesNotBlock()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var turret = InstallAttachment(bastion, id);
            var region = new[] { R(0.2m, 1m, 0.6m, 2m) };
            InstallAttachment(bastion, null, contacts: region);
            var p = Participant(bastion);
            Assert.That(Assess(p, id, turret, 6m, 15m, 20m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.ClearGeometry));
            var blocker = InstallAttachment(bastion, null, blockers: region);
            Assert.That(Assess(p, id, turret, 6m, 15m, 20m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.AttachmentObstruction));
            Assert.That(bastion.TryRemoveExteriorAttachment(blocker.Id, out _), Is.True);
            Assert.That(Assess(p, id, turret, 6m, 15m, 20m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.ClearGeometry));
        }

        [Test]
        public void OwnLaterObstructionCannotBeIgnored()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var turret = InstallAttachment(bastion, id, new[] { R(0.2m, 1m, 0.6m, 2m), R(0.8m, 1m, 1m, 2m) });
            Assert.That(Assess(Participant(bastion), id, turret, 6m, 15m, 20m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.AttachmentObstruction));
        }

        [Test]
        public void MissingUnboundWrongOwnerAndStationaryPathsAreRejected()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var unbound = InstallAttachment(bastion, null);
            var turret = InstallAttachment(bastion, id);
            var p = Participant(bastion);
            Assert.That(Assess(p, id, unbound, 5m, 15m, 20m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.IncompatibleAttachment));
            Assert.That(Assess(p, Guid.NewGuid(), turret, 5m, 15m, 20m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.IncompatibleAttachment));
            Assert.That(Assess(p, id, turret, 5m, 15m, 5m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.DegeneratePath));
            Assert.That(bastion.TryRemoveExteriorAttachment(turret.Id, out _), Is.True);
            Assert.That(Assess(p, id, turret, 5m, 15m, 20m, 15m), Is.EqualTo(BattleExteriorWeaponPathStatus.AttachmentNotFound));
        }
    }
}
