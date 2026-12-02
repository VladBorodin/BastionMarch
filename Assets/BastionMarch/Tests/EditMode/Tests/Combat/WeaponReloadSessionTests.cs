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
    public sealed class WeaponReloadSessionTests
    {
        [Test]
        public void PlanRegistersOrderAndReservationWithoutMutation()
        {
            var setup = CreateSetup();
            WeaponMountState mount = RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            WeaponReloadPlanningResult result =
                session.TryPlanWeaponReload(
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

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(2));
            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));
        }

        [Test]
        public void MissingMountOrModuleDoesNotChangeDraft()
        {
            var setup = CreateSetup();
            RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            var missingModule = session.TryPlanWeaponReload(
                setup.Brigade.Id, Guid.Empty, "main", 1);

            Assert.That(missingModule.DomainFailureReason,
                Is.EqualTo(
                    WeaponMountReloadFailureReason.ModuleNotFound));

            var missingMount = session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "missing", 1);

            Assert.That(missingMount.DomainFailureReason,
                Is.EqualTo(
                    WeaponMountReloadFailureReason.WeaponMountNotFound));

            var blankMount = session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, " ", 1);

            Assert.That(blankMount.DomainFailureReason,
                Is.EqualTo(
                    WeaponMountReloadFailureReason.WeaponMountNotFound));

            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(session.Draft.ReservationCount, Is.Zero);
        }

        [Test]
        public void MountNotReloadingIsRejectedDuringPlanning()
        {
            var setup = CreateSetup();
            var session = CreateSession(setup.Bastion);

            var result = session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1);

            Assert.That(result.FailureReason,
                Is.EqualTo(
                    WeaponReloadPlanningFailureReason.WeaponReloadRejected));
            Assert.That(result.DomainFailureReason,
                Is.EqualTo(
                    WeaponMountReloadFailureReason.MountNotReloading));

            Assert.That(session.Draft.OrderCount, Is.Zero);
            Assert.That(GetMount(setup.Module).Stage,
                Is.EqualTo(WeaponMountStage.Idle));
        }

        [Test]
        public void PlanningStageAndParticipantAreValidated()
        {
            var setup = CreateSetup();
            RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            var wrongPhase = session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 3);

            Assert.That(wrongPhase.FailureReason,
                Is.EqualTo(
                    WeaponReloadPlanningFailureReason.ActionPhaseOutOfRange));

            var unknownBrigade = session.TryPlanWeaponReload(
                Guid.NewGuid(), setup.Module.Id, "main", 1);

            Assert.That(unknownBrigade.FailureReason,
                Is.EqualTo(
                    WeaponReloadPlanningFailureReason.BrigadeNotParticipant));

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var afterConfirmation = session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1);

            Assert.That(afterConfirmation.FailureReason,
                Is.EqualTo(
                    WeaponReloadPlanningFailureReason.PlanningNotActive));

            Assert.That(session.Draft.OrderCount, Is.Zero);
        }

        [Test]
        public void UnderstaffedCrewCanPlanReload()
        {
            var setup = CreateSetup(personnel: 3);
            WeaponMountState mount = RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            var result = session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(session.Draft.OrderCount, Is.EqualTo(1));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
        }

        [Test]
        public void SameBrigadeCannotReserveSamePhaseTwice()
        {
            var setup = CreateSetup();
            RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            var duplicate = session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1);

            Assert.That(duplicate.FailureReason,
                Is.EqualTo(
                    WeaponReloadPlanningFailureReason.BrigadePhaseReserved));

            // Другая фаза свободна.
            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 2)
                .IsSuccess, Is.True);

            Assert.That(session.Draft.OrderCount, Is.EqualTo(2));
            Assert.That(session.Draft.ReservationCount, Is.EqualTo(2));
        }

        [Test]
        public void SessionExecutesReloadAcrossTurns()
        {
            var setup = CreateSetup();
            WeaponMountState mount = RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 2)
                .IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var phase1 = session.ResolveCurrentPhase();

            Assert.That(phase1.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(1));

            var phase2 = session.ResolveCurrentPhase();

            Assert.That(phase2.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(1));
            Assert.That(mount.RemainingCooldownPhases, Is.Zero);
            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.Recovering));

            Assert.That(session.BeginNextTurn().IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var phase3 = session.ResolveCurrentPhase();

            Assert.That(phase3.CommittedOrderCount, Is.EqualTo(1));
            Assert.That(mount.RemainingReloadPhases, Is.Zero);
            Assert.That(mount.Stage,
                Is.EqualTo(WeaponMountStage.Idle));
            Assert.That(session.Cycle.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void CompetingBrigadesAreRejectedDuringResolution()
        {
            var setup = CreateSetup(secondBrigade: true);
            WeaponMountState mount = RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponReload(
                setup.Second.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            var result = session.ResolveCurrentPhase();

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(result.RejectedOrderCount, Is.EqualTo(2));

            Assert.That(result.OrderEntries.All(entry =>
                entry.WeaponReloadFailureReason ==
                    WeaponMountReloadFailureReason.MountContested),
                Is.True);

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(1));
        }

        [Test]
        public void InvalidatedOrderFailsDuringResolution()
        {
            var setup = CreateSetup();
            WeaponMountState mount = RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1)
                .IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            // После планирования противник захватил отсек.
            setup.Module.SetControlState(
                ModuleControlState.Occupied);

            var result = session.ResolveCurrentPhase();

            Assert.That(result.CommittedOrderCount, Is.Zero);
            Assert.That(result.RejectedOrderCount, Is.EqualTo(1));

            Assert.That(result.OrderEntries.Single()
                    .WeaponReloadFailureReason,
                Is.EqualTo(
                    WeaponMountReloadFailureReason
                        .ModuleNotFriendlyControlled));

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(1));
        }

        [Test]
        public void UnderstaffedCrewReloadsSlowerWithoutSlowingCooldown()
        {
            var setup = CreateSetup(personnel: 3);
            var mount = RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 2).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.6m));
            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(1));

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.2m));
            Assert.That(mount.RemainingCooldownPhases, Is.Zero);
        }

        [Test]
        public void ReplacementCrewPreservesPreviouslyCompletedReloadWork()
        {
            var setup = CreateSetup(personnel: 3, secondBrigade: true);
            var mount = RecordShot(setup.Module);
            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.TryPlanWeaponReload(
                setup.Second.Id, setup.Module.Id, "main", 2).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.6m));

            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(2));
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.6m));
        }

        [Test]
        public void CrewFatigueReducesReloadWork()
        {
            var setup = CreateSetup();
            var mount = RecordShot(setup.Module);

            setup.Brigade.ChangeFatigue(50);

            var session = CreateSession(setup.Bastion);

            Assert.That(session.TryPlanWeaponReload(
                setup.Brigade.Id, setup.Module.Id, "main", 1).IsSuccess, Is.True);

            Assert.That(session.ConfirmPlanning().IsSuccess, Is.True);
            Assert.That(session.ResolveCurrentPhase().CommittedOrderCount, Is.EqualTo(1));

            Assert.That(mount.RemainingReloadPhases, Is.EqualTo(3));
            Assert.That(mount.ReloadWorkFraction, Is.EqualTo(0.8m));
            Assert.That(mount.RemainingCooldownPhases, Is.EqualTo(1));
        }

        private static BastionTurnSession CreateSession(Bastion bastion)
        {
            return new BastionTurnSession(
                bastion,
                InitialBrigadeWorkProfiles.CreateCatalog());
        }

        private static WeaponMountState GetMount(ModuleInstance module)
        {
            Assert.That(
                module.TryGetWeaponMount("main", out var state),
                Is.True);

            return state;
        }

        private static WeaponMountState RecordShot(ModuleInstance module)
        {
            WeaponMountState mount = GetMount(module);

            Assert.That(mount.TryBeginPreparation(), Is.True);
            Assert.That(mount.IsReadyToFire, Is.True);
            Assert.That(mount.TryRecordShot(), Is.True);

            return mount;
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
                weaponTypeId: "weapon.reload-session-test",
                deliveryMode: WeaponDeliveryMode.BallisticProjectile,
                requiredGunners: 5,
                preparationPhases: 0,
                aimingPhases: 0,
                reloadPhases: 3,
                cooldownPhases: 2,
                energyPerShot: 0);

            var definition = new ModuleDefinition(
                id: "module.reload-session-test",
                nameLocalizationKey: "module.reload-session-test",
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

            var bastion = new Bastion("reload-session-test", 2, 1);

            ModulePlacementResult placement =
                bastion.TryInstallModule(
                    definition,
                    new GridPosition(0, 0));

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
