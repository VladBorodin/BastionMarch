using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class FirstMarchBatteryTests
    {
        [Test]
        public void RoleRegisterDistinguishesStationsAndFutureSystemsFromWorkingEquipment()
        {
            var game = GameModuleDefinitions.CreateCatalog();
            var b = FirstMarchBattery.Create();
            Assert.That(game.All.Count, Is.EqualTo(13));
            Assert.That(b.Catalog.All.Count, Is.EqualTo(23));
            Assert.That(game.TryGet(FirstMarchCatalog.HelmId, out _), Is.False);
            Assert.That(FirstMarchCatalog.Roles.Select(card => (int)card.Role),
                Is.EqualTo(Enumerable.Range(1, 25)));
            foreach (var card in FirstMarchCatalog.Roles)
            {
                if (card.Scope == FirstMarchScope.Planned)
                {
                    Assert.That(card.DefinitionId, Is.Null);
                    Assert.That(card.RequiredForMarch, Is.False);
                    continue;
                }
                var definition = b.Catalog.GetRequired(card.DefinitionId);
                if (card.Duty.HasValue)
                    Assert.That(definition.CrewRequirement.TryGetRequirement(card.Duty.Value, out _), Is.True);
                bool present = b.Hull.Modules.Any(m => m.Definition.Id == definition.Id);
                Assert.That(present, Is.EqualTo(card.Scope != FirstMarchScope.Connection), definition.Id);
            }
            Assert.That(FirstMarchCatalog.Roles.Where(r => r.RequiredForMarch).Select(r => r.Role),
                Is.EquivalentTo(new[] { FirstMarchRole.Headquarters, FirstMarchRole.Helm, FirstMarchRole.Generator,
                    FirstMarchRole.Drive, FirstMarchRole.Fuel, FirstMarchRole.Ventilation, FirstMarchRole.Shaft }));
        }

        [Test]
        public void FourDeckDraftHasAConnectedFootprintAndThreeIndependentTrackAttachments()
        {
            var b = FirstMarchBattery.Create();
            var hull = b.Hull;
            Assert.That((hull.Width, hull.DeckCount, hull.CompartmentCount, hull.ModuleCount),
                Is.EqualTo((16, 4, 50L, 23)));
            Assert.That(hull.CalculateDesignStatistics().OccupiedCellCount, Is.EqualTo(38));
            Assert.That(hull.CalculateDesignStatistics().TotalMassKg, Is.EqualTo(225000));
            Assert.That(b.Shaft.Definition.Size, Is.EqualTo(new GridSize(1, 4)));
            var tracks = hull.ExteriorAttachments.Where(a => a.Kind.IsRunningGear())
                .OrderBy(a => a.SocketBinding.Face.Cell.X).ToArray();
            Assert.That(tracks.Select(t => t.SocketBinding.ModuleId), Is.EqualTo(b.Drives.Select(d => d.Id)));
            Assert.That(tracks.SelectMany(t => t.MountingFaces.Select(f => f.Cell.X)), Is.EquivalentTo(
                Enumerable.Range(0, 6).Concat(Enumerable.Range(8, 3)).Concat(Enumerable.Range(12, 4))));
            Assert.That(tracks.All(t => t.ContactBounds.Single().MinDeck == -1.30m), Is.True);
            Assert.That(hull.ExteriorAttachmentCount, Is.EqualTo(4));
            foreach (var post in hull.Modules.Where(m => m != b.Shaft && m != b.Headquarters))
                Assert.That(hull.FindModuleRoute(b.Headquarters.Id, post.Id).IsSuccess, Is.True, post.Definition.Id);

            var domestic = HabitationPlan.Create(hull, insulated: true);
            Assert.That(domestic.Rooms.Count(room => room.Dedicated), Is.EqualTo(4));
            Assert.That(domestic.RoomAt(b.Fuel.Position), Is.Null);
            Assert.That(domestic.RoomAt(b.Shaft.Position), Is.Null);
            Assert.That(hull.BrigadeCount, Is.Zero);
            Assert.That(b.Assess().Design.CanApply, Is.True);
            Assert.That(b.Assess().CanMarch, Is.False);
        }

        [Test]
        public void RemovingEachFittingChangesOnlyTheCapabilitiesItSuppliesAndCanBeReversed()
        {
            var b = FirstMarchBattery.Create();
            var crew = new FirstMarchCrew(b);
            var ids = b.Hull.Brigades.Select(t => t.Id).ToArray();
            var required = FirstMarchCatalog.Roles.Where(r => r.RequiredForMarch && r.Role != FirstMarchRole.Drive)
                .Select(r => r.DefinitionId).ToArray();
            foreach (var m in b.Hull.Modules.OrderBy(m => m.Position.Deck).ThenBy(m => m.Position.X).ToArray())
            {
                var cell = new GridPosition(m.Position.X + m.Definition.Size.Width - 1, m.Position.Deck);
                Assert.That(b.TryRemove(cell), Is.True, m.Definition.Id);
                Assert.That(b.TryRemove(cell), Is.False);
                crew.Refresh();
                var missing = b.Assess();
                Assert.That(missing.CanMarch, Is.EqualTo(!required.Contains(m.Definition.Id)), m.Definition.Id);
                if (m.Definition.Id == ModuleDefinitionIds.TrackedMachineRoom)
                    Assert.That(missing.AvailableHorsePower, Is.EqualTo(2400m));
                if (m.Definition.Id == FirstMarchCatalog.RadioId)
                    Assert.That(missing.CanCommunicate, Is.False);
                if (m.Definition.Id == FirstMarchCatalog.ShaftId)
                    Assert.That(missing.Design.CanApply, Is.False);

                Assert.That(b.TryRestore(cell), Is.True);
                Assert.That(b.TryRestore(cell), Is.False);
                crew.AdvancePhase();
                var restored = b.Assess();
                Assert.That(restored.CanMarch && restored.Automatic && restored.CanCommunicate &&
                    restored.CanFire && restored.CanSustainFire, Is.True, m.Definition.Id);
                Assert.That(restored.AvailableHorsePower, Is.EqualTo(3600m));
                Assert.That(b.Hull.Brigades.Select(t => t.Id), Is.EquivalentTo(ids));
                Assert.That(b.Hull.ExteriorAttachmentCount, Is.EqualTo(4));
            }
        }

        [Test]
        public void ReinstallationDoesNotRepairDamageReopenDoorsRefillStockOrCloneFuel()
        {
            var b = FirstMarchBattery.Create();
            var gun = b.Gun.Position;
            var store = b.Store.Position;
            var tank = b.Fuel.Position;
            var door = new GridBoundarySegment(new GridPosition(14, 0), gun);
            Assert.That(b.Hull.TryGetPassageAtBoundary(door, out var passage), Is.True);
            passage.SetState(ModulePassageState.Blocked);
            Assert.That(b.Gun.TryGetWeaponMount("projectile", out var mount), Is.True);
            Assert.That(mount.Magazine.TryConsumeRounds(2), Is.True);
            Assert.That(b.Store.AmmoStorage.TryWithdrawFullPackages(b.Package.Id, 1), Is.True);
            Assert.That(b.Line.TryDamage(), Is.True);
            Assert.That(b.Line.TryApplyRepairWorkPhase(), Is.True);
            Assert.That(b.TryConsumeFuel(90), Is.True);
            b.Fuel.ApplyDamage(60);

            foreach (var cell in new[] { gun, store, tank }) Assert.That(b.TryRemove(cell), Is.True);
            Assert.That(b.Line, Is.Null);
            Assert.That(b.TryConsumeFuel(90), Is.False);
            foreach (var cell in new[] { store, tank, gun }) Assert.That(b.TryRestore(cell), Is.True);

            Assert.That(b.Hull.TryGetPassageAtBoundary(door, out var replacement), Is.True);
            Assert.That(replacement.State, Is.EqualTo(ModulePassageState.Blocked));
            Assert.That(b.Gun.TryGetWeaponMount("projectile", out var restored), Is.True);
            Assert.That(restored.Magazine.RemainingRounds, Is.EqualTo(6));
            Assert.That(b.Store.AmmoStorage.GetFullPackageCount(b.Package.Id), Is.EqualTo(1));
            Assert.That(b.Line.RemainingRepairWorkPhases, Is.EqualTo(1));
            Assert.That((b.Line.Definition.SourceModuleId, b.Line.Definition.DestinationModuleId),
                Is.EqualTo((b.Store.Id, b.Gun.Id)));
            Assert.That((b.FuelUnits, b.Fuel.CurrentDurability), Is.EqualTo((17910, 40)));
        }

        [Test]
        public void WorkshopAndFuelControlsRespectTurnOwnership()
        {
            var b = FirstMarchBattery.Create();
            _ = new BastionTurnSession(b.Hull, InitialBrigadeWorkProfiles.CreateCatalog());
            Assert.Throws<InvalidOperationException>(() => b.TryRemove(b.Gun.Position));
            Assert.Throws<InvalidOperationException>(() => b.TryRestore(b.Helm.Position));
            Assert.Throws<InvalidOperationException>(() => b.TryConsumeFuel(1));
            Assert.That((b.FuelUnits, b.Hull.ModuleCount, b.Hull.ExteriorAttachmentCount), Is.EqualTo((18000, 23, 4)));
        }
    }
}
