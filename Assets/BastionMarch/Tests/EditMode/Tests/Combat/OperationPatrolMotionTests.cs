using System;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class OperationPatrolMotionTests
    {
        private static RangeIntel Front() => new(0, OpField.Length, 180, 4820, crossing:true);

        private static RangeIntelInput Orders(decimal x, decimal? target = null,
            EngineerMission kit = EngineerMission.BridgeLayer, bool defend = false, bool radio = true,
            bool smoke = false, bool recall = false, decimal? gate = null, bool open = false,
            int hit = 0, decimal sight = RangeIntel.Sight, decimal[] posts = null) =>
            new(x, false, recall ? ScoutOrder.Recall : target.HasValue ? ScoutOrder.Send : ScoutOrder.Keep,
                target ?? 0, radioOffline:!radio, sight:sight, mission:kit, smoke:smoke, patrolDamage:hit,
                fieldOps:true, defend:defend, gate:gate, open:open, observers:posts);

        private static void Step(RangeIntel intel, RangeIntelInput w, RangeIntelInput e,
            Func<bool, decimal, decimal, int> impact = null)
        {
            int tick = intel.West.Tick + 1;
            Assert.IsTrue(intel.Advance(tick, w, e, incomingDamage:impact));
            Assert.IsFalse(intel.Advance(tick, w, e, incomingDamage:impact));
            Assert.AreEqual(tick, intel.West.Tick);
            Assert.AreEqual(tick, intel.East.Tick);
        }

        [TestCase(EngineerMission.BridgeLayer, 18)]
        [TestCase(EngineerMission.Carrier, 20)]
        [TestCase(EngineerMission.Scout, 27)]
        [TestCase(EngineerMission.Foot, 2.4)]
        public void VehiclesAccelerateInBothDirectionsAndTheFootPartyKeepsItsPace(EngineerMission mission,
            double top)
        {
            var intel = Front();
            decimal speed = (decimal)top;
            for (int i = 1; i <= 8; i++)
            {
                Step(intel, Orders(180, 1200, mission, gate:210), Orders(4820, 3800, mission, gate:4790));
                decimal expected = mission == EngineerMission.Foot ? speed : speed * Math.Min(i, 5) / 5;
                Assert.AreEqual(expected, intel.West.PatrolVelocity);
                Assert.AreEqual(-expected, intel.East.PatrolVelocity);
                Assert.AreEqual(5000, intel.West.PatrolX + intel.East.PatrolX);
                if (i == 1) Assert.AreEqual(210 + expected, intel.West.PatrolX);
                Assert.IsNull(intel.East.EnemyPatrolVelocity);
            }
        }

        [Test]
        public void BrakingStopsAtAWaypointAndRecallDoesNotInstantlyReverseTheVehicle()
        {
            var intel = Front();
            Step(intel, Orders(180, 480, EngineerMission.Carrier), Orders(4820));
            while (intel.West.Tick < 16) Step(intel, Orders(180), Orders(4820));
            Assert.AreEqual(20, intel.West.PatrolVelocity);
            Step(intel, Orders(180), Orders(4820));
            Assert.That(intel.West.PatrolVelocity, Is.GreaterThan(0).And.LessThan(20));
            while (intel.West.Tick < 23) Step(intel, Orders(180), Orders(4820));
            Assert.AreEqual(480, intel.West.PatrolX);
            Assert.AreEqual(0, intel.West.PatrolVelocity);
            for (int n = 0; n < 6; n++) Step(intel, Orders(180, 800), Orders(4820));
            decimal before = intel.West.PatrolX.Value;
            Step(intel, Orders(180, recall:true), Orders(4820));
            Assert.That(intel.West.PatrolX, Is.GreaterThan(before));
            Assert.Less(intel.West.PatrolVelocity, 20);
            for (int n = 0; n < 4; n++) Step(intel, Orders(180), Orders(4820));
            Assert.Less(intel.West.PatrolVelocity, 0);
        }

        [Test]
        public void GateFollowsTheMovingHullAndRequiresAFullStationaryBoardingPhase()
        {
            var intel = Front();
            Step(intel, Orders(180, 500, gate:200), Orders(4820));
            for (int i = 0; i < 10; i++) Step(intel, Orders(180), Orders(4820));
            for (int i = 0; i < 28 && !intel.West.Docking; i++)
                Step(intel, Orders(190, recall:true, gate:210), Orders(4820));
            Assert.IsTrue(intel.West.Docking);
            Assert.AreEqual(210, intel.West.PatrolX);
            Assert.IsFalse(intel.West.CanSend);
            Step(intel, Orders(190, gate:210), Orders(4820));
            Assert.IsTrue(intel.West.Docking);
            Assert.AreEqual(0, intel.West.PatrolVelocity);
            Step(intel, Orders(190, gate:210, open:true), Orders(4820));
            Assert.AreEqual(ScoutStatus.Ready, intel.West.Patrol);
            Assert.IsNull(intel.West.PatrolX);
            Assert.IsFalse(intel.West.Docking);
        }

        [Test]
        public void AnIncomingShotUsesTheCompletedStepOnceAndSurvivorsCanBoardAfterGateLoss()
        {
            var intel = Front();
            int checks = 0;
            int Shot(bool west, decimal from, decimal to)
            {
                checks++;
                Assert.IsTrue(west);
                Assert.AreEqual(204, from);
                Assert.AreEqual(212, to);
                return 100;
            }
            Step(intel, Orders(180, 500, EngineerMission.Carrier, gate:200), Orders(4820), Shot);
            Assert.AreEqual(0, checks);
            Step(intel, Orders(180, gate:200), Orders(4820), Shot);
            Assert.AreEqual(1, checks);
            Assert.AreEqual(212, intel.West.PatrolX);
            Assert.IsTrue(intel.West.Evacuating);
            Assert.AreEqual(0, intel.West.PatrolSightRadius);
            for (int n = 0; n < 20 && !intel.West.Docking; n++)
                Step(intel, Orders(180, gate:200), Orders(4820));
            Assert.IsTrue(intel.West.Docking);
            for (int n = 0; n < 15 && intel.West.Patrol != ScoutStatus.Ready; n++)
                Step(intel, Orders(180), Orders(4820));
            Assert.AreEqual(ScoutStatus.Ready, intel.West.Patrol);
        }

        [Test]
        public void BridgeLayersTradeFireAtTheGapThenLoseEachOtherBehindCover()
        {
            var intel = Front();
            Step(intel, Orders(180, 4500), Orders(4820, 500));
            bool seen = false, fired = false, crossed = false;
            for (int i = 0; i < 160; i++)
            {
                Step(intel, Orders(180, defend:true), Orders(4820, defend:true));
                var w = intel.West;
                var e = intel.East;
                Assert.AreEqual(w.PatrolDamage, e.PatrolDamage);
                Assert.AreEqual(w.PatrolFired, e.PatrolFired);
                Assert.IsNull(w.MinX, "A patrol burst must not locate its carrier");
                Assert.IsNull(e.MinX);
                if (!w.EnemyPatrolX.HasValue)
                {
                    Assert.IsNull(w.EnemyPatrolVelocity);
                    Assert.IsFalse(w.EnemyPatrolFired);
                    if (seen && w.BridgeKnown && w.PatrolX > OpField.GapEast) crossed = true;
                    continue;
                }
                Assert.AreEqual(e.PatrolX, w.EnemyPatrolX);
                if (!seen)
                {
                    Assert.IsNull(w.EnemyPatrolVelocity);
                    Assert.IsFalse(w.PatrolFired);
                    seen = true;
                }
                else Assert.AreEqual(e.PatrolVelocity, w.EnemyPatrolVelocity);
                if (w.EnemyPatrolFired)
                {
                    Assert.IsTrue(e.PatrolFired);
                    fired = true;
                }
            }
            Assert.IsTrue(seen && fired && crossed);
            Assert.That(intel.West.PatrolDamage, Is.GreaterThan(0).And.LessThan(25));
            Assert.AreEqual(ScoutStatus.Outbound, intel.West.Patrol);
        }

        private static RangeIntel Meeting(EngineerMission far, int separation)
        {
            var intel = Front();
            Step(intel, Orders(2300, 3200), Orders(3900, 3200 + separation, far));
            for (int n = 0; n < 310 && (intel.West.Patrol != ScoutStatus.Watching ||
                intel.East.Patrol != ScoutStatus.Watching || !intel.West.BridgeKnown); n++)
                Step(intel, Orders(2300), Orders(3900));
            Assert.AreEqual(3200, intel.West.PatrolX);
            Assert.AreEqual(3200 + separation, intel.East.PatrolX);
            return intel;
        }

        [Test]
        public void SmallerTargetsAndRainReduceTheSightLineAndALostRadioCannotRelayTheContact()
        {
            var vehicle = Meeting(EngineerMission.Carrier, 240);
            Assert.IsNotNull(vehicle.West.EnemyPatrolX);
            Assert.IsTrue(vehicle.West.Visual);
            Step(vehicle, Orders(2300, sight:95), Orders(3900));
            Assert.IsNull(vehicle.West.EnemyPatrolX);
            Assert.IsNull(vehicle.West.EnemyMission);
            Step(vehicle, Orders(2300, radio:false), Orders(3900));
            Assert.IsNull(vehicle.West.EnemyPatrolX);
            Assert.IsFalse(vehicle.West.Visual);
            var foot = Meeting(EngineerMission.Foot, 240);
            Assert.IsNull(foot.West.EnemyPatrolX, "A dismounted party is harder to detect");
            Assert.IsTrue(foot.West.Visual, "The larger carrier is still visible farther away");
        }

        [Test]
        public void ANewSmokeScreenStopsTheExchangeAndDoesNotRevealTheWithdrawnParty()
        {
            var intel = Meeting(EngineerMission.Carrier, 110);
            Step(intel, Orders(2300, defend:true), Orders(3310, defend:true, smoke:true));
            Assert.IsFalse(intel.West.PatrolFired);
            Assert.IsFalse(intel.East.PatrolFired);
            Assert.IsNull(intel.West.EnemyPatrolX);
            Assert.IsNull(intel.West.EnemyPatrolVelocity);
            Assert.IsNull(intel.West.SmokeX);
            Assert.AreEqual(0, intel.West.PatrolDamage);
        }

        [Test]
        public void AForwardSectionReportsTheVehicleOnlyWhileInSightAndInRadioContact()
        {
            var intel = Front();
            Step(intel, Orders(2300, 4270), Orders(4820));
            for (int i = 0; i < 130; i++) Step(intel, Orders(2300), Orders(4820));
            Assert.AreEqual(4270, intel.West.PatrolX);
            Assert.IsNull(intel.East.EnemyPatrolX);
            var posts = new[] { 4415m };
            var onWatch = Orders(4820, posts:posts);
            posts[0]++;
            Step(intel, Orders(2300), onWatch);
            Assert.AreEqual(4270, intel.East.EnemyPatrolX, "145 m, no patrol or radar");
            Assert.IsNull(intel.East.EnemyPatrolVelocity);
            Assert.IsNull(intel.East.MinX, "The distant parent must stay hidden");
            Step(intel, Orders(2300), Orders(4820, posts:posts));
            Assert.IsNull(intel.East.EnemyPatrolX, "146 m is outside the observation radius");
            posts[0] = 4400;
            Step(intel, Orders(2300), Orders(4820, posts:posts, radio:false));
            Assert.IsNull(intel.East.EnemyPatrolX);
            Step(intel, Orders(2300), Orders(4820, posts:posts, sight:95));
            Assert.IsNull(intel.East.EnemyPatrolX, "Rain also applies to the forward observer");
            Step(intel, Orders(2300), Orders(4820, posts:posts));
            Assert.AreEqual(4270, intel.East.EnemyPatrolX);
            Step(intel, Orders(2300), Orders(4820));
            Assert.IsNull(intel.East.EnemyPatrolX, "A removed post must not keep reporting");
            Assert.IsNull(intel.East.EnemyPatrolVelocity);
            Assert.IsNull(intel.East.EnemyMission);
            Step(intel, Orders(2300), Orders(4360, posts:posts, smoke:true));
            Assert.IsNull(intel.East.EnemyPatrolX, "The screen covers the hull and the outlying post");
        }

        [Test]
        public void AParapetHidesAGroundTargetFromTheNearestFieldSection()
        {
            var intel = Front();
            Step(intel, Orders(2300, 3000, EngineerMission.Scout), Orders(2650, posts:new[] { 2530m }));
            for (int i = 0; i < 15; i++)
                Step(intel, Orders(2300), Orders(2650, posts:new[] { 2530m }));
            Assert.AreEqual(OpField.GapWest - 3, intel.West.PatrolX);
            Assert.IsNull(intel.East.EnemyPatrolX);
            Step(intel, Orders(2300), Orders(2650, posts:new[] { 2517m }));
            Assert.AreEqual(OpField.GapWest - 3, intel.East.EnemyPatrolX);
        }

        [Test]
        public void InfantryIsHarderToDetectFromAFieldPositionThanAVehicle()
        {
            var intel = Front();
            Step(intel, Orders(2300, 2350, EngineerMission.Foot), Orders(3000));
            for (int i = 0; i < 24; i++) Step(intel, Orders(2300), Orders(3000));
            Assert.AreEqual(2350, intel.West.PatrolX);
            Step(intel, Orders(2300), Orders(3000, posts:new[] { 2452m }));
            Assert.IsNull(intel.East.EnemyPatrolX);
            Step(intel, Orders(2300), Orders(3000, posts:new[] { 2451m }));
            Assert.AreEqual(2350, intel.East.EnemyPatrolX);
            Assert.AreEqual(EngineerMission.Foot, intel.East.EnemyMission);
            Assert.IsNull(intel.East.MinX);
            Step(intel, Orders(2350, smoke:true), Orders(3000, posts:new[] { 2451m }));
            Assert.IsNull(intel.East.EnemyPatrolX, "The opposing screen can mask a small target too");
            Assert.IsNull(intel.East.SmokeX);
        }

        [Test]
        public void CeaseFireIsBindingAndArmouredFireForcesABridgeLayerToWithdraw()
        {
            var intel = Meeting(EngineerMission.Carrier, 110);
            Step(intel, Orders(2300), Orders(3900, defend:true));
            Assert.IsFalse(intel.West.PatrolFired);
            Assert.IsTrue(intel.West.EnemyPatrolFired);
            Assert.AreEqual(10, intel.West.PatrolDamage);
            Assert.AreEqual(0, intel.East.PatrolDamage);
            for (int n = 0; n < 4; n++)
            {
                Step(intel, Orders(2300, defend:true), Orders(3900, defend:true));
                Assert.IsFalse(intel.East.PatrolFired);
            }
            Assert.AreEqual(3, intel.East.PatrolDamage);
            for (int n = 0; n < 6; n++) Step(intel, Orders(2300, defend:true), Orders(3900, defend:true));
            Assert.AreEqual(ScoutStatus.Returning, intel.West.Patrol);
            Assert.AreEqual(30, intel.West.PatrolDamage);
            Assert.AreEqual(ScoutStatus.Watching, intel.East.Patrol);
        }

        private static OperationRun Begin(bool ai)
        {
            var run = OperationRun.FieldSortie(OpBlueprint.Flagship(OpFrame.Tracked));
            Assert.IsTrue(run.Depart(OpPlace.Patrol, ConvoyRoute.Road, ai) && run.Arrive());
            return run;
        }

        private static void Resolve(OperationRun run, OpCommand command)
        {
            var battle = run.Battle;
            Assert.IsTrue(run.Issue(battle.Time, command));
            while (battle.Active)
            {
                var phase = battle.Time;
                Assert.IsTrue(run.Step(phase));
                Assert.IsFalse(run.Step(phase));
            }
        }

        [TestCase(EngineerMission.Foot)]
        [TestCase(EngineerMission.Carrier)]
        public void ReturningEngineersCanStillBoardWithNoWorkingHatchOrGarage(EngineerMission mission)
        {
            var run = Begin(false);
            var hull = run.Player;
            var order = run.Battle.InitialOrder;
            order.Course = 0;
            order.Kit = mission;
            order.Scout = ScoutOrder.Send;
            order.ScoutX = 700;
            order.Phases = 12;
            Resolve(run, order);
            var team = hull.Crew.Team(hull.PatrolTeam);
            Assert.AreEqual(OpRole.Engineers, team.Role);
            Assert.IsTrue(team.People.Any(p => p.Outside));
            foreach (var room in hull.Rooms)
                if (room.Role == OpRole.Hangar || room.Role == OpRole.Shaft && room.Y == 0)
                    hull.Damage(room, room.MaxHp);
            order.Scout = ScoutOrder.Recall;
            order.Phases = 1;
            bool waited = false;
            for (int n = 0; n < 60 && hull.PatrolTeam != 0; n++)
            {
                Resolve(run, order);
                if (run.Battle.Intel.Docking) waited = true;
                order.Scout = ScoutOrder.Keep;
            }
            Assert.IsTrue(waited);
            Assert.AreEqual(0, hull.PatrolTeam);
            Assert.IsFalse(team.People.Any(p => p.Outside));
            Assert.AreEqual(ScoutStatus.Ready, run.Battle.Intel.Patrol);
        }

        [Test]
        public void ARealSearchCanMeetTheOpposingPatrolBeforeEitherHullIsIdentified()
        {
            var run = Begin(true);
            var order = run.Battle.InitialOrder;
            order.Scout = ScoutOrder.Send;
            order.Kit = EngineerMission.BridgeLayer;
            order.Fire = OpFire.Hold;
            order.Course = 1;
            order.Phases = 1;
            bool sighted = false, ours = false, theirs = false;
            while (run.Battle.Tick < 165 && !(ours && theirs))
            {
                Resolve(run, order);
                order.Scout = ScoutOrder.Keep;
                var intel = run.Battle.Intel;
                if (!intel.EnemyPatrolX.HasValue) continue;
                Assert.IsFalse(intel.Visual);
                Assert.IsNull(run.Battle.Observed);
                if (!sighted) Assert.IsNull(intel.EnemyPatrolVelocity);
                sighted = true;
                ours |= intel.PatrolFired;
                theirs |= intel.EnemyPatrolFired;
            }
            Assert.IsTrue(sighted && ours && theirs);
            Assert.That(run.Battle.Intel.PatrolDamage, Is.GreaterThan(0).And.LessThan(25));
            Assert.IsTrue(run.Battle.CanDispatch(EngineerMission.BridgeLayer));
        }

        [TestCase(1120, 100)]
        [TestCase(1150, 25)]
        public void TheSameReturningPartyBoardsAfterAnActualBlastAndRestore(int aim, int expectedDamage)
        {
            var run = Begin(false);
            var order = run.Battle.InitialOrder;
            order.Course = 0;
            order.Kit = EngineerMission.Carrier;
            order.Scout = ScoutOrder.Send;
            order.Fire = OpFire.Hold;
            order.ScoutX = 1550;
            while (run.Battle.Tick < 56)
            {
                order.Phases = Math.Min(12, 56 - run.Battle.Tick);
                Resolve(run, order);
                order.Scout = ScoutOrder.Keep;
            }
            int party = run.Player.PatrolTeam;
            var recall = run.Battle.InitialOrder;
            recall.Course = 0;
            recall.Scout = ScoutOrder.Recall;
            recall.Fire = OpFire.Hold;
            recall.Phases = 10;
            int roof = run.Player.Roof.Id;
            var shot = recall.GetPost(roof);
            shot.Mode = OpMode.Player;
            shot.Track = false;
            shot.Weapon = RangeWeapon.HighExplosive;
            shot.X = aim;
            shot.Height = 0;
            recall.SetPost(roof, shot);
            Resolve(run, recall);
            order.Phases = 1;
            while (run.Battle.Tick < 72 && run.Player.PatrolFleet[0].Damage == 0) Resolve(run, order);
            Assert.AreEqual(expectedDamage, run.Player.PatrolFleet[0].Damage);
            Assert.IsTrue(OperationRun.TryRestore(run.Save(), out var copy));
            Assert.AreEqual(ScoutStatus.Returning, copy.Battle.Intel.Patrol);
            Assert.AreEqual(expectedDamage == 100, copy.Battle.Intel.Evacuating);
            Assert.AreEqual(expectedDamage == 100 ? 1 : 0, copy.Player.Crew.Dead);
            Assert.AreEqual(party, copy.Player.PatrolTeam);
            Assert.AreEqual(run.Battle.Intel.PatrolX, copy.Battle.Intel.PatrolX);
            Assert.AreEqual(run.Battle.Intel.PatrolVelocity, copy.Battle.Intel.PatrolVelocity);
            order.Course = 1;
            bool docking = false;
            while (copy.Battle.Tick < 310 && copy.Player.PatrolTeam != 0)
            {
                Resolve(copy, order);
                if (!copy.Battle.Intel.Docking) continue;
                docking = true;
                Assert.AreEqual(0, copy.Battle.WestPose.Velocity);
            }
            Assert.IsTrue(docking);
            Assert.AreEqual(ScoutStatus.Ready, copy.Battle.Intel.Patrol);
            Assert.AreEqual(1, copy.Player.PatrolReady);
            Assert.AreEqual(expectedDamage, copy.Player.PatrolFleet[0].Damage);
            Assert.IsFalse(copy.Player.Crew.Team(party).People.Any(p => p.Outside));
        }
    }
}
