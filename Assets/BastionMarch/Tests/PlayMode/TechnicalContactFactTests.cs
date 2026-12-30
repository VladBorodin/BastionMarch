using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;
using Result = BastionMarch.Presentation.Battle.TechnicalBattlePlanningFailure;

namespace BastionMarch.Presentation.PlayModeTests
{
    public sealed class TechnicalContactFactTests
    {
        private TechnicalBattleScenario _scenario;
        private TechnicalBattleScenarioSnapshot _state;

        private void Apply(Result command)
        {
            Assert.That(command, Is.EqualTo(Result.None));
            _state = _scenario.Capture();
        }

        private void Advance()
        {
            var old = _state;
            Apply(_scenario.TryAdvancePhase(old));
            Assert.That(_scenario.TryAdvancePhase(old), Is.EqualTo(Result.StaleSnapshot));
            var history = _state.ContactHistory;
            _state = _scenario.Capture();
            Assert.That(_state.ContactHistory, Is.SameAs(history));
        }

        private void Fire(bool visible = true)
        {
            _scenario = TechnicalBattleScenario.CreateDeliveryScenario(visible);
            _state = _scenario.Capture();
            for (int turn = 1; turn <= 2; turn++)
            {
                if (turn == 2)
                    Apply(_scenario.TryBeginNextTurn(_state));
                var own = _state.Owned.Bastions.Single();
                foreach (var weapon in own.WeaponRoster.Weapons)
                {
                    var aim = new TechnicalBattleAimSelection();
                    aim.Reconcile(own, weapon, _state.Intel, null);
                    Assert.That(aim.TrySetPoint(new BattlePosition(45m, weapon.HasMagazine ? 5m : 3m)), Is.True);
                    var crew = own.Bastion.Brigades.Single(b => b.CurrentModuleId == weapon.ModuleId).BrigadeId;
                    if (turn == 1)
                    {
                        Apply(_scenario.TryQueuePreparation(_state, aim.Draft, 1, crew));
                        Apply(_scenario.TryQueuePreparation(_state, aim.Draft, 2, crew));
                    }
                    else
                        Apply(_scenario.TryQueueFire(_state, aim.Draft, 1, crew));
                }
                Apply(_scenario.TryConfirmPlanning(_state));
                Assert.That(_state.ContactHistory, Is.Empty);
                Advance();
                if (turn == 1)
                    Advance();
            }
        }

        private void ResolveSalvo()
        {
            Advance();
            Apply(_scenario.TryBeginNextTurn(_state));
            Apply(_scenario.TryConfirmPlanning(_state));
            Advance();
        }

        [Test]
        public void CoincidentRoundsSharePointsButHaveSeparateKeysAndAFrozenReportAcrossTurns()
        {
            Fire();
            var first = _state.ContactHistory;
            Assert.That(first.Single(), Is.EqualTo(_state.LastDelivery.Contacts.Single()));
            Assert.That(first[0].Point, Is.EqualTo(new BattlePosition(34.5m, 3m)));
            Assert.That(first[0].Id.TurnNumber, Is.EqualTo(2));
            ResolveSalvo();

            var frame = _state.LastDelivery;
            Assert.That(frame.Contacts, Has.Count.EqualTo(2));
            Assert.That(frame.Contacts.Select(c => c.Id.Delivery.IndividualIndex), Is.EquivalentTo(new[] { 0, 1 }));
            Assert.That(frame.Contacts.Select(c => c.Id).Distinct().Count(), Is.EqualTo(2));
            foreach (var contact in frame.Contacts)
            {
                Assert.That(contact.Point, Is.EqualTo(new BattlePosition(34.5m, 5m)));
                Assert.That(contact.Id.TurnNumber, Is.EqualTo(3));
                Assert.That(contact.Id.ActionPhase, Is.EqualTo(1));
                Assert.That(contact.Id.Delivery.LaunchTurn, Is.EqualTo(2));
                Assert.That(contact.Id.Occurrence, Is.Zero);
                Assert.That(contact.Kind, Is.EqualTo(BattleProtectionContactKind.StructuralBoundary));
                Assert.That(frame.Traces.Single(t => t.Id.Equals(contact.Id.Delivery)).Contacts.Single(),
                    Is.EqualTo(contact));
            }

            var all = _state.ContactHistory;
            Assert.That(first, Has.Count.EqualTo(1));
            Assert.That(all, Is.EqualTo(first.Concat(frame.Contacts)));
            Assert.Throws<NotSupportedException>(() => ((IList<TechnicalBattleDeliveryContact>)all).Clear());
            Advance();
            Assert.That(_state.LastDelivery, Is.Null);
            Assert.That(_state.ContactHistory, Is.SameAs(all));
            Apply(_scenario.TryBeginNextTurn(_state));
            Assert.That(_state.ContactHistory, Is.SameAs(all));
        }

        [Test]
        public void IdentityIncludesObservationTimeKindAndOccurrenceWithinTheSameDelivery()
        {
            Fire();
            var key = _state.ContactHistory.Single().Id;
            TechnicalBattleContactId Id(int turn = 2, int phase = 1, int occurrence = 0,
                BattleProtectionContactKind kind = BattleProtectionContactKind.StructuralBoundary) =>
                new TechnicalBattleContactId(key.Delivery, turn, phase, kind, occurrence);
            Assert.That(Id(), Is.EqualTo(key));
            Assert.That(new[] { key, Id(turn: 3), Id(phase: 2), Id(occurrence: 1),
                Id(kind: BattleProtectionContactKind.Shield) }.Distinct().Count(), Is.EqualTo(5));
        }

        [Test]
        public void NoDisclosureMeansNoPulseOrReportIncludingOnTheNextTurn()
        {
            Fire(false);
            var effects = new TechnicalBattleContactEffects();
            void VerifyHidden()
            {
                Assert.That(_state.LastDelivery, Is.Null);
                Assert.That(_state.ContactHistory, Is.Empty);
                effects.Sample(_state.LastDelivery, 0f, true);
                Assert.That(effects.Active, Is.Empty);
            }
            Assert.That(_state.OwnFireOutcomes.Count, Is.EqualTo(2));
            VerifyHidden();
            ResolveSalvo();
            VerifyHidden();
            Advance();
            VerifyHidden();
        }

        [Test]
        public void ClearRepeatAndDisableCannotReplayTheBatchOrAffectItsReport()
        {
            Fire();
            var effects = new TechnicalBattleContactEffects();
            var beam = _state.LastDelivery;
            effects.Sample(beam, 2f, true);
            Assert.That(effects.Active.Single(), Is.EqualTo(_state.ContactHistory.Single()));
            _state = _scenario.Capture();
            effects.Sample(_state.LastDelivery, 2.3f, true);
            Assert.That(effects.Progress, Is.GreaterThan(0f).And.LessThan(1f));
            effects.Clear();
            effects.Sample(beam, 2.4f, true);
            Assert.That(effects.Active, Is.Empty);
            ResolveSalvo();
            var frame = _state.LastDelivery;
            effects.Sample(frame, 3f, true);
            Assert.That(effects.Active, Is.SameAs(frame.Contacts));
            Assert.That(effects.Active, Is.EqualTo(_state.ContactHistory.Skip(1)));
            effects.Sample(frame, 3.1f, false);
            effects.Sample(frame, 3.2f, true);
            Assert.That(effects.Active, Is.Empty);
            Assert.That(_state.ContactHistory, Has.Count.EqualTo(3));
        }

        [Test]
        public void SuppressedOrExpiredPulsesDoNotStartOnARefresh()
        {
            Fire();
            var effects = new TechnicalBattleContactEffects();
            effects.Sample(_state.LastDelivery, 0f, false);
            effects.Sample(_state.LastDelivery, 0.1f, true);
            Assert.That(effects.Active, Is.Empty);
            ResolveSalvo();
            effects.Sample(_state.LastDelivery, 1f, true);
            Assert.That(effects.Active, Has.Count.EqualTo(2));
            effects.Sample(_state.LastDelivery, 2f, true);
            effects.Sample(_state.LastDelivery, 3f, true);
            Assert.That(effects.Active, Is.Empty);
            Assert.That(_state.ContactHistory, Has.Count.EqualTo(3));
        }
    }
}
