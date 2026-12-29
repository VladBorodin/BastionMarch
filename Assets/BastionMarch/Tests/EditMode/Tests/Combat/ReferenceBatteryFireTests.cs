using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Combat.Resources;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ReferenceBatteryFireTests
    {
        private ReferenceBattery _rig;
        private Brigade _gunCrew, _beamCrew;
        private BastionBattleGridMapping _mapping;
        private BattleTurnCoordinator _battle;
        private BastionTurnSession _session;
        private int Stock => _rig.Store.AmmoStorage.GetFullPackageCount(_rig.Package.Id);

        private void StartBattle(bool mobile = false, bool muster = false)
        {
            _rig = new ReferenceBattery(mobile);
            _gunCrew = _rig.Assign(muster ? _rig.Quarters : _rig.Gun, BrigadeType.Gunner, 1);
            _beamCrew = _rig.Assign(muster ? _rig.Quarters : _rig.Beam, BrigadeType.Gunner, 2);
            if (muster)
            {
                _rig.Assign(_rig.Generator, BrigadeType.Engineer, 3);
                _rig.Assign(_rig.Store, BrigadeType.Logistics, 4);
                for (int i = 0; i < _rig.Drives.Length; i++)
                {
                    var crew = _rig.Assign(_rig.Drives[i], BrigadeType.Mechanic, 5 + i, experience: 50);
                    Assert.That(_rig.Hull.TryStartBrigadeWork(crew.Id).IsSuccess, Is.True);
                }
            }
            var geometry = new BattleGeometry(24m, 4m, BattleFacing.Right);
            var source = mobile
                ? BattleParticipant.FromBastion(_rig.Hull, Guid.NewGuid(), default, geometry)
                    .WithMovementLimits(new BattleMovementLimits(10m, 5m, 0m))
                : BattleParticipant.FromStationaryBase(_rig.Hull, Guid.NewGuid(), default, geometry);
            _mapping = new BastionBattleGridMapping(source, 3m, 2m, default);
            _battle = new BattleTurnCoordinator(new BattleSpace(new[] { source }),
                InitialBrigadeWorkProfiles.CreateCatalog(), actionPhaseCount: 2);
            Assert.That(_battle.TryGetLocalSession(source.Id, out _session), Is.True);
        }

        private void Confirm(params BattleFirePlanEntry[] entries)
        {
            Assert.That(_battle.TryConfirmPlanningWithFire(_battle.CurrentTime, entries, out var failure, out _),
                Is.True, failure.ToString());
        }

        private BattleSpatialPhaseResult Advance(out PhaseGridEnergyBudget budget, params BattleMoveRequest[] moves)
        {
            var time = _battle.CurrentTime;
            Assert.That(_battle.TryOpenPhaseGridEnergyBudget(time, _rig.Hull.Id, out budget), Is.True);
            var sources = _battle.CreateConfirmedFireSources(time,
                new Dictionary<Guid, PhaseGridEnergyBudget> { { _rig.Hull.Id, budget } });
            var result = _battle.TryResolveSpatialPhaseWithFire(time, moves,
                Array.Empty<BattleParticipant>(), Array.Empty<Guid>(), Array.Empty<BattleBrigadeTransferRequest>(),
                Array.Empty<BattleExternalEncounterRequest>(), sources);
            Assert.That(result.IsSuccess, Is.True, $"Turn {time.TurnNumber}, phase {time.CurrentActionPhase}");
            Assert.That(budget.IsClosed, Is.True);
            return result;
        }

        private void FinishTurn()
        {
            Advance(out _);
            _battle.BeginNextTurn(_battle.CurrentTime);
        }

        private void PrepareAndConfirmFire(params (ModuleInstance Module, Brigade Crew)[] weapons)
        {
            var entries = new List<BattleFirePlanEntry>();
            foreach (var (module, crew) in weapons)
            {
                var mount = module.WeaponMounts.Single();
                var target = BattleAimTarget.AtWorldPoint(new BattlePosition(90m, 2m * module.Position.Deck + 1m));
                for (int phase = 1; phase <= 2; phase++)
                    Assert.That(_session.TryPlanWeaponPreparation(crew.Id, module.Id, mount.MountKey,
                        phase, target).IsSuccess, Is.True);
                var request = new WeaponActionResourceRequest(Guid.NewGuid(), module.Id, mount.MountKey, brigadeId: crew.Id);
                entries.Add(new BattleFirePlanEntry(_mapping, new BattleFireOrder(_rig.Hull.Id, request,
                    target, _battle.CurrentTime.TurnNumber + 1, 1, default)));
            }
            Confirm();
            Advance(out _);
            FinishTurn();
            Confirm(entries.ToArray());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MusterThenFireFromTheActualPoseInOneBattle(bool mobile)
        {
            StartBattle(mobile, muster: true);
            Assert.That(_rig.Hull.CalculateCrewRosterSummary().TotalPersonnel, Is.EqualTo(mobile ? 18 : 12));
            Assert.That(_session.TryPlanRoute(_beamCrew.Id, _rig.Beam.Id, 1).IsSuccess, Is.True);
            Assert.That(_session.TryPlanRoute(_gunCrew.Id, _rig.Gun.Id, 1).IsSuccess, Is.True);
            for (int turn = 1; turn <= 2; turn++)
            {
                Confirm();
                Advance(out _);
                FinishTurn();
            }
            Assert.That(_rig.Beam.OccupyingBrigadeIds, Is.EquivalentTo(new[] { _beamCrew.Id }));
            Assert.That(_rig.Gun.OccupyingBrigadeIds, Is.EquivalentTo(new[] { _gunCrew.Id }));
            Assert.That(_battle.FireJournal, Is.Empty);

            PrepareAndConfirmFire((_rig.Gun, _gunCrew), (_rig.Beam, _beamCrew));
            Assert.That(_battle.CurrentTime.TurnNumber, Is.EqualTo(4));
            var moves = mobile ? new[] { new BattleMoveRequest(_rig.Hull.Id, 10m) } : Array.Empty<BattleMoveRequest>();
            var phase = Advance(out var budget, moves);
            decimal dx = mobile ? 10m : 0m;
            Assert.That(phase.Space.Participants.Single().Position.X, Is.EqualTo(dx));
            Assert.That(phase.FireExecutions, Has.Count.EqualTo(2));
            Assert.That(phase.DirectFlightSteps, Has.Count.EqualTo(2));
            Assert.That(phase.DirectFlightSteps.All(step =>
                step.Launch.Spatial.LaunchPosition == new BattlePosition(13.5m + dx, 1m)), Is.True);
            Assert.That(phase.InstantBeamSteps.Single().Launch.Spatial.LaunchPosition,
                Is.EqualTo(new BattlePosition(13.5m + dx, 3m)));
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(mobile ? 9 : 17));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(1));
            Assert.That(_rig.Gun.WeaponMounts.Single().Magazine.RemainingRounds, Is.EqualTo(6));
            Assert.That(Stock, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FifthSalvoRequiresDeliveryEvenAfterCrewReload(bool supply)
        {
            StartBattle();
            var gun = _rig.Gun.WeaponMounts.Single();
            Assert.That(gun.Magazine.RemainingRounds, Is.EqualTo(8));
            Assert.That(_rig.StoreDoor.State, Is.EqualTo(ModulePassageState.Closed));
            for (int salvo = 1; salvo <= 4; salvo++)
            {
                PrepareAndConfirmFire((_rig.Gun, _gunCrew));
                var result = Advance(out _);
                var shot = result.FireExecutions.Single();
                Assert.That(shot.Spatial.LaunchPosition, Is.EqualTo(new BattlePosition(13.5m, 1m)));
                Assert.That(shot.Action.ConsumedAmmoPackage, Is.SameAs(_rig.Package));
                Assert.That(shot.Action.RoundsSpent, Is.EqualTo(2));
                Assert.That(shot.Action.DeliveryProfile.MaximumRange, Is.EqualTo(110m));
                Assert.That(result.DirectFlightSteps, Has.Count.EqualTo(2));
                Assert.That(result.DirectFlightSteps.All(step => step.IsActive), Is.True);
                Assert.That(gun.Magazine.RemainingRounds, Is.EqualTo(8 - salvo * 2));
                Assert.That(gun.RemainingReloadPhases, Is.EqualTo(2));
                FinishTurn();

                // Automatic delivery can run alongside crew work, even with the store door shut.
                bool deliver = salvo == 4 && supply;
                if (deliver)
                    Assert.That(_session.TryPlanAmmoFeedDelivery(_rig.Line, _rig.Package, out _),
                        Is.EqualTo(AmmoFeedDeliveryStartFailureReason.None));
                Assert.That(Stock, Is.EqualTo(1));
                for (int phase = 1; phase <= 2; phase++)
                    Assert.That(_session.TryPlanWeaponReload(_gunCrew.Id, _rig.Gun.Id, gun.MountKey, phase)
                        .IsSuccess, Is.True);
                Confirm();
                Advance(out _);
                if (deliver)
                    Assert.That(_session.LastAmmoFeedPhaseEntries.Single().Result.Status,
                        Is.EqualTo(AmmoFeedDeliveryStatus.Delivered));
                Assert.That(Stock, Is.EqualTo(deliver ? 0 : 1));
                Assert.That(gun.Magazine.RemainingRounds, Is.EqualTo(deliver ? 8 : 8 - salvo * 2));
                Assert.That(gun.RemainingReloadPhases, Is.EqualTo(1));
                FinishTurn();
                Assert.That(gun.Stage, Is.EqualTo(WeaponMountStage.Idle));
            }

            PrepareAndConfirmFire((_rig.Gun, _gunCrew));
            var fifth = Advance(out _);
            Assert.That(_battle.CurrentTime.TurnNumber, Is.EqualTo(14));
            Assert.That(_battle.FireJournal, Has.Count.EqualTo(supply ? 5 : 4));
            Assert.That(Stock, Is.EqualTo(supply ? 0 : 1));
            Assert.That(gun.Magazine.RemainingRounds, Is.EqualTo(supply ? 6 : 0));
            if (supply)
            {
                Assert.That(fifth.FireExecutions.Single().Action.RoundsSpent, Is.EqualTo(2));
                Assert.That(fifth.DirectFlightSteps, Has.Count.EqualTo(2));
            }
            else
            {
                Assert.That(fifth.FireAssessment.FailedOrders.Single().ResourceFailure.ResourceFailureReason,
                    Is.EqualTo(WeaponResourceReadinessFailureReason.InsufficientRounds));
                Assert.That(fifth.FireExecutions, Is.Empty);
                Assert.That(fifth.DirectFlightSteps, Is.Empty);
                Assert.That(gun.IsReadyToFire, Is.True);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GeneratorLossOnlyCancelsTheBeamInCombinedFire(bool powered)
        {
            StartBattle();
            PrepareAndConfirmFire((_rig.Gun, _gunCrew), (_rig.Beam, _beamCrew));
            if (!powered)
                _rig.Generator.SetPowerMode(ModulePowerMode.Offline);
            var phase = Advance(out var budget);
            var beam = _rig.Beam.WeaponMounts.Single();
            Assert.That(phase.DirectFlightSteps, Has.Count.EqualTo(2));
            Assert.That(_rig.Gun.WeaponMounts.Single().Magazine.RemainingRounds, Is.EqualTo(6));
            Assert.That(budget.InitialEnergyUnits, Is.EqualTo(powered ? 17 : 0));
            Assert.That(budget.DirectGridSpentEnergyUnits, Is.EqualTo(powered ? 1 : 0));
            if (!powered)
            {
                Assert.That(phase.FireAssessment.FailedOrders.Single().ResourceFailure.DirectGridFailureReason,
                    Is.EqualTo(WeaponDirectGridAllocationFailureReason.InsufficientEnergy));
                Assert.That(phase.InstantBeamSteps, Is.Empty);
                Assert.That(beam.RecordedShotCount, Is.Zero);
                Assert.That(beam.IsReadyToFire, Is.True);
                return;
            }
            var pulse = phase.InstantBeamSteps.Single();
            Assert.That(pulse.Status, Is.EqualTo(BattleInstantBeamStatus.Resolved));
            Assert.That(pulse.Launch.Spatial.LaunchPosition, Is.EqualTo(new BattlePosition(13.5m, 3m)));
            Assert.That(pulse.Launch.Action.EnergySpent, Is.EqualTo(1));
            Assert.That(beam.RemainingCooldownPhases, Is.EqualTo(2));
            FinishTurn();
            Assert.That(beam.RemainingCooldownPhases, Is.EqualTo(1));
            Confirm();
            Advance(out _);
            Assert.That(beam.Stage, Is.EqualTo(WeaponMountStage.Idle));
        }
    }
}
