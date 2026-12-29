using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;
using Result = BastionMarch.Presentation.Battle.TechnicalBattlePlanningFailure;
using Status = BastionMarch.Presentation.Battle.TechnicalBattleDeliveryStatus;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleDeliveryTests
    {
        private TechnicalBattleScenario _scenario;
        private TechnicalBattleScenarioSnapshot _state;
        private OwnedBattleBastionState Own => _state.Owned.Bastions.Single();
        private OwnedWeaponPresentationState Gun => Own.WeaponRoster.Weapons.Single(item => item.HasMagazine);

        private void Apply(Result command)
        {
            Assert.That(command, Is.EqualTo(Result.None));
            _state = _scenario.Capture();
        }

        private void Advance()
        {
            var previous = _state;
            Apply(_scenario.TryAdvancePhase(previous));
            Assert.That(_scenario.TryAdvancePhase(previous), Is.EqualTo(Result.StaleSnapshot));
        }

        private void Launch(bool observe = true, bool prepareGun = true, decimal beamY = 3m)
        {
            _scenario = TechnicalBattleScenario.CreateDeliveryScenario(observe);
            _state = _scenario.Capture();
            void Plan(bool fire)
            {
                foreach (var weapon in Own.WeaponRoster.Weapons)
                {
                    if (!fire && weapon.HasMagazine && !prepareGun)
                        continue;
                    var aim = new TechnicalBattleAimSelection();
                    aim.Reconcile(Own, weapon, _state.Intel, null);
                    Assert.That(aim.TrySetPoint(new BattlePosition(45m, weapon.HasMagazine ? 5m : beamY)), Is.True);
                    var crew = Own.Bastion.Brigades.Single(b => b.CurrentModuleId == weapon.ModuleId).BrigadeId;
                    if (fire)
                        Apply(_scenario.TryQueueFire(_state, aim.Draft, 1, crew));
                    else
                    {
                        Apply(_scenario.TryQueuePreparation(_state, aim.Draft, 1, crew));
                        Apply(_scenario.TryQueuePreparation(_state, aim.Draft, 2, crew));
                    }
                }
                Apply(_scenario.TryConfirmPlanning(_state));
                Assert.That(_state.LastDelivery, Is.Null);
            }

            Plan(false);
            Advance();
            Advance();
            Apply(_scenario.TryBeginNextTurn(_state));
            Plan(true);
            Advance();
        }

        [Test]
        public void BeamStopsAtArmorWhileTwoRoundsAdvanceOncePerCommonPhaseAcrossTurns()
        {
            Launch();
            var launch = _state.LastDelivery;
            Assert.That(launch.TurnNumber, Is.EqualTo(2));
            Assert.That(launch.ActionPhase, Is.EqualTo(1));
            Assert.That(launch.Traces.Count, Is.EqualTo(3));
            Assert.That(launch.Traces.Select(t => t.Id).Distinct().Count(), Is.EqualTo(3));
            Assert.That(_state.OwnFireOutcomes.Count, Is.EqualTo(2));
            foreach (var trace in launch.Traces)
            {
                Assert.That(trace.Id.LaunchTurn, Is.EqualTo(2));
                Assert.That(trace.Id.LaunchPhase, Is.EqualTo(1));
                Assert.That(trace.Id.SourceParticipantId, Is.EqualTo(Own.ParticipantId));
                var outcome = _state.OwnFireOutcomes.Single(o => o.OrderId == trace.Id.OrderId);
                Assert.That(outcome.Outcome, Is.EqualTo(TechnicalBattleFireOutcome.Fired));
                Assert.That(outcome.MountKey, Is.EqualTo(trace.Mode == WeaponDeliveryMode.InstantBeam ? "beam" : "projectile"));
            }
            var beam = launch.Traces.Single(t => t.Mode == WeaponDeliveryMode.InstantBeam);
            Assert.That(beam.Start, Is.EqualTo(new BattlePosition(-33m, 3m)));
            AssertStopped(beam, 3m);
            var projectiles = launch.Traces.Where(t => t.Mode == WeaponDeliveryMode.DirectProjectile).ToArray();
            Assert.That(projectiles.Select(t => t.Id.IndividualIndex), Is.EquivalentTo(new[] { 0, 1 }));
            var ids = projectiles.Select(t => t.Id).ToArray();
            Assert.That(projectiles.All(t => t.Start == new BattlePosition(-33m, 5m) &&
                t.End == new BattlePosition(-3m, 5m) && t.Status == Status.InFlight && t.Contacts.Count == 0), Is.True);
            Assert.That(Gun.RemainingRounds, Is.EqualTo(6));
            Assert.That(Gun.Stage, Is.EqualTo(WeaponMountStage.Recovering));
            Assert.That(_scenario.TryBeginNextTurn(_state), Is.EqualTo(Result.WrongStage));
            _state = _scenario.Capture();
            Assert.That(_state.LastDelivery, Is.SameAs(launch));

            Advance();
            var second = _state.LastDelivery;
            Assert.That(second.ActionPhase, Is.EqualTo(2));
            Assert.That(second.Traces.Select(t => t.Id), Is.EquivalentTo(ids));
            Assert.That(second.Traces.All(t => t.Start == new BattlePosition(-3m, 5m) &&
                t.End == new BattlePosition(27m, 5m) && t.Status == Status.InFlight), Is.True);
            Apply(_scenario.TryBeginNextTurn(_state));
            Assert.That(_state.OwnFireOutcomes, Is.Empty);
            Assert.That(_state.LastDelivery, Is.SameAs(second));
            var crew = Own.Bastion.Brigades.Single(b => b.CurrentModuleId == Gun.ModuleId);
            Apply(_scenario.TryQueueReload(_state, Own.ParticipantId, Gun.ModuleId, Gun.MountKey, 1, crew.BrigadeId));
            Apply(_scenario.TryConfirmPlanning(_state));
            Assert.That(_state.LastDelivery, Is.SameAs(second));

            Advance();
            Assert.That(_state.LastDelivery.TurnNumber, Is.EqualTo(3));
            Assert.That(_state.LastDelivery.ActionPhase, Is.EqualTo(1));
            Assert.That(_state.LastDelivery.Traces.Select(t => t.Id), Is.EquivalentTo(ids));
            foreach (var trace in _state.LastDelivery.Traces)
            {
                Assert.That(trace.Start, Is.EqualTo(new BattlePosition(27m, 5m)));
                AssertStopped(trace, 5m);
            }
            Assert.That(_state.OwnWeaponWork.Single().Result.WasCommitted, Is.True);
            Advance();
            Assert.That(_state.Owned.Phase.Stage, Is.EqualTo(TurnStage.TurnEnd));
            Assert.That(_state.LastDelivery, Is.Null);
            Assert.That(Gun.RecordedShotCount, Is.EqualTo(1));
            Assert.That(Gun.RemainingRounds, Is.EqualTo(6));
            Assert.That(launch.Traces.Count, Is.EqualTo(3));
            Assert.That(projectiles.All(t => t.End == new BattlePosition(-3m, 5m)), Is.True);
        }

        private static void AssertStopped(TechnicalBattleDeliveryTrace trace, decimal y)
        {
            Assert.That(trace.Status, Is.EqualTo(Status.Stopped));
            Assert.That(trace.End, Is.EqualTo(new BattlePosition(34.5m, y)));
            var contact = trace.Contacts.Single();
            Assert.That(contact.Point, Is.EqualTo(trace.End));
            Assert.That(contact.Kind, Is.EqualTo(BattleProtectionContactKind.StructuralBoundary));
        }

        [Test]
        public void FullPlanAndSuccessfulOwnFireDoNotGrantObservationOfActualFlightOrStops()
        {
            Launch(observe: false);
            Assert.That(_state.Intel.Structures, Has.Count.EqualTo(1));
            Assert.That(_state.OwnFireOutcomes, Has.Count.EqualTo(2));
            Assert.That(_state.OwnFireOutcomes.All(o => o.Outcome == TechnicalBattleFireOutcome.Fired), Is.True);
            Assert.That(_state.LastDelivery, Is.Null);
            Advance();
            Assert.That(_state.LastDelivery, Is.Null);
            Apply(_scenario.TryBeginNextTurn(_state));
            Apply(_scenario.TryConfirmPlanning(_state));
            Advance();
            Assert.That(_state.LastDelivery, Is.Null);
            Assert.That(_state.Intel.Threats, Is.Empty);
            Assert.That(_state.Intel.CombatEvents, Is.Empty);
            Assert.That(Gun.RemainingRounds, Is.EqualTo(6));
        }

        [Test]
        public void SkippedGunCreatesNoProjectileAndDoesNotSuppressAnUnobstructedBeam()
        {
            Launch(prepareGun: false, beamY: 20m);
            Assert.That(_state.OwnFireOutcomes.Single(o => o.ModuleId == Gun.ModuleId).Outcome,
                Is.EqualTo(TechnicalBattleFireOutcome.Skipped));
            Assert.That(Gun.RemainingRounds, Is.EqualTo(8));
            var beam = _state.LastDelivery.Traces.Single();
            Assert.That(beam.Mode, Is.EqualTo(WeaponDeliveryMode.InstantBeam));
            Assert.That(beam.Status, Is.EqualTo(Status.Completed));
            Assert.That(beam.Contacts, Is.Empty);
            Assert.That(beam.Start.DistanceTo(beam.End.Value), Is.EqualTo(150d).Within(0.00001d));
            Advance();
            Assert.That(_state.LastDelivery, Is.Null);
        }
    }
}
