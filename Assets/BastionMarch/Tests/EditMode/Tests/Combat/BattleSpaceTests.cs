using System;
using System.Collections.Generic;
using System.Linq;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleSpaceTests
    {
        private static readonly Guid FirstSide = new Guid("10000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondSide = new Guid("10000000-0000-0000-0000-000000000002");
        private static readonly Guid FirstId = new Guid("20000000-0000-0000-0000-000000000001");
        private static readonly Guid SecondId = new Guid("20000000-0000-0000-0000-000000000002");

        [Test]
        public void PositionPreservesFractionalAndNegativeCoordinates()
        {
            var position = new BattlePosition(-12.75m, 4.125m);

            Assert.That(position.X, Is.EqualTo(-12.75m));
            Assert.That(position.Y, Is.EqualTo(4.125m));
        }

        [Test]
        public void PositionEqualityUsesBothCoordinates()
        {
            var position = new BattlePosition(1.25m, 2.5m);
            var same = new BattlePosition(1.250m, 2.50m);

            Assert.That(position == same, Is.True);
            Assert.That(position.GetHashCode(), Is.EqualTo(same.GetHashCode()));
            Assert.That(position != new BattlePosition(1.25m, 2.6m), Is.True);
            Assert.That(position != new BattlePosition(1.26m, 2.5m), Is.True);
        }

        [Test]
        public void DistanceUsesBothAxesAndIsSymmetric()
        {
            var first = new BattlePosition(-1.5m, 2m);
            var second = new BattlePosition(1.5m, 6m);

            Assert.That(first.DistanceTo(second), Is.EqualTo(5.0).Within(0.000001));
            Assert.That(second.DistanceTo(first), Is.EqualTo(5.0).Within(0.000001));
            Assert.That(first.DistanceTo(first), Is.Zero);
        }

        [Test]
        public void DistancePreservesSmallOffsetsAtLargeCoordinates()
        {
            var first = new BattlePosition(100000000000000000000m, 0m);
            var second = new BattlePosition(100000000000000000000.5m, 0m);

            Assert.That(first.DistanceTo(second), Is.EqualTo(0.5).Within(0.000001));
        }

        [Test]
        public void OppositeExtremeCoordinatesDoNotOverflow()
        {
            var first = new BattlePosition(decimal.MinValue, 0m);
            var second = new BattlePosition(decimal.MaxValue, 0m);

            double distance = first.DistanceTo(second);

            Assert.That(double.IsInfinity(distance), Is.False);
            Assert.That(distance, Is.GreaterThan((double)decimal.MaxValue));
        }

        [Test]
        public void BastionParticipantReusesExistingIdentityAndInstance()
        {
            var bastion = new Bastion(FirstId, "Test bastion", 2, 1);
            var position = new BattlePosition(120.5m, 8m);
            var participant = BattleParticipant.FromBastion(bastion, FirstSide, position);

            Assert.That(participant.Id, Is.EqualTo(bastion.Id));
            Assert.That(participant.Name, Is.EqualTo(bastion.Name));
            Assert.That(participant.SideId, Is.EqualTo(FirstSide));
            Assert.That(participant.Position, Is.EqualTo(position));
            Assert.That(participant.Bastion, Is.SameAs(bastion));
        }

        [Test]
        public void StandaloneParticipantDoesNotRequireBastionGrid()
        {
            var participant = CreateParticipant(SecondId, SecondSide, 3500m, 0m);

            Assert.That(participant.Bastion, Is.Null);
            Assert.That(participant.SideId, Is.EqualTo(SecondSide));
            Assert.That(participant.Position.X, Is.EqualTo(3500m));
        }

        [Test]
        public void InvalidParticipantIdentityIsRejected()
        {
            Assert.Throws<ArgumentException>(() => CreateParticipant(Guid.Empty, FirstSide, 0m, 0m));
            Assert.Throws<ArgumentException>(() => CreateParticipant(FirstId, Guid.Empty, 0m, 0m));
            Assert.Throws<ArgumentException>(() => new BattleParticipant(FirstId, FirstSide, " ", default));
            Assert.Throws<ArgumentNullException>(() => BattleParticipant.FromBastion(null, FirstSide, default));
        }

        [Test]
        public void SpaceContainsMultipleSidesAndTypes()
        {
            var bastion = new Bastion(FirstId, "Test bastion", 2, 1);
            var first = BattleParticipant.FromBastion(bastion, FirstSide, new BattlePosition(0m, 0m));
            var second = CreateParticipant(SecondId, SecondSide, 3000m, 4000m);
            var third = CreateParticipant(Guid.NewGuid(), SecondSide, 6000m, 0m);
            var space = new BattleSpace(new[] { second, third, first });

            Assert.That(space.ParticipantCount, Is.EqualTo(3));
            Assert.That(space.TryGetParticipant(FirstId, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(first));
            Assert.That(space.GetDistance(FirstId, SecondId), Is.EqualTo(5000.0).Within(0.000001));
            Assert.That(space.GetDistance(SecondId, FirstId), Is.EqualTo(5000.0).Within(0.000001));
        }

        [Test]
        public void ParticipantOrderIsIndependentOfInputOrder()
        {
            var first = CreateParticipant(FirstId, FirstSide, 0m, 0m);
            var second = CreateParticipant(SecondId, SecondSide, 5m, 0m);
            var forward = new BattleSpace(new[] { first, second });
            var reverse = new BattleSpace(new[] { second, first });

            Assert.That(reverse.Participants.Select(item => item.Id), Is.EqualTo(forward.Participants.Select(item => item.Id)));
            Assert.That(reverse.Participants[0].Id, Is.EqualTo(FirstId));
        }

        [Test]
        public void SpaceCopiesInputCollectionAndExposesReadOnlyRoster()
        {
            var participant = CreateParticipant(FirstId, FirstSide, 0m, 0m);
            var input = new List<BattleParticipant> { participant };
            var space = new BattleSpace(input);

            input.Clear();

            Assert.That(space.ParticipantCount, Is.EqualTo(1));
            Assert.That(space.Participants[0], Is.SameAs(participant));
            Assert.Throws<NotSupportedException>(() => ((IList<BattleParticipant>)space.Participants).Clear());
        }

        [Test]
        public void DuplicateIdentityIsRejectedAcrossDifferentSides()
        {
            var first = CreateParticipant(FirstId, FirstSide, 0m, 0m);
            var duplicate = CreateParticipant(FirstId, SecondSide, 5m, 0m);

            Assert.Throws<ArgumentException>(() => new BattleSpace(new[] { first, duplicate }));
        }

        [Test]
        public void NullAndEmptyRostersAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => new BattleSpace(null));
            Assert.Throws<ArgumentException>(() => new BattleSpace(Array.Empty<BattleParticipant>()));
            Assert.Throws<ArgumentException>(() => new BattleSpace(new BattleParticipant[] { null }));
        }

        [Test]
        public void UnknownParticipantCannotProduceDistance()
        {
            var space = new BattleSpace(new[] { CreateParticipant(FirstId, FirstSide, 0m, 0m) });

            Assert.That(space.TryGetParticipant(SecondId, out var missing), Is.False);
            Assert.That(missing, Is.Null);
            Assert.Throws<KeyNotFoundException>(() => space.GetDistance(FirstId, SecondId));
            Assert.Throws<KeyNotFoundException>(() => space.GetDistance(SecondId, FirstId));
        }

        private static BattleParticipant CreateParticipant(Guid id, Guid side, decimal x, decimal y)
        {
            return new BattleParticipant(id, side, "Test participant", new BattlePosition(x, y));
        }
    }
}
