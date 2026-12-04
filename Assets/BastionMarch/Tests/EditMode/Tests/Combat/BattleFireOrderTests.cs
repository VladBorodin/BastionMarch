using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleFireOrderTests
    {
        private Bastion _bastion;
        private ModuleInstance _gun;
        private BattleParticipant _source;
        private BattleParticipant _target;
        private BastionBattleGridMapping _mapping;
        private BattleSession _battle;
        private BattleAimTarget _aim;
        private WeaponActionResourceRequest _resources;
        private static readonly BattlePosition Launch = new BattlePosition(13m, 4m);

        [SetUp]
        public void SetUp()
        {
            _bastion = new Bastion("Fire order source", 4, 1);
            var original = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var weapon = new WeaponMountFeatureDefinition("main", "test.weapon", WeaponDeliveryMode.DirectProjectile,
                2, 0, 0, 1, 1, 100, energySupplyMode: WeaponEnergySupplyMode.DirectGrid);
            var definition = new ModuleDefinition("test.fire.module", "test.fire.module", original.Category, original.Type,
                new GridSize(1, 1), original.MassKg, original.Cost, original.MaxDurability,
                original.DamagedDurabilityThreshold, original.CriticalDurabilityThreshold, 2, 2, 0,
                original.CrewRequirement, new IModuleFeatureDefinition[] { weapon });
            var placed = _bastion.TryInstallModule(definition, new GridPosition(1, 0));
            Assert.That(placed.IsSuccess, Is.True);
            _gun = placed.Module;
            _source = BattleParticipant.FromBastion(_bastion, Guid.NewGuid(), new BattlePosition(100m, 10m),
                new BattleGeometry(40m, 10m, BattleFacing.Right)).WithMovementLimits(new BattleMovementLimits(100m, 50m, 0m));
            _target = new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Target", new BattlePosition(300m, 20m),
                new BattleGeometry(20m, 10m, BattleFacing.Left)).WithMovementLimits(new BattleMovementLimits(100m, 50m, 0m));
            _mapping = new BastionBattleGridMapping(_source, 10m, 10m, default);
            _battle = Start(_source, _target);
            _aim = BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(3m, 4m));
            _resources = new WeaponActionResourceRequest(Guid.NewGuid(), _gun.Id, "main", brigadeId: Guid.NewGuid());
        }

        [Test]
        public void OrderPreservesResourceIdentityAndTargetIntention()
        {
            var order = Order();
            Assert.That(order.OrderId, Is.EqualTo(_resources.RequestId));
            Assert.That(order.Resources, Is.SameAs(_resources));
            Assert.That(order.Target, Is.SameAs(_aim));
            Assert.That(order.SourceParticipantId, Is.EqualTo(_source.Id));
            Assert.That(order.LocalLaunchPoint, Is.EqualTo(Launch));
        }

        [Test]
        public void ResolvesBothPointsAndWeaponDefinitionWithoutExecuting()
        {
            Assert.That(_gun.TryGetWeaponMount("main", out var mount), Is.True);
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var order = Order();
            var result = Assess(order);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Order, Is.SameAs(order));
            Assert.That(result.LaunchPosition, Is.EqualTo(new BattlePosition(93m, 14m)));
            Assert.That(result.ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(307m, 24m)));
            Assert.That(result.WeaponTypeId, Is.EqualTo("test.weapon"));
            Assert.That(result.DeliveryMode, Is.EqualTo(WeaponDeliveryMode.DirectProjectile));
            Assert.That(mount.RecordedShotCount, Is.Zero);
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
        }

        [Test]
        public void LaterPhaseRebindsSourceAndTargetAfterMovement()
        {
            var order = Order(phase: 2);
            Assert.That(_battle.TryResolveMovementPhase(_battle.CurrentTime, new[]
            {
                new BattleMoveRequest(_source.Id, 10m), new BattleMoveRequest(_target.Id, 20m)
            }).IsSuccess, Is.True);
            var result = Assess(order);
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.LaunchPosition, Is.EqualTo(new BattlePosition(103m, 14m)));
            Assert.That(result.ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(287m, 24m)));
            Assert.That(_mapping.Participant, Is.SameAs(_source));
            Assert.That(order.Target.Point, Is.EqualTo(new BattlePosition(3m, 4m)));
        }

        [Test]
        public void FixedPointDoesNotMoveWithParticipants()
        {
            var point = new BattlePosition(250m, 5m);
            var order = Order(phase: 2, aim: BattleAimTarget.AtWorldPoint(point));
            Assert.That(_battle.TryResolveMovementPhase(_battle.CurrentTime,
                new[] { new BattleMoveRequest(_target.Id, 10m) }).IsSuccess, Is.True);
            Assert.That(Assess(order).ResolvedAim.BattlePoint, Is.EqualTo(point));
        }

        [Test]
        public void AreaIsPreservedWithoutInventingACenterPoint()
        {
            var area = new BattleBounds(new BattlePosition(200m, 0m), new BattlePosition(220m, 5m));
            var result = Assess(Order(aim: BattleAimTarget.AtWorldArea(area)));
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.ResolvedAim.BattleArea.Value.Min, Is.EqualTo(area.Min));
            Assert.That(result.ResolvedAim.BattleArea.Value.Max, Is.EqualTo(area.Max));
            Assert.That(result.ResolvedAim.BattlePoint, Is.Null);
        }

        [Test]
        public void AssessmentKeepsResolvedCoordinatesAfterSubsequentMovement()
        {
            var result = Assess(Order());
            Assert.That(_battle.TryResolveMovementPhase(_battle.CurrentTime, new[]
            {
                new BattleMoveRequest(_source.Id, 10m), new BattleMoveRequest(_target.Id, 20m)
            }).IsSuccess, Is.True);
            Assert.That(result.LaunchPosition, Is.EqualTo(new BattlePosition(93m, 14m)));
            Assert.That(result.ResolvedAim.BattlePoint, Is.EqualTo(new BattlePosition(307m, 24m)));
        }

        [Test]
        public void LeftFacingSourceMirrorsLocalLaunchPoint()
        {
            var source = BattleParticipant.FromBastion(_bastion, _source.SideId, _source.Position,
                new BattleGeometry(40m, 10m, BattleFacing.Left));
            _battle = Start(source, _target);
            _mapping = new BastionBattleGridMapping(source, 10m, 10m, default);
            Assert.That(Assess(Order()).LaunchPosition, Is.EqualTo(new BattlePosition(107m, 14m)));
        }

        [TestCase(2, 1)]
        [TestCase(1, 2)]
        public void DifferentTurnOrPhaseIsRejected(int turn, int phase)
        {
            Reject(Order(turn: turn, phase: phase), BattleFireOrderFailureReason.WrongPhase);
        }

        [Test]
        public void PlanningDoesNotResolveFireOrder()
        {
            _battle = new BattleSession(new BattleSpace(new[] { _source, _target }));
            Reject(Order(), BattleFireOrderFailureReason.WrongPhase);
        }

        [Test]
        public void MissingSourceIsRejected()
        {
            Reject(Order(sourceId: Guid.NewGuid()), BattleFireOrderFailureReason.SourceParticipantNotFound);
        }

        [Test]
        public void StandaloneSourceHasNoBastionWeaponGrid()
        {
            Reject(Order(sourceId: _target.Id), BattleFireOrderFailureReason.SourceNotBastion);
        }

        [Test]
        public void SourceWithoutGeometryIsRejected()
        {
            _battle = Start(BattleParticipant.FromBastion(_bastion, _source.SideId, _source.Position), _target);
            Reject(Order(), BattleFireOrderFailureReason.SourceGeometryMissing);
        }

        [Test]
        public void MappingFromDifferentBastionIsRejected()
        {
            var other = BattleParticipant.FromBastion(new Bastion("Other", 4, 1), _source.SideId, default,
                new BattleGeometry(40m, 10m, BattleFacing.Right));
            _mapping = new BastionBattleGridMapping(other, 10m, 10m, default);
            Reject(Order(), BattleFireOrderFailureReason.SourceMappingMismatch);
        }

        [Test]
        public void GridThatNoLongerFitsCurrentGeometryIsRejected()
        {
            var smaller = BattleParticipant.FromBastion(_bastion, _source.SideId, _source.Position,
                new BattleGeometry(20m, 10m, BattleFacing.Right));
            _battle = Start(smaller, _target);
            Reject(Order(), BattleFireOrderFailureReason.SourceMappingInvalid);
        }

        [Test]
        public void MissingModuleIsRejected()
        {
            _resources = new WeaponActionResourceRequest(Guid.NewGuid(), Guid.NewGuid(), "main");
            Reject(Order(), BattleFireOrderFailureReason.SourceModuleNotFound);
        }

        [Test]
        public void MissingMountIsRejected()
        {
            _resources = new WeaponActionResourceRequest(Guid.NewGuid(), _gun.Id, "missing");
            Reject(Order(), BattleFireOrderFailureReason.MountNotFound);
        }

        [Test]
        public void PointInsideHullButOutsideFiringModuleIsRejected()
        {
            Reject(Order(launch: new BattlePosition(25m, 4m)), BattleFireOrderFailureReason.LaunchPointOutsideModule);
        }

        [Test]
        public void ModuleBoundaryPointIsAllowed()
        {
            Assert.That(Assess(Order(launch: new BattlePosition(20m, 10m))).IsSuccess, Is.True);
        }

        [Test]
        public void CoordinateOverflowIsRejectedWithoutThrowing()
        {
            var high = BattleParticipant.FromBastion(_bastion, _source.SideId, new BattlePosition(100m, decimal.MaxValue),
                _source.Geometry);
            _battle = Start(high, _target);
            Reject(Order(), BattleFireOrderFailureReason.CoordinateOverflow);
        }

        [Test]
        public void UnresolvedTargetPreservesDetailedFailure()
        {
            var order = Order(aim: BattleAimTarget.AtParticipant(Guid.NewGuid(), default));
            var result = Reject(order, BattleFireOrderFailureReason.TargetUnresolved);
            Assert.That(result.ResolvedAim.FailureReason, Is.EqualTo(BattleAimFailureReason.ParticipantNotFound));
        }

        [Test]
        public void TargetOutsideEnvelopePreservesDetailedFailure()
        {
            var result = Reject(Order(aim: BattleAimTarget.AtParticipant(_target.Id, new BattlePosition(21m, 2m))),
                BattleFireOrderFailureReason.TargetUnresolved);
            Assert.That(result.ResolvedAim.FailureReason, Is.EqualTo(BattleAimFailureReason.PointOutsideEnvelope));
        }

        [Test]
        public void InvalidOrderArgumentsAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new BattleFireOrder(Guid.Empty, _resources, _aim, 1, 1, Launch));
            Assert.Throws<ArgumentNullException>(() => new BattleFireOrder(_source.Id, null, _aim, 1, 1, Launch));
            Assert.Throws<ArgumentNullException>(() => new BattleFireOrder(_source.Id, _resources, null, 1, 1, Launch));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleFireOrder(_source.Id, _resources, _aim, 0, 1, Launch));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BattleFireOrder(_source.Id, _resources, _aim, 1, 0, Launch));
        }

        private static BattleSession Start(params BattleParticipant[] participants)
        {
            var battle = new BattleSession(new BattleSpace(participants));
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime).IsSuccess, Is.True);
            return battle;
        }

        private BattleFireOrder Order(int turn = 1, int phase = 1, BattleAimTarget aim = null,
            Guid? sourceId = null, BattlePosition? launch = null)
        {
            return new BattleFireOrder(sourceId ?? _source.Id, _resources, aim ?? _aim, turn, phase, launch ?? Launch);
        }

        private BattleFireOrderAssessment Assess(BattleFireOrder order)
        {
            return BattleFireOrderAssessor.Assess(_battle.Space, _battle.CurrentTime, order, _mapping);
        }

        private BattleFireOrderAssessment Reject(BattleFireOrder order, BattleFireOrderFailureReason reason)
        {
            var time = _battle.CurrentTime;
            var space = _battle.Space;
            var result = Assess(order);
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(reason));
            Assert.That(result.LaunchPosition, Is.Null);
            Assert.That(result.Order, Is.SameAs(order));
            Assert.That(_battle.CurrentTime, Is.SameAs(time));
            Assert.That(_battle.Space, Is.SameAs(space));
            return result;
        }
    }
}
