#nullable enable

using System;
using System.Globalization;
using System.Security.Cryptography;

namespace com.heynow.games {
    /// <summary>
    /// Deterministic random number generator owned by GameEngine.
    /// Implementations must be copyable so engine state can include the generator.
    /// </summary>
    public interface IGameRng {
        /// <summary>
        /// Returns a uniformly distributed integer in [0, maxValue).
        /// </summary>
        int Next(int maxValue);

        /// <summary>
        /// Returns an independent copy of this generator at the same point in its stream.
        /// </summary>
        IGameRng Clone();
    }

    /// <summary>
    /// Self-contained SplitMix64 generator with serializable 64-bit state.
    /// Pure unsigned 64-bit arithmetic ensures identical output across .NET, Mono,
    /// and Unity WebGL/IL2CPP for the same seed.
    /// </summary>
    public sealed class GameRng : IGameRng {
        public const string AlgorithmName = "splitmix64";

        public ulong State { get; private set; }

        public string StateHex => State.ToString("x16", CultureInfo.InvariantCulture);

        public GameRng(int seed) {
            State = unchecked((ulong)(long)seed);
        }

        public GameRng(ulong state) {
            State = state;
        }

        public static GameRng FromStateHex(string stateHex) {
            if (string.IsNullOrWhiteSpace(stateHex)) {
                throw new ArgumentException("RNG state hex string is empty.", nameof(stateHex));
            }
            if (!ulong.TryParse(stateHex.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong state)) {
                throw new FormatException($"Invalid RNG state hex '{stateHex}'.");
            }
            return new GameRng(state);
        }

        /// <summary>
        /// Generates a non-deterministic 32-bit seed using a cryptographic RNG
        /// so unseeded games never depend on the platform RNG class.
        /// </summary>
        public static int CreateRandomSeed() {
            var bytes = new byte[4];
            using (var rng = RandomNumberGenerator.Create()) {
                rng.GetBytes(bytes);
            }
            return BitConverter.ToInt32(bytes, 0);
        }

        public ulong NextUInt64() {
            unchecked {
                ulong z = (State += 0x9E3779B97F4A7C15UL);
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        public int Next(int maxValue) {
            if (maxValue <= 0) {
                throw new ArgumentOutOfRangeException(nameof(maxValue), "maxValue must be positive.");
            }
            if (maxValue == 1) {
                return 0;
            }
            // Rejection sampling eliminates modulo bias.
            ulong bound = (ulong)maxValue;
            ulong threshold = unchecked((0UL - bound) % bound);
            while (true) {
                ulong r = NextUInt64();
                if (r >= threshold) {
                    return (int)(r % bound);
                }
            }
        }

        public GameRng Clone() => new GameRng(State);

        IGameRng IGameRng.Clone() => Clone();
    }
}
