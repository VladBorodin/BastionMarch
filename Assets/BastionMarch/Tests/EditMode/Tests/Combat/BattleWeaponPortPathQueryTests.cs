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
    public sealed class BattleWeaponPortPathQueryTests
    {
        private static BattlePosition P(decimal x, decimal y) => new BattlePosition(x, y);
        private static BastionHullFace Face => new BastionHullFace(new GridPosition(0, 0), GridDirection.Right);
        private static Guid InstallModule(Bastion bastion, ExteriorSocketFunction function = ExteriorSocketFunction.WeaponPort)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                new GridSize(1, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration, source.CrewRequirement,
                new IModuleFeatureDefinition[] { new ExteriorSocketFeatureDefinition("port", function,
                    new GridPosition(0, 0), GridDirection.Right) });
            var result = bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(result.IsSuccess, Is.True);
            return result.Module.Id;
        }

        private static BastionExteriorOpening InstallOpening(Bastion bastion, Guid moduleId,
            BastionExteriorOpeningType type = BastionExteriorOpeningType.WeaponPort, bool bound = true)
        {
            var opening = new BastionExteriorOpening(Guid.NewGuid(), Face, type, 0.3m, 0.7m,
                bound ? new BastionExteriorSocketBinding(moduleId, "port", Face) : null);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            return opening;
        }

        private static BattleParticipant Participant(Bastion bastion, BattleFacing facing = BattleFacing.Right) =>
            BattleParticipant.FromBastion(bastion, Guid.NewGuid(), P(bastion.Width * 5m, 0m),
                new BattleGeometry(bastion.Width * 10m, 10m, facing));

        private static BattleWeaponPortPathStatus Assess(BattleParticipant p, Guid moduleId,
            BastionExteriorOpening opening, decimal x1, decimal y1, decimal x2, decimal y2) =>
            BattleWeaponPortPathQuery.Assess(p, moduleId, opening.Id, P(x1, y1), P(x2, y2));

        [TestCase(BattleFacing.Right, 15)]
        [TestCase(BattleFacing.Left, -5)]
        public void ClearPortCrossingFollowsFacing(BattleFacing facing, int endX)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var opening = InstallOpening(bastion, id);
            Assert.That(Assess(Participant(bastion, facing), id, opening, 5m, 5m, endX, 5m),
                Is.EqualTo(BattleWeaponPortPathStatus.ClearGeometry));
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(7)]
        public void SolidFaceAndPortEndpointAreNotClear(int y)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var opening = InstallOpening(bastion, id);
            Assert.That(Assess(Participant(bastion), id, opening, 5m, y, 15m, y),
                Is.EqualTo(BattleWeaponPortPathStatus.DoesNotCrossOpening));
        }

        [Test]
        public void PathMustCrossNotJustReachPortAndStartInsideModule()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var opening = InstallOpening(bastion, id);
            var p = Participant(bastion);
            Assert.That(Assess(p, id, opening, 5m, 5m, 10m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.DoesNotCrossOpening));
            Assert.That(Assess(p, id, opening, 10m, 5m, 15m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.StartOutsideModule));
            Assert.That(Assess(p, id, opening, 15m, 5m, 5m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.StartOutsideModule));
        }

        [Test]
        public void AnotherPartOfIrregularHullBlocksPathAfterExit()
        {
            var mask = new BastionHullMask(3, 1, new[] { new GridPosition(0, 0), new GridPosition(2, 0) });
            var bastion = new Bastion("Hull", 3, 1, mask);
            var id = InstallModule(bastion);
            var opening = InstallOpening(bastion, id);
            var p = Participant(bastion);
            Assert.That(Assess(p, id, opening, 5m, 5m, 15m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.ClearGeometry));
            Assert.That(Assess(p, id, opening, 5m, 5m, 35m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.OtherBoundaryContact));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyDeclaredFireObstructionGeometryBlocks(bool obstruction)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var opening = InstallOpening(bastion, id);
            var region = new[] { new BastionAttachmentLocalBounds(1.1m, 0.4m, 1.3m, 0.6m) };
            var empty = Array.Empty<BastionAttachmentLocalBounds>();
            var attachment = new BastionExteriorAttachment(Guid.NewGuid(), new[] { Face },
                obstruction ? empty : region, obstruction ? region : empty, region);
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            var p = Participant(bastion);
            Assert.That(Assess(p, id, opening, 5m, 5m, 15m, 5m), Is.EqualTo(obstruction
                ? BattleWeaponPortPathStatus.AttachmentObstruction : BattleWeaponPortPathStatus.ClearGeometry));
            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(Assess(p, id, opening, 5m, 5m, 15m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.ClearGeometry));
        }

        [Test]
        public void UnboundPortWrongOwnerAndRemovedPortAreNotClear()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion);
            var p = Participant(bastion);
            var unbound = InstallOpening(bastion, id, bound: false);
            Assert.That(Assess(p, id, unbound, 5m, 5m, 15m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.IncompatibleOpening));
            Assert.That(bastion.TryRemoveExteriorOpening(unbound.Id, out _), Is.True);
            var opening = InstallOpening(bastion, id);
            Assert.That(Assess(p, Guid.NewGuid(), opening, 5m, 5m, 15m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.IncompatibleOpening));
            Assert.That(bastion.TryRemoveExteriorOpening(opening.Id, out _), Is.True);
            Assert.That(Assess(p, id, opening, 5m, 5m, 15m, 5m), Is.EqualTo(BattleWeaponPortPathStatus.OpeningNotFound));
        }

        [Test]
        public void InfantryHatchIsNotAWeaponPort()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = InstallModule(bastion, ExteriorSocketFunction.InfantryHatch);
            var opening = InstallOpening(bastion, id, BastionExteriorOpeningType.Hatch);
            Assert.That(Assess(Participant(bastion), id, opening, 5m, 5m, 15m, 5m),
                Is.EqualTo(BattleWeaponPortPathStatus.IncompatibleOpening));
        }
    }
}
