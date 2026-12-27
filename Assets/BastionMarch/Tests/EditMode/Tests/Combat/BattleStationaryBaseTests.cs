using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleStationaryBaseTests
    {
        [Test]
        public void BaseUsesExistingGridIdentityAndExplicitGeometryWithoutPropulsion()
        {
            var structure = new Bastion("Battery base", 4, 2);
            var position = new BattlePosition(100m, 1m);
            var geometry = new BattleGeometry(40m, 20m, BattleFacing.Left);
            var side = Guid.NewGuid();
            var station = BattleParticipant.FromStationaryBase(structure, side, position, geometry);

            Assert.That(station.Kind, Is.EqualTo(BattleParticipantKind.StationaryBase));
            Assert.That(station.Id, Is.EqualTo(structure.Id));
            Assert.That(station.SideId, Is.EqualTo(side));
            Assert.That(station.Bastion, Is.SameAs(structure));
            Assert.That(station.Position, Is.EqualTo(position));
            Assert.That(station.Geometry, Is.SameAs(geometry));
            Assert.That(station.MovementLimits.MaxForward, Is.Zero);
            Assert.That(station.MovementLimits.MaxReverse, Is.Zero);
            Assert.That(station.MovementLimits.MaxVertical, Is.Zero);

            var mapping = new BastionBattleGridMapping(station, 10m, 10m, default);
            var cell = mapping.GetCellLocalBounds(new GridPosition(1, 1));
            Assert.That(cell.Min, Is.EqualTo(new BattlePosition(10m, 10m)));
            Assert.That(cell.Max, Is.EqualTo(new BattlePosition(20m, 20m)));
            Assert.That(station.ToBattlePosition(cell.Min), Is.EqualTo(new BattlePosition(110m, 11m)));
            Assert.Throws<ArgumentNullException>(() => BattleParticipant.FromStationaryBase(null, side, position, geometry));
            Assert.Throws<ArgumentNullException>(() => BattleParticipant.FromStationaryBase(structure, side, position, null));
        }

        [Test]
        public void ExistingParticipantFactoriesRetainTheirRoleAndMovementLimits()
        {
            Guid owner = Guid.NewGuid();
            var geometry = new BattleGeometry(20m, 10m, BattleFacing.Right);
            var bastion = BattleParticipant.FromBastion(new Bastion("Mobile", 2, 1), owner, default, geometry);
            var external = new BattleParticipant(Guid.NewGuid(), owner, "External", new BattlePosition(80m, 0m), geometry);
            var limits = new BattleMovementLimits(5m, 2m, 1m);

            Assert.That(bastion.Kind, Is.EqualTo(BattleParticipantKind.MobileBastion));
            Assert.That(bastion.WithMovementLimits(limits).Kind, Is.EqualTo(BattleParticipantKind.MobileBastion));
            Assert.That(bastion.WithMovementLimits(limits).MovementLimits, Is.SameAs(limits));
            Assert.That(external.WithMovementLimits(limits).Kind, Is.EqualTo(BattleParticipantKind.ExternalObject));
            Assert.That(BattleParticipant.FromBastion(new Bastion("Unconfigured", 2, 1), owner, default).Kind,
                Is.EqualTo(BattleParticipantKind.MobileBastion));
        }

        [TestCase(1, 0, 0)]
        [TestCase(0, 1, 0)]
        [TestCase(0, 0, 1)]
        public void BaseCannotAcquireAnyNonzeroMovementLimit(int forward, int reverse, int vertical)
        {
            var station = Base();
            Assert.Throws<InvalidOperationException>(() => station.WithMovementLimits(
                new BattleMovementLimits(forward, reverse, vertical)));
            var copied = station.WithMovementLimits(new BattleMovementLimits(0m, 0m, 0m));
            Assert.That(copied.Kind, Is.EqualTo(BattleParticipantKind.StationaryBase));
            Assert.That(copied.Bastion, Is.SameAs(station.Bastion));
        }

        [TestCase(1, 0)]
        [TestCase(-1, 0)]
        [TestCase(0, 1)]
        [TestCase(0, -1)]
        public void InvalidBaseMovementRejectsWholeSpatialBatchWithoutAdvancingTime(int longitudinal, int vertical)
        {
            var station = Base();
            var mobile = new BattleParticipant(Guid.NewGuid(), station.SideId, "External",
                new BattlePosition(20m, 0m), new BattleGeometry(3m, 2m, BattleFacing.Right))
                .WithMovementLimits(new BattleMovementLimits(20m, 20m, 0m));
            var space = new BattleSpace(new[] { station, mobile });
            var session = new BattleSession(space);
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            var time = session.CurrentTime;
            var result = session.TryResolveMovementPhase(time, new[]
                { new BattleMoveRequest(mobile.Id, 5m), new BattleMoveRequest(station.Id, longitudinal, vertical) });

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.MovementLimitExceeded));
            Assert.That(result.FailedParticipantId, Is.EqualTo(station.Id));
            Assert.That(session.Space, Is.SameAs(space));
            Assert.That(session.CurrentTime, Is.SameAs(time));
            Assert.That(session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(mobile.Id, 5m) }).IsSuccess, Is.True);
            Assert.That(session.Space.TryGetParticipant(station.Id, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(station));
            Assert.That(session.Space.TryGetParticipant(mobile.Id, out var moved), Is.True);
            Assert.That(moved.Position, Is.EqualTo(new BattlePosition(25m, 0m)));
            Assert.That(moved.Kind, Is.EqualTo(BattleParticipantKind.ExternalObject));
        }

        [Test]
        public void BaseParticipatesInCommonClockAndLocalGridSessionWithoutMoving()
        {
            var station = Base();
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.StandardRepairBay);
            var installation = station.Bastion.TryInstallModule(definition, new GridPosition(0, 0));
            Assert.That(installation.IsSuccess, Is.True);
            var coordinator = new BattleTurnCoordinator(new BattleSpace(new[] { station }),
                InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            Assert.That(coordinator.TryGetLocalSession(station.Id, out var local), Is.True);
            Assert.That(local.Bastion, Is.SameAs(station.Bastion));
            Assert.That(coordinator.TryConfirmPlanning(coordinator.CurrentTime, out _), Is.True);
            var time = coordinator.CurrentTime;
            var rejected = coordinator.TryResolvePhase(time, new[] { new BattleMoveRequest(station.Id, 1m) });
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.FailureReason, Is.EqualTo(BattleMovementFailureReason.MovementLimitExceeded));
            Assert.That(coordinator.CurrentTime, Is.SameAs(time));
            Assert.That(coordinator.TryResolvePhase(time, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
            Assert.That(coordinator.Space.TryGetParticipant(station.Id, out var current), Is.True);
            Assert.That(current.Position, Is.EqualTo(station.Position));
            Assert.That(current.Kind, Is.EqualTo(BattleParticipantKind.StationaryBase));
            Assert.That(coordinator.TryGetLocalSession(station.Id, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(local));
        }

        private static BattleParticipant Base() => BattleParticipant.FromStationaryBase(
            new Bastion("Stationary", 4, 3), Guid.NewGuid(), new BattlePosition(100m, 0m),
            new BattleGeometry(40m, 30m, BattleFacing.Right));
    }
}
