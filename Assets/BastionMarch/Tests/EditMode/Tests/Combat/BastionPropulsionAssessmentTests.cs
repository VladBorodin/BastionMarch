using System;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BastionPropulsionAssessmentTests
    {
        private static BrigadeWorkProfileCatalog Profiles() => InitialBrigadeWorkProfiles.CreateCatalog();

        [Test]
        public void NoEngineMeansNoPropulsion()
        {
            var assessment = BastionPropulsionAssessment.Calculate(new Bastion("Empty", 4, 1), Profiles());
            Assert.That(assessment.InstalledHorsePower, Is.Zero);
            Assert.That(assessment.AvailableHorsePower, Is.Zero);
            Assert.That(assessment.MovementRatio, Is.Zero);
            Assert.That(assessment.CanMove, Is.False);
        }

        [TestCase(0, 1200)]
        [TestCase(40, 900)]
        [TestCase(75, 480)]
        [TestCase(100, 0)]
        public void TechnicalDamageChangesAvailablePropulsion(int damage, int expected)
        {
            var bastion = new Bastion("Engine", 4, 1);
            var engine = InstallEngine(bastion, 0, 1);
            if (damage > 0)
                engine.ApplyDamage(damage);

            var assessment = BastionPropulsionAssessment.Calculate(bastion, Profiles());
            Assert.That(assessment.InstalledHorsePower, Is.EqualTo(1200));
            Assert.That(assessment.AvailableHorsePower, Is.EqualTo((decimal)expected));
            Assert.That(assessment.MovementRatio, Is.EqualTo(expected / 1200m));
            Assert.That(assessment.CanMove, Is.EqualTo(expected > 0));
        }

        [TestCase(ModulePowerMode.Offline)]
        [TestCase(ModulePowerMode.Standby)]
        public void InactiveEngineDoesNotProducePropulsion(ModulePowerMode mode)
        {
            var bastion = new Bastion("Power", 4, 1);
            var engine = InstallEngine(bastion, 0, 1);
            engine.SetPowerMode(mode);
            Assert.That(BastionPropulsionAssessment.Calculate(bastion, Profiles()).CanMove, Is.False);
        }

        [Test]
        public void OccupiedEngineDoesNotContribute()
        {
            var bastion = new Bastion("Occupied", 4, 1);
            var engine = InstallEngine(bastion, 0, 1);
            engine.SetControlState(ModuleControlState.Occupied);
            Assert.That(BastionPropulsionAssessment.Calculate(bastion, Profiles()).AvailableHorsePower, Is.Zero);
        }

        [Test]
        public void UnstaffedEngineDoesNotContribute()
        {
            var bastion = new Bastion("Empty engine", 4, 1);
            InstallEngine(bastion, 0, 1, staffed: false);
            Assert.That(BastionPropulsionAssessment.Calculate(bastion, Profiles()).AvailableHorsePower, Is.Zero);
        }

        [Test]
        public void CombinedEnginesPreserveInstalledPowerWhenOneFails()
        {
            var bastion = new Bastion("Two engines", 4, 1);
            InstallEngine(bastion, 0, 1);
            var second = InstallEngine(bastion, 1, 2);
            second.ApplyDamage(100);
            var assessment = BastionPropulsionAssessment.Calculate(bastion, Profiles());
            Assert.That(assessment.InstalledHorsePower, Is.EqualTo(2400));
            Assert.That(assessment.AvailableHorsePower, Is.EqualTo(1200m));
            Assert.That(assessment.MovementRatio, Is.EqualTo(0.5m));
        }

        [Test]
        public void HighEfficiencyDoesNotExceedScenarioLimit()
        {
            var bastion = new Bastion("Veterans", 4, 1);
            InstallEngine(bastion, 0, 1, experience: 100);
            var assessment = BastionPropulsionAssessment.Calculate(bastion, Profiles());
            Assert.That(assessment.AvailableHorsePower, Is.EqualTo(1440m));
            Assert.That(assessment.MovementRatio, Is.EqualTo(1m));
        }

        [Test]
        public void DamagedEngineReducesMovementLimitAndAllowsRetry()
        {
            var bastion = new Bastion("Moving", 4, 1);
            var engine = InstallEngine(bastion, 0, 1);
            var participant = Participant(bastion);
            var session = Start(participant);
            var initial = session.Space;
            var time = session.CurrentTime;
            engine.ApplyDamage(40);

            var rejected = session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(participant.Id, 76m) });
            Assert.That(rejected.FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionLimitExceeded));
            Assert.That(session.Space, Is.SameAs(initial));
            Assert.That(session.CurrentTime, Is.SameAs(time));

            var accepted = session.TryResolveMovementPhase(time, new[] { new BattleMoveRequest(participant.Id, 75m) });
            Assert.That(accepted.IsSuccess, Is.True);
            Assert.That(session.Space.Participants[0].Position.X, Is.EqualTo(75m));
            Assert.That(session.CurrentTime.CurrentActionPhase, Is.EqualTo(2));
        }

        [Test]
        public void NoPropulsionRejectsWholeBatchWithoutMovingOtherParticipants()
        {
            var bastion = new Bastion("Immobile", 4, 1);
            var first = Participant(bastion);
            var other = Standalone();
            var session = Start(first, other);
            var initial = session.Space;
            var time = session.CurrentTime;
            var result = session.TryResolveMovementPhase(time, new[]
            {
                new BattleMoveRequest(other.Id, 10m), new BattleMoveRequest(first.Id, 10m)
            });
            Assert.That(result.FailureReason, Is.EqualTo(BattleMovementFailureReason.PropulsionUnavailable));
            Assert.That(result.FailedParticipantId, Is.EqualTo(first.Id));
            Assert.That(session.Space, Is.SameAs(initial));
            Assert.That(session.CurrentTime, Is.SameAs(time));
        }

        [Test]
        public void StandaloneUnitStillUsesItsOwnConfiguredMovementLimits()
        {
            var unit = Standalone();
            var session = Start(unit);
            var result = session.TryResolveMovementPhase(session.CurrentTime, new[] { new BattleMoveRequest(unit.Id, -20m) });
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(session.Space.Participants[0].Position.X, Is.EqualTo(520m));
        }

        [Test]
        public void AssessmentDoesNotChangeModuleOrCrewState()
        {
            var bastion = new Bastion("Read only", 4, 1);
            var engine = InstallEngine(bastion, 0, 1);
            BastionPropulsionAssessment.Calculate(bastion, Profiles());
            Assert.That(engine.CurrentDurability, Is.EqualTo(100));
            Assert.That(engine.EffectivePowerMode, Is.EqualTo(ModulePowerMode.Active));
            Assert.That(engine.WorkingBrigadeIds.Count, Is.EqualTo(1));
        }

        [Test]
        public void NullArgumentsAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => BastionPropulsionAssessment.Calculate(null, Profiles()));
            Assert.Throws<ArgumentNullException>(() => BastionPropulsionAssessment.Calculate(new Bastion("Test", 4, 1), null));
        }

        private static ModuleInstance InstallEngine(Bastion bastion, int x, int brigadeNumber, bool staffed = true, int experience = 50)
        {
            var definition = InitialModuleDefinitions.CreateCatalog().GetRequired(ModuleDefinitionIds.SmallMachineRoom);
            var placed = bastion.TryInstallModule(definition, new GridPosition(x, 0));
            Assert.That(placed.IsSuccess, Is.True);
            var module = placed.Module;
            module.SetPowerMode(ModulePowerMode.Active);

            if (staffed)
            {
                var brigade = new Brigade(brigadeNumber, BrigadeType.Mechanic, 3, 3, experience: experience);
                Assert.That(bastion.TryAddBrigade(brigade), Is.True);
                Assert.That(bastion.TryDeployBrigadeToModule(brigade.Id, module.Id).IsSuccess, Is.True);
                Assert.That(bastion.TryStartBrigadeWork(brigade.Id).IsSuccess, Is.True);
            }

            return module;
        }

        private static BattleParticipant Participant(Bastion bastion)
        {
            return BattleParticipant.FromBastion(bastion, Guid.NewGuid(), default, new BattleGeometry(40m, 10m, BattleFacing.Right))
                .WithMovementLimits(new BattleMovementLimits(100m, 40m, 0m));
        }

        private static BattleParticipant Standalone()
        {
            return new BattleParticipant(Guid.NewGuid(), Guid.NewGuid(), "Vehicle", new BattlePosition(500m, 0m),
                new BattleGeometry(5m, 2m, BattleFacing.Left)).WithMovementLimits(new BattleMovementLimits(50m, 20m, 0m));
        }

        private static BattleSession Start(params BattleParticipant[] participants)
        {
            var session = new BattleSession(new BattleSpace(participants), propulsionProfiles: Profiles());
            Assert.That(session.TryConfirmPlanning(session.CurrentTime).IsSuccess, Is.True);
            return session;
        }
    }
}
