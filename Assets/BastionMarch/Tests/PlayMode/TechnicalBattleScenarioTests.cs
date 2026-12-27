using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Turns;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class TechnicalBattleScenarioTests
    {
        [Test]
        public void DuelCreatesOnlyOwnGridAndExplicitlyDesignatedExternalInThePlayerProjection()
        {
            var scenario = TechnicalBattleScenario.Create();
            var state = scenario.Capture();
            Assert.That(state.Owned.ViewingSideId, Is.EqualTo(state.Intel.ViewingSideId));
            Assert.That(state.Owned.Phase.TurnNumber, Is.EqualTo(1));
            Assert.That(state.Owned.Phase.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(state.Owned.Phase.ActionPhaseCount, Is.EqualTo(2));
            Assert.That(state.Owned.Phase.CurrentActionPhase, Is.Null);
            Assert.That(state.Intel.ReferenceTurnNumber, Is.EqualTo(1));
            Assert.That(state.Intel.ReferenceActionPhase, Is.EqualTo(1));

            Assert.That(state.Owned.Bastions.Count, Is.EqualTo(1));
            var own = state.Owned.Bastions.Single();
            Assert.That(own.Kind, Is.EqualTo(BattleParticipantKind.MobileBastion));
            Assert.That(own.Bastion.Name, Is.EqualTo("technical-own"));
            Assert.That(own.Bastion.Width, Is.EqualTo(9));
            Assert.That(own.Bastion.DeckCount, Is.EqualTo(4));
            Assert.That(own.Bastion.Brigades.Count, Is.EqualTo(4));
            Assert.That(own.Position, Is.EqualTo(new BattlePosition(-45m, 0m)));
            Assert.That(own.Facing, Is.EqualTo(BattleFacing.Right));
            Assert.That(own.Width, Is.EqualTo(30m));
            Assert.That(own.Height, Is.EqualTo(12m));

            var external = state.Owned.ExternalRoster.Participants.Single();
            Assert.That(external.SideId, Is.EqualTo(state.Owned.ViewingSideId));
            Assert.That(external.Position, Is.EqualTo(new BattlePosition(-20m, 0m)));
            Assert.That(external.Width, Is.EqualTo(2m));
            Assert.That(external.Height, Is.EqualTo(1.5m));
            Assert.That(state.OwnExternalVisualProfiles.Count, Is.EqualTo(1));
            Assert.That(state.OwnExternalVisualProfiles[external.ParticipantId],
                Is.EqualTo(TechnicalBattleScenario.ExternalVisualProfileKey));
            Assert.That(state.OwnExternalVisualProfiles.ContainsKey(own.ParticipantId), Is.False);

            var enemy = state.Intel.Contacts.Single();
            Assert.That(enemy.ObservedPosition, Is.EqualTo(new BattlePosition(45m, 0m)));
            Assert.That(enemy.ObservedFacing, Is.EqualTo(BattleFacing.Left));
            Assert.That(enemy.ObservedWidth, Is.EqualTo(30m));
            Assert.That(enemy.ObservedHeight, Is.EqualTo(12m));
            Assert.That(state.Owned.TryGetBastion(enemy.ParticipantId, out _), Is.False);
            Assert.That(state.OwnExternalVisualProfiles.ContainsKey(enemy.ParticipantId), Is.False);
            Assert.That(state.Intel.Areas, Is.Empty);
            Assert.That(state.Intel.Threats, Is.Empty);
            Assert.That(state.Intel.CombatEvents, Is.Empty);
        }

        [TestCase(TechnicalBattleScenarioKind.BastionDuel)]
        [TestCase(TechnicalBattleScenarioKind.AssaultBase)]
        [TestCase(TechnicalBattleScenarioKind.DefendBase)]
        public void ExplicitWeaponFixtureHasLoadedEmptyAndEnergyMountsWithoutForeignRoster(TechnicalBattleScenarioKind kind)
        {
            Assert.That(TechnicalBattleScenario.Create(kind).Capture().Owned.Bastions.Single().WeaponRoster.Weapons,
                Is.Empty);
            var state = TechnicalBattleScenario.CreateWeaponSelectionScenario(kind,
                TechnicalBattleIntelMode.Unobserved).Capture();
            var own = state.Owned.Bastions.Single();
            var weapons = own.WeaponRoster.Weapons;
            Assert.That(weapons.Count, Is.EqualTo(3));
            Assert.That(weapons.Select(item => item.ModuleId).Distinct().Count(), Is.EqualTo(2));
            Assert.That(weapons.Count(item => item.HasAmmunitionForDefaultAction), Is.EqualTo(1));
            Assert.That(weapons.Count(item => item.HasMagazine && item.LoadedAmmunitionId == null), Is.EqualTo(1));
            var energy = weapons.Single(item => !item.HasMagazine);
            Assert.That(energy.EnergyPerShot, Is.GreaterThan(0));
            Assert.That(energy.RemainingRounds, Is.Null);
            Assert.That(weapons.All(item => own.Bastion.TryGetModule(item.ModuleId, out _)), Is.True);
            Assert.That(state.Intel.Contacts, Is.Empty);
            Assert.That(state.Owned.Phase.Stage, Is.EqualTo(TurnStage.Planning));
        }

        [Test]
        public void GridMappingIsExplicitAndIncludesClearanceForExteriorTracks()
        {
            var state = TechnicalBattleScenario.Create().Capture();
            var bastion = state.Owned.Bastions.Single();
            var grid = state.OwnGridLayouts.Single();
            Assert.That(grid.ParticipantId, Is.EqualTo(bastion.ParticipantId));
            Assert.That(grid.CellWidth, Is.EqualTo(3m));
            Assert.That(grid.DeckHeight, Is.EqualTo(2m));
            Assert.That(grid.LocalGridOrigin, Is.EqualTo(new BattlePosition(1.5m, 2m)));
            Assert.That(grid.LocalGridBounds.Min, Is.EqualTo(grid.LocalGridOrigin));
            Assert.That(grid.LocalGridBounds.Max, Is.EqualTo(new BattlePosition(28.5m, 10m)));
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(bastion, out var projection), Is.True);
            Assert.That(projection.TryLocalBoundsToBattle(grid.LocalGridBounds, out var battleBounds), Is.True);
            Assert.That(battleBounds.Min, Is.EqualTo(new BattlePosition(-58.5m, 2m)));
            Assert.That(battleBounds.Max, Is.EqualTo(new BattlePosition(-31.5m, 10m)));
            Assert.That(bastion.Bastion.ExteriorAttachmentCount, Is.GreaterThan(0));
            Assert.That(state.OwnGridLayouts.Count, Is.EqualTo(1));
        }

        [Test]
        public void BaseAssaultDisclosesOnlyTheDeclaredContactAndDefenceUsesOwnStationaryStructure()
        {
            var assault = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase).Capture();
            Assert.That(assault.Owned.Bastions.Single().Kind, Is.EqualTo(BattleParticipantKind.MobileBastion));
            Assert.That(assault.Intel.Contacts.Single().ObservedWidth, Is.EqualTo(24m));
            Assert.That(assault.Intel.Contacts.Single().ObservedHeight, Is.EqualTo(8m));
            Assert.That(assault.Owned.TryGetBastion(assault.Intel.Contacts.Single().ParticipantId, out _), Is.False);

            var defence = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.DefendBase).Capture();
            var own = defence.Owned.Bastions.Single();
            Assert.That(own.Kind, Is.EqualTo(BattleParticipantKind.StationaryBase));
            Assert.That(own.Bastion.Width, Is.EqualTo(7));
            Assert.That(own.Bastion.DeckCount, Is.EqualTo(3));
            Assert.That(own.Bastion.ModuleCount, Is.EqualTo(5));
            Assert.That(own.Bastion.Brigades.Count, Is.EqualTo(1));
            Assert.That(own.Bastion.ExteriorAttachmentCount, Is.Zero);
            Assert.That(defence.OwnGridLayouts.Single().LocalGridOrigin, Is.EqualTo(new BattlePosition(1.5m, 0m)));
            Assert.That(defence.OwnGridLayouts.Single().LocalGridBounds.Max, Is.EqualTo(new BattlePosition(22.5m, 6m)));
            Assert.That(defence.Intel.Contacts.Single().ObservedWidth, Is.EqualTo(30m));
        }

        [Test]
        public void SuspectedAreaAndUnknownModeDoNotCreateForeignContactOrGrid()
        {
            var area = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.BastionDuel,
                TechnicalBattleIntelMode.SuspectedArea).Capture();
            Assert.That(area.Intel.Contacts, Is.Empty);
            Assert.That(area.Intel.Areas.Count, Is.EqualTo(1));
            Assert.That(area.Intel.Areas.Single().Source, Is.EqualTo(BattleIntelAreaSource.Reconnaissance));
            var areaId = area.Intel.Areas.Single().AreaId;
            Assert.That(area.Intel.TryGetContact(areaId, out _), Is.False);
            Assert.That(area.Intel.EstimateAim(BattleAimTarget.AtParticipant(areaId, default)).Status,
                Is.EqualTo(BattleIntelAimStatus.UnknownContact));
            Assert.That(area.Owned.Bastions.Count, Is.EqualTo(1));
            Assert.That(area.OwnGridLayouts.Count, Is.EqualTo(1));

            var unknown = TechnicalBattleScenario.Create(TechnicalBattleScenarioKind.AssaultBase,
                TechnicalBattleIntelMode.Unobserved).Capture();
            Assert.That(unknown.Intel.Contacts, Is.Empty);
            Assert.That(unknown.Intel.Areas, Is.Empty);
            Assert.That(unknown.Owned.Bastions.Count, Is.EqualTo(1));
            Assert.That(unknown.Owned.ExternalRoster.Participants.Count, Is.EqualTo(1));
        }

        [Test]
        public void RefreshIsReadOnlyAndNewScenarioHasIndependentIdentity()
        {
            var scenario = TechnicalBattleScenario.Create();
            var first = scenario.Capture();
            var refresh = scenario.Capture();
            Assert.That(refresh.Owned.Bastions.Single().ParticipantId, Is.EqualTo(first.Owned.Bastions.Single().ParticipantId));
            Assert.That(refresh.Intel.Contacts.Single().ParticipantId, Is.EqualTo(first.Intel.Contacts.Single().ParticipantId));
            Assert.That(refresh.Owned.Phase.Stage, Is.EqualTo(TurnStage.Planning));
            Assert.That(refresh.Owned.Phase.TurnNumber, Is.EqualTo(1));
            Assert.Throws<NotSupportedException>(() => ((IList<TechnicalBattleGridLayout>)first.OwnGridLayouts).Clear());
            Assert.Throws<NotSupportedException>(() => ((IDictionary<Guid, string>)first.OwnExternalVisualProfiles).Clear());

            var another = TechnicalBattleScenario.Create().Capture();
            Assert.That(another.Owned.ViewingSideId, Is.Not.EqualTo(first.Owned.ViewingSideId));
            Assert.That(another.Owned.Bastions.Single().ParticipantId, Is.Not.EqualTo(first.Owned.Bastions.Single().ParticipantId));
            Assert.That(another.Owned.Bastions.Single().Bastion.Width, Is.EqualTo(first.Owned.Bastions.Single().Bastion.Width));
            Assert.That(another.Owned.Bastions.Single().Position, Is.EqualTo(first.Owned.Bastions.Single().Position));
        }

        [Test]
        public void InvalidFixtureOptionsAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => TechnicalBattleScenario.Create((TechnicalBattleScenarioKind)99));
            Assert.Throws<ArgumentOutOfRangeException>(() => TechnicalBattleScenario.Create(
                TechnicalBattleScenarioKind.BastionDuel, (TechnicalBattleIntelMode)99));
        }
    }
}
