using System;
using System.Linq;
using BastionMarch.Presentation.Battle;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using NUnit.Framework;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class StationaryBasePresentationTests
    {
        [Test]
        public void OwnBaseUsesSharedGridProjectionWithoutDisclosingForeignBaseKindOrGrid()
        {
            Guid owner = Guid.NewGuid();
            Guid other = Guid.NewGuid();
            var own = BattleParticipant.FromStationaryBase(new Bastion("Own base", 4, 3), owner,
                new BattlePosition(0m, 0m), new BattleGeometry(40m, 30m, BattleFacing.Right));
            var mobile = BattleParticipant.FromBastion(new Bastion("Own bastion", 2, 1), owner,
                new BattlePosition(60m, 0m), new BattleGeometry(20m, 10m, BattleFacing.Right));
            var enemy = BattleParticipant.FromStationaryBase(new Bastion("Foreign base", 5, 3), other,
                new BattlePosition(200m, 0m), new BattleGeometry(50m, 30m, BattleFacing.Left));
            var battle = new BattleTurnCoordinator(new BattleSpace(new[] { own, mobile, enemy }),
                InitialBrigadeWorkProfiles.CreateCatalog(), 2);

            var snapshot = OwnedBattlePresentationState.Capture(battle, owner, new[] { own.Id, enemy.Id });
            Assert.That(snapshot.Bastions.Count, Is.EqualTo(2));
            Assert.That(snapshot.TryGetBastion(own.Id, out var ownBase), Is.True);
            Assert.That(ownBase.Kind, Is.EqualTo(BattleParticipantKind.StationaryBase));
            Assert.That(ownBase.Bastion.Width, Is.EqualTo(4));
            Assert.That(ownBase.Bastion.DeckCount, Is.EqualTo(3));
            Assert.That(ownBase.BrigadeTasks, Is.Not.Null);
            Assert.That(BattleParticipantCoordinateProjection.TryCreate(ownBase, out var mapping), Is.True);
            Assert.That(mapping.Width, Is.EqualTo(40m));
            Assert.That(mapping.TryGetBattleBounds(out var bounds), Is.True);
            Assert.That(bounds.Min, Is.EqualTo(new BattlePosition(-20m, 0m)));
            Assert.That(bounds.Max, Is.EqualTo(new BattlePosition(20m, 30m)));
            Assert.That(snapshot.TryGetBastion(mobile.Id, out var ownMobile), Is.True);
            Assert.That(ownMobile.Kind, Is.EqualTo(BattleParticipantKind.MobileBastion));
            Assert.That(snapshot.TryGetBastion(enemy.Id, out _), Is.False);
            Assert.That(snapshot.ExternalRoster.Participants, Is.Empty);

            // Observation of its pose discloses only the supplied contact.
            var intel = BattleIntelPresentationState.Capture(owner, new BattleIntelSnapshot(owner, 1, 1,
                new[] { new BattleIntelContact(enemy.Id, enemy.Position, 1, 1, enemy.Geometry) }));
            Assert.That(intel.Contacts.Single().ParticipantId, Is.EqualTo(enemy.Id));
            Assert.That(intel.Contacts.Single().ObservedWidth, Is.EqualTo(50m));
            Assert.That(snapshot.TryGetBastion(enemy.Id, out _), Is.False);
        }
    }
}
