using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Turns;
using BastionMarch.Simulation.Turns.Planning;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class WeaponPreparationSessionTests
    {
        [Test]
        public void PlanRegistersOrderAndReservationWithoutMutation()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);

            WeaponPreparationPlanningResult result =
                session.TryPlanWeaponPreparation(
                    setup.Brigade.Id,
                    setup.Module.Id,
                    "main",
                    1);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Order.BrigadeId,
                Is.EqualTo(setup.Brigade.Id));
            Assert.That(result.Order.ModuleId,
                Is.EqualTo(setup.Module.Id));
            Assert.That(result.Order.MountKey, Is.EqualTo("main"));

            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(session.Draft.ReservationCount, Is.EqualTo(1));
            Assert.That(session.Draft.Orders[0],
                Is.SameAs(result.Order));

            var reservation = session.Draft.PhaseReservations[0];

            Assert.That(reservation.OrderId,
                Is.EqualTo(result.Order.OrderId));
            Assert.That(reservation.ActionPhase, Is.EqualTo(1));
            Assert.That(reservation.BrigadeId,
                Is.EqualTo(setup.Brigade.Id));

            Assert.That(GetMount(setup.Module).Stage,
                Is.EqualTo(WeaponMountStage.Idle));

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
        }

        [Test]
        public void TargetedPlanAndCancellationKeepTheMountStateAndOtherReservationUntouched()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);
            var target = BattleAimTarget.AtWorldPoint(new BattlePosition(50m, 4m));
            var first = session.TryPlanWeaponPreparation(setup.Brigade.Id, setup.Module.Id, "main", 1, target);
            var second = session.TryPlanWeaponPreparation(setup.Brigade.Id, setup.Module.Id, "main", 2, target);
            Assert.That(first.IsSuccess, Is.True);
            Assert.That(second.IsSuccess, Is.True);
            Assert.That(first.Order.Target, Is.SameAs(target));
            Assert.That(GetMount(setup.Module).BoundAimTarget, Is.Null);
            Assert.That(session.TryCancelWeaponWork(first.Order.OrderId), Is.True);
            Assert.That(session.TryCancelWeaponWork(first.Order.OrderId), Is.False);
            Assert.That(session.Draft.Orders.Single(), Is.SameAs(second.Order));
            Assert.That(session.Draft.PhaseReservations.Single().ActionPhase, Is.EqualTo(2));
            Assert.That(GetMount(setup.Module).Stage, Is.EqualTo(WeaponMountStage.Idle));

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.TryCancelWeaponWork(second.Order.OrderId), Is.False);
            session.ResolveCurrentPhase();
            Assert.That(GetMount(setup.Module).BoundAimTarget, Is.Null);
            session.ResolveCurrentPhase();
            Assert.That(GetMount(setup.Module).BoundAimTarget, Is.SameAs(target));
        }

        [Test]
        public void SameBrigadeCannotReserveSamePhaseTwice()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            var duplicate = session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1);

            Assert.That(duplicate.FailureReason,
                Is.EqualTo(
                    WeaponPreparationPlanningFailureReason.BrigadePhaseReserved));

            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(session.Draft.ReservationCount, Is.EqualTo(1));
        }

        [Test]
        public void MissingMountOrModuleDoesNotChangeDraft()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);

            var missingMount = session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "missing", 1);

            Assert.That(missingMount.FailureReason,
                Is.EqualTo(
                    WeaponPreparationPlanningFailureReason.WeaponPreparationRejected));

            Assert.That(missingMount.DomainFailureReason,
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.WeaponMountNotFound));

            var missingModule = session.TryPlanWeaponPreparation(
                setup.Brigade.Id, Guid.NewGuid(), "main", 1);

            Assert.That(missingModule.DomainFailureReason,
                Is.EqualTo(
                    WeaponMountPreparationFailureReason.ModuleNotFound));

            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.ReservationCount, Is.Zero);
        }

        [Test]
        public void PlanningStageAndParticipantAreValidated()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);

            var wrongPhase = session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 3);

            Assert.That(wrongPhase.FailureReason,
                Is.EqualTo(
                    WeaponPreparationPlanningFailureReason.ActionPhaseOutOfRange));

            var unknownBrigade = session.TryPlanWeaponPreparation(
                Guid.NewGuid(), setup.Module.Id, "main", 1);

            Assert.That(unknownBrigade.FailureReason,
                Is.EqualTo(
                    WeaponPreparationPlanningFailureReason.BrigadeNotParticipant));

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var afterConfirmation = session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1);

            Assert.That(afterConfirmation.FailureReason,
                Is.EqualTo(
                    WeaponPreparationPlanningFailureReason.PlanningNotActive));

            Assert.That(session.Draft.OrderCount, Is.Zero);
        }

        [Test]
        public void UnderstaffedCrewCanPlanPreparation()
        {
            var setup = CreateSetup(personnel: 3);
            var session = CreateSession(setup.Bastion);

            var result = session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(GetMount(setup.Module).Stage, Is.EqualTo(WeaponMountStage.Idle));
        }

        [Test]
        public void SessionExecutesPreparationAcrossTurns()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 2)
                .IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var phase1 = session.ResolveCurrentPhase();
            Assert.That(phase1.CommittedOrderCount, Is.EqualTo(1));

            var phase2 = session.ResolveCurrentPhase();
            Assert.That(phase2.CommittedOrderCount, Is.EqualTo(1));

            WeaponMountState mount = GetMount(setup.Module);

            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Aiming));
            Assert.That(mount.PreparationProgress, Is.EqualTo(2));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var phase3 = session.ResolveCurrentPhase();

            Assert.That(phase3.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.ReadyToFire));
            Assert.That(session.Cycle.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void CompetingBrigadesAreRejectedDuringResolution()
        {
            var setup = CreateSetup(secondBrigade: true);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Second.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var result = session.ResolveCurrentPhase();

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(result.RejectedOrderCount, Is.EqualTo(2));
            Assert.That(result.OrderEntries.All(entry =>
                entry.WeaponPreparationFailureReason ==
                    WeaponMountPreparationFailureReason.MountContested),
                Is.True);

            Assert.That(GetMount(setup.Module).Stage,
                Is.EqualTo(WeaponMountStage.Idle));
        }

        [Test]
        public void UnderstaffedCrewProducesFractionalPreparationProgress()
        {
            var setup = CreateSetup(personnel: 3);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 2).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var mount = GetMount(setup.Module);

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.PreparationProgress, Is.Zero);
            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.6m));

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.PreparationProgress, Is.EqualTo(1));
            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.2m));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Preparing));
        }

        [Test]
        public void FractionalPreparationProgressSurvivesTurnBoundary()
        {
            var setup = CreateSetup(personnel: 3);
            var session = CreateSession(setup.Bastion);
            var mount = GetMount(setup.Module);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            session.ResolveCurrentPhase();
            session.ResolveCurrentPhase();

            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.6m));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            Assert.That(mount.PreparationProgress, Is.EqualTo(1));
            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.2m));
        }

        [Test]
        public void CasualtiesAfterPlanningReduceActualPreparationWork()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            setup.Brigade.ApplyCasualties(3);

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            var mount = GetMount(setup.Module);

            Assert.That(mount.PreparationProgress, Is.Zero);
            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.6m));
            Assert.That(setup.Brigade.CurrentPersonnel, Is.EqualTo(3));
        }

        [Test]
        public void VeteranCrewAcceleratesPreparation()
        {
            var setup = CreateSetup();
            setup.Brigade.GainExperience(50);

            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            var mount = GetMount(setup.Module);

            Assert.That(mount.PreparationProgress, Is.EqualTo(1));
            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.2m));
        }

        [Test]
        public void ZeroAffinityCrewStillProducesMinimumWork()
        {
            var setup = CreateSetup();

            var profile = new BrigadeWorkProfile(
                BrigadeType.Gunner, 0, Array.Empty<WorkAffinityDefinition>());

            var profiles = new BrigadeWorkProfileCatalog(new[] { profile });

            var session = new BastionTurnSession(setup.Bastion, profiles);

            Assert.That(session.TryPlanWeaponPreparation(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            var mount = GetMount(setup.Module);

            Assert.That(mount.PreparationProgress, Is.Zero);
            Assert.That(mount.PreparationWorkFraction, Is.EqualTo(0.01m));
            Assert.That(mount.Stage, Is.EqualTo(WeaponMountStage.Preparing));
        }

        private static BastionTurnSession CreateSession(Bastion bastion)
        {
            return new BastionTurnSession(
                bastion,
                InitialBrigadeWorkProfiles.CreateCatalog());
        }

        private static WeaponMountState GetMount(ModuleInstance module)
        {
            Assert.That(module.TryGetWeaponMount("main", out var state),
                Is.True);

            return state;
        }

        private static (
            Bastion Bastion,
            ModuleInstance Module,
            Brigade Brigade,
            Brigade Second)
            CreateSetup(int personnel = 6, bool secondBrigade = false)
        {
            ModuleDefinition source =
                InitialModuleDefinitions.CreateCatalog()
                    .GetRequired(ModuleDefinitionIds.SmallMachineRoom);

            var mount = new WeaponMountFeatureDefinition(
                mountKey: "main",
                weaponTypeId: "weapon.test",
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 5,
                preparationPhases: 2,
                aimingPhases: 1,
                reloadPhases: 2,
                cooldownPhases: 1,
                energyPerShot: 0);

            var definition = new ModuleDefinition(
                id: "module.test-armed",
                nameLocalizationKey: "module.test-armed",
                category: source.Category,
                type: source.Type,
                size: source.Size,
                massKg: source.MassKg,
                cost: source.Cost,
                maxDurability: source.MaxDurability,
                damagedDurabilityThreshold:
                    source.DamagedDurabilityThreshold,
                criticalDurabilityThreshold:
                    source.CriticalDurabilityThreshold,
                idlePowerConsumption: source.IdlePowerConsumption,
                activePowerConsumption: source.ActivePowerConsumption,
                heatGeneration: source.HeatGeneration,
                crewRequirement: new CrewRequirement(new[]
                {
                    new ModuleWorkRequirement(WorkType.Mechanical, 2, 3, 12)
                }),
                features: new IModuleFeatureDefinition[] { mount });

            var bastion = new Bastion("weapon-session-test", 2, 1);

            ModulePlacementResult placement =
                bastion.TryInstallModule(
                    definition, new GridPosition(0, 0));

            Assert.That(placement.IsSuccess, Is.True);

            var brigade = new Brigade(1, BrigadeType.Gunner, personnel, 6, experience: 50);

            Assert.That(bastion.TryAddBrigade(brigade), Is.True);

            Assert.That(bastion.TryDeployBrigadeToModule(
                brigade.Id, placement.Module.Id).IsSuccess,
                Is.True);

            Brigade second = null;

            if (secondBrigade)
            {
                second = new Brigade(2, BrigadeType.Gunner, 6, 6, experience: 50);

                Assert.That(bastion.TryAddBrigade(second), Is.True);

                Assert.That(bastion.TryDeployBrigadeToModule(
                    second.Id, placement.Module.Id).IsSuccess,
                    Is.True);
            }

            return (bastion, placement.Module, brigade, second);
        }
    }
}
