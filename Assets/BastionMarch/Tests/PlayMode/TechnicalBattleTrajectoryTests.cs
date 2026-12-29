using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Modules;
using NUnit.Framework;
using Forecast = BastionMarch.Presentation.Battle.TechnicalBattleForecastKind;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalBattleTrajectoryTests
    {
        private static readonly BattlePosition Target = new BattlePosition(45m, 5m);

        private static OwnedWeaponPresentationState Loaded(TechnicalBattleScenarioSnapshot snapshot) =>
            snapshot.Owned.Bastions.Single().WeaponRoster.Weapons.Single(item => item.HasAmmunitionForDefaultAction);

        private static TechnicalBattleAimSelection Select(TechnicalBattleScenarioSnapshot snapshot,
            OwnedWeaponPresentationState weapon, TechnicalBattleIntelOutline? focus = null)
        {
            var selection = new TechnicalBattleAimSelection();
            selection.Reconcile(snapshot.Owned.Bastions.Single(), weapon, snapshot.Intel, focus);
            return selection;
        }

        private static TechnicalBattleTrajectoryPrediction Aim(TechnicalBattleScenarioSnapshot snapshot,
            OwnedWeaponPresentationState weapon, BattlePosition point)
        {
            var selection = Select(snapshot, weapon);
            Assert.That(selection.TrySetPoint(point), Is.True);
            return TechnicalBattleTrajectoryPrediction.Build(snapshot, weapon, selection.Draft);
        }

        [Test]
        public void CurrentHullStartsInsideTheEnvelopeAndRefreshDoesNotConsumeAnOrderOrAmmunition()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                intelMode: TechnicalBattleIntelMode.KnownFullStructure);
            var snapshot = scenario.Capture();
            var weapon = Loaded(snapshot);
            var spans = Aim(snapshot, weapon, Target).Spans;
            Assert.That(spans.Select(s => s.Kind), Is.EqualTo(new[]
                { Forecast.Unknown, Forecast.WithinLimits, Forecast.Unknown, Forecast.PossibleProtection }));
            Assert.That(spans[0].End.X, Is.EqualTo(-30m)); // Own envelope
            Assert.That(spans[1].End.X, Is.EqualTo(30m));  // Left-facing observed envelope
            Assert.That(spans[2].End.X, Is.EqualTo(31.5m)); // Declared grid origin plus its extent
            Assert.That(spans[3].End, Is.EqualTo(Target));
            for (int i = 1; i < spans.Count; i++)
                Assert.That(spans[i].Start, Is.EqualTo(spans[i - 1].End));
            Assert.That(Aim(snapshot, weapon, Target).Spans, Is.EqualTo(spans));
            Assert.That(scenario.TryConfirmPlanning(snapshot), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var active = scenario.Capture();
            Assert.That(active.OwnFirePlan, Is.Empty);
            Assert.That(Loaded(active).RemainingRounds, Is.EqualTo(8));
            Assert.That(Loaded(active).RecordedShotCount, Is.Zero);
        }

        [TestCase(TechnicalBattleIntelMode.KnownContact)]
        [TestCase(TechnicalBattleIntelMode.KnownPartialStructure)]
        public void NoProtectionInferredFromAnEnvelopeOrUndisclosedCompartment(TechnicalBattleIntelMode mode)
        {
            var snapshot = TechnicalBattleScenario.CreateWeaponSelectionScenario(intelMode: mode).Capture();
            var spans = Aim(snapshot, Loaded(snapshot), Target).Spans;
            Assert.That(spans.Select(s => s.Kind), Is.EqualTo(new[]
                { Forecast.Unknown, Forecast.WithinLimits, Forecast.Unknown }));
            Assert.That(spans.Last().Start.X, Is.EqualTo(30m));
            var empty = snapshot.Owned.Bastions.Single().WeaponRoster.Weapons
                .Single(item => item.HasMagazine && !item.HasAmmunitionForDefaultAction);
            Assert.That(Aim(snapshot, empty, Target).Spans.Single().Kind, Is.EqualTo(Forecast.Unknown));
        }

        [TestCase(TechnicalBattleIntelMode.SuspectedArea)]
        [TestCase(TechnicalBattleIntelMode.Unobserved)]
        public void DifferentHiddenHullsYieldTheSameUnknownPath(TechnicalBattleIntelMode mode)
        {
            var duel = TechnicalBattleScenario.CreateWeaponSelectionScenario(intelMode: mode).Capture();
            var assault = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                TechnicalBattleScenarioKind.AssaultBase, mode).Capture();
            var span = Aim(duel, Loaded(duel), Target).Spans.Single();
            Assert.That(span.Kind, Is.EqualTo(Forecast.Unknown));
            Assert.That(Aim(assault, Loaded(assault), Target).Spans.Single(), Is.EqualTo(span));
        }

        [TestCase(BattleAimKind.WorldPoint)]
        [TestCase(BattleAimKind.WorldArea)]
        [TestCase(BattleAimKind.ParticipantLocalPoint)]
        public void OnlyTheAimPlaneSuppliesApproachAndHullEvidence(BattleAimKind kind)
        {
            var snapshot = TechnicalBattleScenario.CreateWeaponSelectionScenario().Capture();
            var own = snapshot.Owned.Bastions.Single();
            var weapon = Loaded(snapshot);
            var targetId = Guid.NewGuid();
            var blockerId = Guid.NewGuid();
            var center = new BattlePosition(45m, 0m);
            var blocker = new BattleIntelContact(blockerId, center, 1, 1,
                new BattleGeometry(12m, 10m, BattleFacing.Left), plane: 2);
            var plan = new BattleIntelStructurePlan(1, 1, 12m, 10m, default,
                Array.Empty<BattleIntelModuleFootprint>(), new[] { new GridPosition(0, 0) },
                Array.Empty<GridPosition>());
            var structure = BattleIntelStructureObservation.FromBattle(blockerId, plan,
                BattleIntelStructureSource.ScenarioDisclosure, 1, 1);
            var area = new BattleIntelAreaObservation(Guid.NewGuid(),
                new BattleBounds(default, new BattlePosition(5m, 10m)), 1, 1, plane: 2);

            BattleIntelPresentationState Observe(int plane)
            {
                var target = new BattleIntelContact(targetId, center, 1, 1,
                    new BattleGeometry(4m, 10m, BattleFacing.Left), plane);
                return BattleIntelPresentationState.Capture(own.SideId, new BattleIntelSnapshot(own.SideId,
                    1, 1, new[] { target, blocker }, new[] { area }, Array.Empty<BattleIntelThreatObservation>(),
                    Array.Empty<BattleIntelCombatEventObservation>(), new[] { structure }));
            }

            var intel = Observe(3);
            var focus = TechnicalBattleSceneGeometry.GetIntelOutlines(intel).Single(o => o.ObservationId == targetId);
            var aim = new TechnicalBattleAimSelection();
            aim.Reconcile(own, weapon, intel, focus);
            Assert.That(aim.TrySetMode(kind), Is.True);
            Assert.That(kind == BattleAimKind.WorldArea
                ? aim.TrySetArea(new BattleBounds(Target, new BattlePosition(46m, 6m)))
                : aim.TrySetPoint(Target), Is.True);

            TechnicalBattleTrajectoryPrediction Predict(BattleIntelPresentationState state) =>
                TechnicalBattleTrajectoryPrediction.Build(snapshot.Owned, state,
                    snapshot.OwnGridLayouts.Single(), weapon, aim.Draft);

            // The plane-2 area and the overlapping known hull must not shorten the approach.
            var initial = Predict(intel).Spans;
            Assert.That(initial.Single(span => span.Kind == Forecast.WithinLimits).End.X,
                Is.EqualTo(43m).Within(0.0001m));
            Assert.That(initial.Any(span => span.Kind == Forecast.PossibleProtection), Is.False);

            // Re-evaluate the same draft against a fresh disclosure, without a new gesture.
            var updated = Predict(Observe(2)).Spans;
            if (kind == BattleAimKind.ParticipantLocalPoint)
            {
                Assert.That(updated.Single(span => span.Kind == Forecast.WithinLimits).End.X,
                    Is.EqualTo(0m).Within(0.0001m));
                Assert.That(updated.Last().Kind, Is.EqualTo(Forecast.PossibleProtection));
            }
            else
                Assert.That(updated.Single().Kind, Is.EqualTo(Forecast.Unknown));
        }

        [Test]
        public void AgedEvidenceLosesTheApproachAndHullEstimateAndCannotReviveALocalDraft()
        {
            var scenario = TechnicalBattleScenario.CreateWeaponSelectionScenario(
                intelMode: TechnicalBattleIntelMode.KnownFullStructure);
            var snapshot = scenario.Capture();
            var weapon = Loaded(snapshot);
            var selection = Select(snapshot, weapon, TechnicalBattleSceneGeometry.GetIntelOutlines(snapshot.Intel).Single());
            Assert.That(selection.TrySetMode(BattleAimKind.ParticipantLocalPoint), Is.True);
            Assert.That(selection.TrySetPoint(Target), Is.True);
            var initial = TechnicalBattleTrajectoryPrediction.Build(snapshot, weapon, selection.Draft);
            Assert.That(scenario.TryConfirmPlanning(snapshot), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            Assert.That(scenario.TryAdvancePhase(scenario.Capture()), Is.EqualTo(TechnicalBattlePlanningFailure.None));
            var aged = scenario.Capture();
            Assert.That(TechnicalBattleTrajectoryPrediction.Build(aged, weapon, selection.Draft), Is.Null);
            Assert.That(Aim(aged, weapon, Target).Spans.Single().Kind, Is.EqualTo(Forecast.Unknown));
            Assert.That(initial.Spans.Last().Kind, Is.EqualTo(Forecast.PossibleProtection));
        }

        [Test]
        public void NearestAreaPointAndInclusiveRangeUseTheLoadedRoundWithNoInventedDirection()
        {
            var snapshot = TechnicalBattleScenario.CreateWeaponSelectionScenario().Capture();
            var weapon = Loaded(snapshot);
            var launch = Aim(snapshot, weapon, Target).Spans.First().Start;
            Assert.That(Aim(snapshot, weapon, launch), Is.Null);
            var behind = new BattlePosition(launch.X - 1m, launch.Y);
            Assert.That(Aim(snapshot, weapon, behind).Spans.Single().Kind, Is.EqualTo(Forecast.Blocked));
            var point = new BattlePosition(launch.X + 110m, launch.Y);
            var selection = Select(snapshot, weapon);
            Assert.That(selection.TrySetMode(BattleAimKind.WorldArea), Is.True);
            Assert.That(selection.TrySetArea(new BattleBounds(new BattlePosition(point.X, point.Y - 1m),
                new BattlePosition(point.X + 30m, point.Y + 1m))), Is.True);
            var area = TechnicalBattleTrajectoryPrediction.Build(snapshot, weapon, selection.Draft);
            Assert.That(area.Spans.Last().End, Is.EqualTo(point));
            Assert.That(area.Spans.Any(s => s.Kind == Forecast.Blocked), Is.False);
            foreach (var x in new[] { point.X + 1m, decimal.MaxValue })
            {
                var far = new BattlePosition(x, point.Y);
                var tail = Aim(snapshot, weapon, far).Spans.Last();
                Assert.That(tail.Kind, Is.EqualTo(Forecast.Blocked));
                Assert.That(tail.Start, Is.EqualTo(point));
                Assert.That(tail.End, Is.EqualTo(far));
            }
        }

        [Test]
        public void EachExteriorWeaponStartsAtItsConfiguredAnchorAndRejectsAnotherMountsDraft()
        {
            var snapshot = TechnicalBattleScenario.CreateDeliveryScenario().Capture();
            var weapons = snapshot.Owned.Bastions.Single().WeaponRoster.Weapons;
            Assert.That(weapons.Count, Is.EqualTo(2));
            foreach (var weapon in weapons)
            {
                var selection = Select(snapshot, weapon);
                var target = new BattlePosition(45m, weapon.Position.Deck * 2m + 1m);
                Assert.That(selection.TrySetPoint(target), Is.True);
                var forecast = TechnicalBattleTrajectoryPrediction.Build(snapshot, weapon, selection.Draft);
                Assert.That(forecast.Spans.Select(s => s.Kind),
                    Is.EqualTo(new[] { Forecast.WithinLimits, Forecast.PossibleProtection }));
                Assert.That(forecast.Spans[0].Start, Is.EqualTo(new BattlePosition(-33m, target.Y)));
                Assert.That(forecast.Spans[0].End, Is.EqualTo(new BattlePosition(34.5m, target.Y)));
                var distant = Aim(snapshot, weapon, new BattlePosition(decimal.MaxValue, target.Y));
                Assert.That(distant.Spans.First(), Is.EqualTo(forecast.Spans[0]));
                Assert.That(distant.Spans[1].End, Is.EqualTo(new BattlePosition(55.5m, target.Y)));
                Assert.That(distant.Spans.Last().Kind, Is.EqualTo(Forecast.Blocked));
                var other = weapons.Single(item => item != weapon);
                Assert.That(TechnicalBattleTrajectoryPrediction.Build(snapshot, other, selection.Draft), Is.Null);
            }
        }
    }
}
