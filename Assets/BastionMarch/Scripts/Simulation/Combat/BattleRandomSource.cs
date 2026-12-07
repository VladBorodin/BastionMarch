using System;
using System.Security.Cryptography;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Stateless, keyed random samples for authoritative battle resolution.
    /// Identical version, seed and event key produce identical values.
    /// No mutable sequence is shared between actions or preview requests.
    /// </summary>
    public sealed class BattleRandomSource
    {
        public const uint AlgorithmVersion = 1;
        public const uint AimDeviationChannel = 1;

        public ulong Seed { get; }

        public BattleRandomSource(ulong seed)
        {
            Seed = seed;
        }

        public ulong SampleUInt64(int turnNumber, int actionPhase, Guid actionId,
            uint channel, int sampleIndex = 0)
        {
            if (turnNumber <= 0)
                throw new ArgumentOutOfRangeException(nameof(turnNumber));
            if (actionPhase <= 0)
                throw new ArgumentOutOfRangeException(nameof(actionPhase));
            if (actionId == Guid.Empty)
                throw new ArgumentException("Action id cannot be empty.", nameof(actionId));
            if (channel == 0)
                throw new ArgumentOutOfRangeException(nameof(channel));
            if (sampleIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(sampleIndex));

            // Versioned binary key: little-endian integers and the stable
            // .NET Guid.ToByteArray representation, not runtime hash codes.
            var key = new byte[44];
            WriteLittleEndian(key, 0, AlgorithmVersion, 4);
            WriteLittleEndian(key, 4, Seed, 8);
            WriteLittleEndian(key, 12, (uint)turnNumber, 4);
            WriteLittleEndian(key, 16, (uint)actionPhase, 4);
            Array.Copy(actionId.ToByteArray(), 0, key, 20, 16);
            WriteLittleEndian(key, 36, channel, 4);
            WriteLittleEndian(key, 40, (uint)sampleIndex, 4);

            byte[] hash;
            using (var sha = SHA256.Create())
                hash = sha.ComputeHash(key);

            ulong value = 0;
            for (int i = 0; i < 8; i++)
                value |= (ulong)hash[i] << (8 * i);
            return value;
        }

        public double SampleUnit(int turnNumber, int actionPhase, Guid actionId,
            uint channel, int sampleIndex = 0)
        {
            // Exactly 53 random bits, mapped to [0, 1). The upper endpoint
            // cannot be rounded to 1 by the conversion to double.
            ulong bits = SampleUInt64(turnNumber, actionPhase, actionId, channel, sampleIndex) >> 11;
            return bits * (1d / 9007199254740992d);
        }

        private static void WriteLittleEndian(byte[] destination, int offset, ulong value, int byteCount)
        {
            for (int i = 0; i < byteCount; i++)
                destination[offset + i] = (byte)((value >> (8 * i)) & 0xFFUL);
        }
    }
}
