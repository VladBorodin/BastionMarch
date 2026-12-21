using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Bastions
{
    [TestFixture]
    public sealed class BastionExteriorSocketBindingTests
    {
        private static BastionHullFace Face(int x, GridDirection direction) =>
            new BastionHullFace(new GridPosition(x, 0), direction);

        private static ExteriorSocketFeatureDefinition Socket(string key, ExteriorSocketFunction function,
            GridDirection direction) => new ExteriorSocketFeatureDefinition(key, function, new GridPosition(0, 0), direction);

        private static Guid Install(Bastion bastion, int x, params IModuleFeatureDefinition[] features)
        {
            var source = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var definition = new ModuleDefinition(source.Id, source.NameLocalizationKey, source.Category, source.Type,
                new GridSize(1, 1), source.MassKg, source.Cost, source.MaxDurability,
                source.DamagedDurabilityThreshold, source.CriticalDurabilityThreshold, source.IdlePowerConsumption,
                source.ActivePowerConsumption, source.HeatGeneration, source.CrewRequirement, features);
            var result = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(result.IsSuccess, Is.True);
            return result.Module.Id;
        }

        private static BastionExteriorAttachment Attachment(BastionHullFace face, BastionExteriorSocketBinding binding) =>
            new BastionExteriorAttachment(Guid.NewGuid(), new[] { face }, Array.Empty<BastionAttachmentLocalBounds>(),
                Array.Empty<BastionAttachmentLocalBounds>(), Array.Empty<BastionAttachmentLocalBounds>(), binding);

        private static BastionExteriorOpening Opening(BastionHullFace face, BastionExteriorSocketBinding binding,
            BastionExteriorOpeningType type = BastionExteriorOpeningType.Hatch, decimal start = 0m, decimal end = 0.4m) =>
            new BastionExteriorOpening(Guid.NewGuid(), face, type, start, end, binding);

        private static BastionExteriorAttachment Track(Guid motor, string socketKey, int socketX)
        {
            var faces = Enumerable.Range(0, 4).Select(x => Face(x, GridDirection.Down));
            var bounds = new BastionAttachmentLocalBounds(0.06m, -0.78m, 3.94m, 0m);
            return new BastionExteriorAttachment(Guid.NewGuid(), faces, new[] { bounds },
                Array.Empty<BastionAttachmentLocalBounds>(), new[] { bounds },
                new BastionExteriorSocketBinding(motor, socketKey, Face(socketX, GridDirection.Down)),
                BastionExteriorAttachmentKind.TrackedRunningGear);
        }

        [Test]
        public void TrackedRunningGearReservesOnlyExteriorSpanAndOneInternalDrive()
        {
            var bastion = new Bastion("track", 5, 1);
            Guid drive = Install(bastion, 1, Socket("drive", ExteriorSocketFunction.RunningGearMount, GridDirection.Down),
                new PropulsionFeatureDefinition(1200, 20, 2));
            var track = Track(drive, "drive", 1);
            var blocked = new BastionExteriorOpening(Guid.NewGuid(), Face(0, GridDirection.Down),
                BastionExteriorOpeningType.Hatch, 0.1m, 0.9m);
            var free = new BastionExteriorOpening(Guid.NewGuid(), Face(4, GridDirection.Down),
                BastionExteriorOpeningType.Hatch, 0.1m, 0.9m);

            Assert.That(bastion.TryInstallExteriorOpening(blocked), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(track), Is.False);
            Assert.That(bastion.IsExteriorSocketReserved(drive, "drive"), Is.False);
            Assert.That(bastion.TryRemoveExteriorOpening(blocked.Id, out _), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(track), Is.True);
            Assert.That(bastion.IsExteriorSocketReserved(drive, "drive"), Is.True);
            Assert.That(bastion.ModuleCount, Is.EqualTo(1));
            Assert.That(bastion.TryGetModuleAt(new GridPosition(0, 0), out _), Is.False);
            Assert.That(bastion.IsHullCell(new GridPosition(0, -1)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(blocked), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(free), Is.True);
            Assert.That(bastion.TryRemoveModule(drive, out _), Is.False);

            Assert.That(bastion.TryRemoveExteriorAttachment(track.Id, out _), Is.True);
            Assert.That(bastion.IsExteriorSocketReserved(drive, "drive"), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(blocked), Is.True);
            Assert.That(bastion.TryRemoveModule(drive, out _), Is.True);
        }

        [Test]
        public void TrackedRunningGearRejectsWeaponSocketAndMotorlessRoom()
        {
            var bastion = new Bastion("invalid drive", 5, 1);
            Guid wrongSocket = Install(bastion, 0,
                Socket("weapon", ExteriorSocketFunction.WeaponMount, GridDirection.Down),
                new PropulsionFeatureDefinition(1200, 20, 2));
            Guid noMotor = Install(bastion, 1,
                Socket("drive", ExteriorSocketFunction.RunningGearMount, GridDirection.Down));
            Assert.That(bastion.TryInstallExteriorAttachment(Track(wrongSocket, "weapon", 0)), Is.False);
            Assert.That(bastion.TryInstallExteriorAttachment(Track(noMotor, "drive", 1)), Is.False);
            Assert.That(bastion.ExteriorAttachmentCount, Is.Zero);

            var face = Face(1, GridDirection.Down);
            var inside = new BastionAttachmentLocalBounds(1m, 0m, 2m, 1m);
            Assert.Throws<ArgumentException>(() => new BastionExteriorAttachment(Guid.NewGuid(), new[] { face },
                new[] { inside }, Array.Empty<BastionAttachmentLocalBounds>(), new[] { inside },
                new BastionExteriorSocketBinding(noMotor, "drive", face),
                BastionExteriorAttachmentKind.TrackedRunningGear));
        }

        [Test]
        public void RejectedModuleRemovalPreservesRetainedBrigadeMembershipViews()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, 0, Socket("turret", ExteriorSocketFunction.WeaponMount, GridDirection.Up));
            var face = Face(0, GridDirection.Up);
            var attachment = Attachment(face, new BastionExteriorSocketBinding(id, "turret", face));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.TryGetModule(id, out var module), Is.True);
            var brigade = new Brigade(1, BrigadeType.Mechanic, 3, 3);
            Assert.That(bastion.TryAddBrigade(brigade), Is.True);
            var occupants = module.OccupyingBrigadeIds;
            var workers = module.WorkingBrigadeIds;
            Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, id).IsSuccess, Is.True);
            Assert.That(bastion.TryStartBrigadeWork(brigade.Id).IsSuccess, Is.True);

            Assert.That(bastion.TryRemoveModule(id, out var removed), Is.False);
            Assert.That(removed, Is.Null);
            Assert.That(bastion.TryGetModule(id, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(module));
            CollectionAssert.AreEqual(new[] { brigade.Id }, occupants);
            CollectionAssert.AreEqual(new[] { brigade.Id }, workers);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(module));
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var state), Is.True);
            Assert.That(state.CurrentModuleId, Is.EqualTo(id));
            Assert.That(state.IsWorking, Is.True);

            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(bastion.TryRemoveModule(id, out _), Is.True);
            Assert.That(occupants, Is.Empty);
            Assert.That(workers, Is.Empty);
            Assert.That(bastion.TryGetBrigadeLocation(brigade.Id, out _), Is.False);
            Assert.That(bastion.TryGetBrigadeOperationalState(brigade.Id, out var final), Is.True);
            Assert.That(final.IsDeployed || final.IsWorking, Is.False);
        }

        [Test]
        public void BoundModuleRemovalPreservesGridPassageAndPartitionHistory()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, 0, Socket("turret", ExteriorSocketFunction.WeaponMount, GridDirection.Up));
            var neighborId = Install(bastion, 1);
            var cell = new GridPosition(0, 0);
            var neighborCell = new GridPosition(1, 0);
            var mask = bastion.HullMask;
            Assert.That(bastion.TryGetModule(id, out var module), Is.True);
            Assert.That(bastion.TryGetModule(neighborId, out var neighbor), Is.True);
            Assert.That(bastion.TryGetModuleAdjacency(id, neighborId, out var adjacency), Is.True);
            var boundary = adjacency.SharedBoundaries[0];
            var passage = bastion.TryInstallPassage(id, neighborId, boundary,
                ModulePassageType.Door, ModulePassageTraversalMode.Bidirectional);
            Assert.That(passage.IsSuccess, Is.True);
            Assert.That(bastion.TryConfigurePartitionArmor(new ArmorLayerDefinition("partition", 80L, 40L, 20L, 100)), Is.True);
            Assert.That(bastion.TryApplyPartitionArmorDamage(boundary, 10L, out var damaged), Is.True);
            var face = Face(0, GridDirection.Up);
            var attachment = Attachment(face, new BastionExteriorSocketBinding(id, "turret", face));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);

            Assert.That(bastion.TryRemoveModule(id, out var rejected), Is.False);
            Assert.That(rejected, Is.Null);
            Assert.That(bastion.TryGetModuleAt(cell, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(module));
            Assert.That(bastion.TryGetPassage(passage.Passage.Id, out var retainedPassage), Is.True);
            Assert.That(retainedPassage, Is.SameAs(passage.Passage));
            Assert.That(bastion.TryGetPartitionArmor(boundary, out var before), Is.True);
            Assert.That(before.CurrentIntegrity, Is.EqualTo(damaged.CurrentIntegrity));
            Assert.That(bastion.IsExteriorSocketReserved(id, "turret"), Is.True);

            Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(bastion.TryRemoveModule(id, out var removed), Is.True);
            Assert.That(removed, Is.SameAs(module));
            Assert.That(bastion.TryGetModule(id, out _), Is.False);
            Assert.That(bastion.TryGetModuleAt(cell, out _), Is.False);
            Assert.That(bastion.TryGetPassage(passage.Passage.Id, out _), Is.False);
            Assert.That(bastion.TryGetModuleAt(neighborCell, out var remaining), Is.True);
            Assert.That(remaining, Is.SameAs(neighbor));
            Assert.That(bastion.HullMask, Is.SameAs(mask));
            Assert.That(bastion.IsHullCell(cell) && bastion.IsHullCell(neighborCell), Is.True);
            Assert.That(bastion.TryGetPartitionArmor(boundary, out var after), Is.True);
            Assert.That(after.CurrentIntegrity, Is.EqualTo(damaged.CurrentIntegrity));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MixedExteriorBindingsKeepModuleReservedUntilBothAreRemoved(bool removeOpeningFirst)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, 0,
                Socket("turret", ExteriorSocketFunction.WeaponMount, GridDirection.Up),
                Socket("exit", ExteriorSocketFunction.InfantryHatch, GridDirection.Down));
            var top = Face(0, GridDirection.Up);
            var bottom = Face(0, GridDirection.Down);
            var attachment = Attachment(top, new BastionExteriorSocketBinding(id, "turret", top));
            var opening = Opening(bottom, new BastionExteriorSocketBinding(id, "exit", bottom));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(opening), Is.True);
            Assert.That(bastion.TryConfigureExteriorOpeningProtection(opening.Id,
                new ArmorLayerDefinition("test.cover", 100L, 30L, 20L, 1), false), Is.True);
            Assert.That(bastion.TryApplyExteriorOpeningCoverDamage(opening.Id, 25L, out var damaged), Is.True);
            var attachments = bastion.ExteriorAttachments;
            var openings = bastion.ExteriorOpenings;
            Assert.That(bastion.IsExteriorSocketReserved(id, "turret"), Is.True);
            Assert.That(bastion.IsExteriorSocketReserved(id, "exit"), Is.True);
            Assert.That(bastion.TryRemoveModule(id, out _), Is.False);

            if (removeOpeningFirst)
            {
                Assert.That(bastion.TryRemoveExteriorOpening(opening.Id, out var removed), Is.True);
                Assert.That(removed, Is.SameAs(opening));
                Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out _), Is.False);
                Assert.That(bastion.TryGetExteriorAttachment(attachment.Id, out var retained), Is.True);
                Assert.That(retained, Is.SameAs(attachment));
            }
            else
            {
                Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out var removed), Is.True);
                Assert.That(removed, Is.SameAs(attachment));
                Assert.That(bastion.TryGetExteriorOpening(opening.Id, out var retained), Is.True);
                Assert.That(retained, Is.SameAs(opening));
                Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out var protection), Is.True);
                Assert.That(protection, Is.SameAs(damaged));
            }
            Assert.That(bastion.IsExteriorSocketReserved(id, "turret"), Is.EqualTo(removeOpeningFirst));
            Assert.That(bastion.IsExteriorSocketReserved(id, "exit"), Is.EqualTo(!removeOpeningFirst));
            Assert.That(bastion.TryRemoveModule(id, out _), Is.False);
            Assert.That(bastion.TryGetModuleAt(top.Cell, out var module), Is.True);
            Assert.That(module.Id, Is.EqualTo(id));

            if (removeOpeningFirst)
                Assert.That(bastion.TryRemoveExteriorAttachment(attachment.Id, out _), Is.True);
            else
                Assert.That(bastion.TryRemoveExteriorOpening(opening.Id, out _), Is.True);
            Assert.That(bastion.ExteriorAttachmentCount, Is.Zero);
            Assert.That(bastion.ExteriorOpeningCount, Is.Zero);
            Assert.That(bastion.TryGetExteriorOpeningProtection(opening.Id, out _), Is.False);
            Assert.That(bastion.IsExteriorSocketReserved(id, "turret"), Is.False);
            Assert.That(bastion.IsExteriorSocketReserved(id, "exit"), Is.False);
            Assert.That(bastion.TryRemoveModule(id, out var removedModule), Is.True);
            Assert.That(removedModule, Is.SameAs(module));
            CollectionAssert.AreEqual(new[] { attachment }, attachments);
            CollectionAssert.AreEqual(new[] { opening }, openings);
            Assert.That(damaged.Cover.CurrentIntegrity, Is.EqualTo(75L));
        }

        [Test]
        public void AttachmentReservesMatchingSocketUntilRemoved()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, 0, Socket("turret", ExteriorSocketFunction.WeaponMount, GridDirection.Up));
            var face = Face(0, GridDirection.Up);
            var binding = new BastionExteriorSocketBinding(id, "turret", face);
            var first = Attachment(face, binding);
            var second = Attachment(face, binding);
            Assert.That(bastion.TryInstallExteriorAttachment(first), Is.True);
            Assert.That(bastion.IsExteriorSocketReserved(id, "turret"), Is.True);
            Assert.That(bastion.TryInstallExteriorAttachment(second), Is.False);
            Assert.That(bastion.TryGetExteriorAttachment(first.Id, out var stored), Is.True);
            Assert.That(stored.SocketBinding, Is.SameAs(binding));
            Assert.That(bastion.TryRemoveModule(id, out _), Is.False);
            Assert.That(bastion.TryRemoveExteriorAttachment(first.Id, out _), Is.True);
            Assert.That(bastion.IsExteriorSocketReserved(id, "turret"), Is.False);
            Assert.That(bastion.TryInstallExteriorAttachment(second), Is.True);
        }

        [TestCase(BastionExteriorOpeningType.Hatch, ExteriorSocketFunction.InfantryHatch)]
        [TestCase(BastionExteriorOpeningType.GarageGate, ExteriorSocketFunction.GarageGate)]
        [TestCase(BastionExteriorOpeningType.WeaponPort, ExteriorSocketFunction.WeaponPort)]
        public void OpeningReservesMatchingSocketEvenWhenIntervalsDoNotOverlap(BastionExteriorOpeningType type,
            ExteriorSocketFunction function)
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, 0, Socket("exit", function, GridDirection.Down));
            var face = Face(0, GridDirection.Down);
            var binding = new BastionExteriorSocketBinding(id, "exit", face);
            var first = Opening(face, binding, type);
            var second = Opening(face, binding, type, 0.6m, 1m);
            Assert.That(bastion.TryInstallExteriorOpening(first), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(second), Is.False);
            Assert.That(bastion.TryRemoveModule(id, out var removed), Is.False);
            Assert.That(removed, Is.Null);
            Assert.That(bastion.TryRemoveExteriorOpening(first.Id, out _), Is.True);
            Assert.That(bastion.IsExteriorSocketReserved(id, "exit"), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(second), Is.True);
            Assert.That(bastion.TryRemoveExteriorOpening(second.Id, out _), Is.True);
            Assert.That(bastion.TryRemoveModule(id, out _), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(first), Is.False);
        }

        [Test]
        public void IncorrectOwnerFunctionAndFaceDoNotReserveAnything()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var id = Install(bastion, 0, Socket("exit", ExteriorSocketFunction.InfantryHatch, GridDirection.Down));
            var other = Install(bastion, 1);
            var face = Face(0, GridDirection.Down);
            var valid = new BastionExteriorSocketBinding(id, "exit", face);
            Assert.That(bastion.TryInstallExteriorAttachment(Attachment(face, valid)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Opening(face, valid, BastionExteriorOpeningType.GarageGate)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Opening(face, new BastionExteriorSocketBinding(other, "exit", face))), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Opening(Face(0, GridDirection.Up), valid)), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Opening(face, new BastionExteriorSocketBinding(id, "missing", face))), Is.False);
            Assert.That(bastion.IsExteriorSocketReserved(id, "exit"), Is.False);
            Assert.That(bastion.TryInstallExteriorOpening(Opening(face, valid)), Is.True);
        }

        [Test]
        public void DifferentModulesMayUseSameSocketKey()
        {
            var bastion = new Bastion("Hull", 2, 1);
            var a = Install(bastion, 0, Socket("exit", ExteriorSocketFunction.InfantryHatch, GridDirection.Down));
            var b = Install(bastion, 1, Socket("exit", ExteriorSocketFunction.InfantryHatch, GridDirection.Down));
            var fa = Face(0, GridDirection.Down); var fb = Face(1, GridDirection.Down);
            Assert.That(bastion.TryInstallExteriorOpening(Opening(fa, new BastionExteriorSocketBinding(a, "exit", fa))), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(Opening(fb, new BastionExteriorSocketBinding(b, "exit", fb))), Is.True);
        }

        [Test]
        public void FailedGeometryDoesNotReserveSocketAndLegacyGeometryStillWorks()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, 0, Socket("exit", ExteriorSocketFunction.InfantryHatch, GridDirection.Down));
            var face = Face(0, GridDirection.Down);
            var legacy = Opening(face, null);
            var bound = Opening(face, new BastionExteriorSocketBinding(id, "exit", face));
            Assert.That(bastion.TryInstallExteriorOpening(legacy), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(bound), Is.False);
            Assert.That(bastion.IsExteriorSocketReserved(id, "exit"), Is.False);
            Assert.That(bastion.TryRemoveExteriorOpening(legacy.Id, out _), Is.True);
            Assert.That(bastion.TryInstallExteriorOpening(bound), Is.True);
        }

        [Test]
        public void DestroyedModuleRetainsItsConstructiveConnection()
        {
            var bastion = new Bastion("Hull", 1, 1);
            var id = Install(bastion, 0, Socket("turret", ExteriorSocketFunction.WeaponMount, GridDirection.Up));
            var face = Face(0, GridDirection.Up);
            var attachment = Attachment(face, new BastionExteriorSocketBinding(id, "turret", face));
            Assert.That(bastion.TryInstallExteriorAttachment(attachment), Is.True);
            Assert.That(bastion.TryGetModuleAt(face.Cell, out var module), Is.True);
            module.ApplyDamage(module.CurrentDurability);
            Assert.That(bastion.IsExteriorSocketReserved(id, "turret"), Is.True);
            Assert.That(bastion.TryGetExteriorAttachment(attachment.Id, out _), Is.True);
            Assert.That(bastion.TryRemoveModule(id, out _), Is.False);
        }

        [Test]
        public void InvalidBindingIdentityIsRejected()
        {
            var face = Face(0, GridDirection.Up);
            Assert.Throws<ArgumentException>(() => new BastionExteriorSocketBinding(Guid.Empty, "turret", face));
            Assert.Throws<ArgumentException>(() => new BastionExteriorSocketBinding(Guid.NewGuid(), " ", face));
        }
    }
}
