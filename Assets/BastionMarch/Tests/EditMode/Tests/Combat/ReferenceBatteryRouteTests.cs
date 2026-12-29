using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Turns.Planning;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class ReferenceBatteryRouteTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void BattleCrewsReachBothWeaponsAcrossTwoTurns(bool blockGunLadder)
        {
            var rig = new ReferenceBattery();
            var beamCrew = rig.Assign(rig.Quarters, BrigadeType.Gunner, 1);
            var gunCrew = rig.Assign(rig.Quarters, BrigadeType.Gunner, 2);
            Assert.That(rig.StoreDoor.State, Is.EqualTo(ModulePassageState.Closed));
            if (blockGunLadder)
                rig.GunLadder.SetState(ModulePassageState.Blocked);

            var participant = BattleParticipant.FromStationaryBase(rig.Hull, Guid.NewGuid(), default,
                new BattleGeometry(24m, 4m, BattleFacing.Right));
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { participant }),
                InitialBrigadeWorkProfiles.CreateCatalog(), actionPhaseCount: 2);
            Assert.That(battle.TryGetLocalSession(participant.Id, out var session), Is.True);

            var beam = session.TryPlanRoute(beamCrew.Id, rig.Beam.Id, 1);
            Assert.That(beam.IsSuccess, Is.True, beam.FailureReason.ToString());
            if (blockGunLadder)
            {
                var blocked = session.TryPlanRoute(gunCrew.Id, rig.Gun.Id, 1);
                Assert.That(blocked.FailureReason, Is.EqualTo(MovePlanningFailureReason.NoTraversablePassage));
                rig.StoreDoor.SetState(ModulePassageState.Open);
            }

            var gun = session.TryPlanRoute(gunCrew.Id, rig.Gun.Id, 1);
            Assert.That(gun.IsSuccess, Is.True, gun.FailureReason.ToString());
            Assert.That(gun.RoutePlan.Route.Steps.First().CorridorSection?.ShaftModuleId, Is.EqualTo(rig.Shaft.Id));
            Assert.That(gun.RoutePlan.Route.Steps.Last().PassageId,
                Is.EqualTo(blockGunLadder ? rig.StoreDoor.Id : rig.GunLadder.Id));

            void Advance(ModuleInstance beamRoom, ModuleInstance gunRoom)
            {
                Assert.That(battle.TryResolvePhase(battle.CurrentTime, Array.Empty<BattleMoveRequest>()).IsSuccess, Is.True);
                Assert.That(beamRoom.OccupyingBrigadeIds, Does.Contain(beamCrew.Id));
                Assert.That(gunRoom.OccupyingBrigadeIds, Does.Contain(gunCrew.Id));
            }

            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
            Advance(rig.Vent, rig.Vent);
            Advance(rig.Generator, rig.Generator);
            battle.BeginNextTurn(battle.CurrentTime);
            Assert.That(battle.TryConfirmPlanning(battle.CurrentTime, out _), Is.True);
            Advance(rig.Beam, blockGunLadder ? rig.Store : rig.Beam);
            Advance(rig.Beam, rig.Gun);
            Assert.That(beam.RoutePlan.IsCompleted && gun.RoutePlan.IsCompleted, Is.True);
        }

        [Test]
        public void OriginalSketchRequiresTheEmptyUpperCompartmentToReachEitherWeapon()
        {
            var rig = new ReferenceBattery(original: true);
            var from = BrigadeTraversalPosition.InModule(rig.Quarters.Id);
            var gap = BrigadeTraversalPosition.InEmptyCompartment(new GridPosition(3, 1));
            foreach (var weapon in new[] { rig.Beam, rig.Gun })
            {
                var to = BrigadeTraversalPosition.InModule(weapon.Id);
                Assert.That(BrigadeTraversalRouteFinder.TryFindWithCompartments(rig.Hull, from, to, out var path), Is.True);
                Assert.That(path.Steps.Select(step => step.To), Does.Contain(gap));
                Assert.That(rig.Hull.FindModuleRoute(rig.Quarters.Id, weapon.Id).IsSuccess, Is.False);
            }
        }
    }
}
