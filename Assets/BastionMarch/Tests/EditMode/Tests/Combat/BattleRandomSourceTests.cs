using System;
using BastionMarch.Simulation.Combat;
using NUnit.Framework;

namespace BastionMarch.Simulation.EditModeTests.Combat
{
    [TestFixture]
    public sealed class BattleRandomSourceTests
    {
        private static readonly Guid First = new Guid("00112233-4455-6677-8899-aabbccddeeff");
        private static readonly Guid Second = new Guid("ffeeddcc-bbaa-9988-7766-554433221100");
        private const uint Aim = BattleRandomSource.AimDeviationChannel;

        [Test]
        public void VersionOneMatchesStableReferenceVector()
        {
            var source = new BattleRandomSource(0UL);
            Assert.That(BattleRandomSource.AlgorithmVersion, Is.EqualTo(1U));
            Assert.That(source.SampleUInt64(1, 1, First, Aim), Is.EqualTo(0x3E1A66C16054E70FUL));
        }

        [Test]
        public void MaximumKeyValuesMatchStableReferenceVector()
        {
            var source = new BattleRandomSource(ulong.MaxValue);
            Assert.That(source.SampleUInt64(int.MaxValue, int.MaxValue, Second, uint.MaxValue, int.MaxValue),
                Is.EqualTo(0xAB2037F7A01FCAAEUL));
        }

        [Test]
        public void IndependentActionsDoNotConsumeEachOthersRandomSamples()
        {
            var source = new BattleRandomSource(42UL);
            ulong a = source.SampleUInt64(2, 1, First, Aim);
            ulong b = source.SampleUInt64(2, 1, Second, Aim);
            var restored = new BattleRandomSource(source.Seed);
            Assert.That(restored.SampleUInt64(2, 1, Second, Aim), Is.EqualTo(b));
            for (int i = 0; i < 20; i++)
                restored.SampleUInt64(2, 1, Second, Aim, i);
            Assert.That(restored.SampleUInt64(2, 1, First, Aim), Is.EqualTo(a));
        }

        [Test]
        public void EventKeyComponentsSeparateSamples()
        {
            var source = new BattleRandomSource(42UL);
            ulong original = source.SampleUInt64(2, 1, First, Aim, 0);
            Assert.That(new BattleRandomSource(43UL).SampleUInt64(2, 1, First, Aim, 0), Is.Not.EqualTo(original));
            Assert.That(source.SampleUInt64(3, 1, First, Aim, 0), Is.Not.EqualTo(original));
            Assert.That(source.SampleUInt64(2, 2, First, Aim, 0), Is.Not.EqualTo(original));
            Assert.That(source.SampleUInt64(2, 1, Second, Aim, 0), Is.Not.EqualTo(original));
            Assert.That(source.SampleUInt64(2, 1, First, 2U, 0), Is.Not.EqualTo(original));
            Assert.That(source.SampleUInt64(2, 1, First, Aim, 1), Is.Not.EqualTo(original));
        }

        [Test]
        public void UnitSamplesStayInHalfOpenIntervalAndMatchRawBits()
        {
            var source = new BattleRandomSource(123UL);
            for (int i = 0; i < 256; i++)
            {
                double sample = source.SampleUnit(1, 1, First, Aim, i);
                ulong raw = source.SampleUInt64(1, 1, First, Aim, i);
                Assert.That(sample, Is.GreaterThanOrEqualTo(0d).And.LessThan(1d));
                Assert.That(sample, Is.EqualTo((raw >> 11) / 9007199254740992d));
            }
        }

        [Test]
        public void InvalidEventKeysAreRejected()
        {
            var source = new BattleRandomSource(0UL);
            Assert.Throws<ArgumentOutOfRangeException>(() => source.SampleUInt64(0, 1, First, Aim));
            Assert.Throws<ArgumentOutOfRangeException>(() => source.SampleUInt64(1, 0, First, Aim));
            Assert.Throws<ArgumentException>(() => source.SampleUInt64(1, 1, Guid.Empty, Aim));
            Assert.Throws<ArgumentOutOfRangeException>(() => source.SampleUInt64(1, 1, First, 0U));
            Assert.Throws<ArgumentOutOfRangeException>(() => source.SampleUInt64(1, 1, First, Aim, -1));
        }
    }
}
