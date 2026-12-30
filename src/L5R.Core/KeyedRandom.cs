using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace L5R.Core;

// Issue #1717: online matches deal and shuffle from a 256-bit secret key with a cryptographic generator, so neither a player who sees part of the order nor one who sees the copy
// numbers can work out the rest. Practice games, saves and replays have no key and keep StableRandom's exact sequence.
public sealed partial class MatchEngine
{
    public const int MatchKeyBytes = 32;

    /// <summary>A match dealt from a secret key: for online play. The key is never part of the state, a view or a replay; whoever keeps the match must keep the key beside it and give it
    /// to <see cref="Replay"/>.</summary>
    public static MatchEngine CreateKeyedMatch(string scenario, byte[] matchKey)
    {
        if (matchKey.Length != MatchKeyBytes) throw new ArgumentException($"A match key has {MatchKeyBytes} bytes.", nameof(matchKey));
        if (scenario is not ("starter" or PublishedContent.Scenario or DeckSearchScenario)) throw new ArgumentException("This scenario has no keyed deal.", nameof(scenario));
        return Create(0, scenario, matchKey.ToArray());
    }

    /// <summary>Issue #1759: a match between two players' own decks, dealt from a secret key.</summary>
    public static MatchEngine CreateKeyedMatch(byte[] matchKey, Deck first, Deck second)
    {
        if (matchKey.Length != MatchKeyBytes) throw new ArgumentException($"A match key has {MatchKeyBytes} bytes.", nameof(matchKey));
        return CreateCustom(0, first, second, matchKey.ToArray());
    }

    /// <summary>Which player goes first when their Strongholds start with the same Honor.</summary>
    private static int KeyedCoin(byte[] matchKey) { int[] order = [0, 1]; new KeyedRandom(matchKey, "first player", 0).Shuffle(order); return order[0]; }

    private static MatchRandom OpenRandom(ulong state, byte[]? matchKey) => matchKey is null ? new StableRandom(state) : new KeyedRandom(matchKey, "shuffles", state);

    /// <summary>The match's generator where the last shuffle left it. The caller stores <see cref="MatchRandom.State"/> back in MatchState.RngState.</summary>
    private MatchRandom ContinueRandom() => OpenRandom(_state.RngState, _matchKey);

    private abstract class MatchRandom
    {
        /// <summary>What to continue from: persisted in MatchState.RngState, so a mid-game shuffle is the same across copies, replay and a server restart.</summary>
        public abstract ulong State { get; }
        /// <summary>A number from 0 up to, but not including, <paramref name="count"/>.</summary>
        protected abstract int Below(int count);
        public void Shuffle<T>(IList<T> cards)
        {
            for (var i = cards.Count - 1; i > 0; i--) { var j = Below(i + 1); (cards[i], cards[j]) = (cards[j], cards[i]); }
        }
    }

    /// <summary>HMAC-SHA256 in counter mode under a key derived for one purpose (HKDF-SHA256), 64 bits to a draw. Draws that would favour some positions are thrown away.</summary>
    private sealed class KeyedRandom(byte[] matchKey, string purpose, ulong start) : MatchRandom
    {
        private ulong block = start;
        private readonly byte[] key = HKDF.Expand(HashAlgorithmName.SHA256, matchKey, 32, Encoding.ASCII.GetBytes("l5r online v1 " + purpose));
        private readonly byte[] bytes = new byte[32];
        private int used = 32;

        // The next unused block: a generator that has started a block never hands out the rest of it later.
        public override ulong State => block;

        private ulong Next()
        {
            if (used == bytes.Length)
            {
                Span<byte> counter = stackalloc byte[8];
                BinaryPrimitives.WriteUInt64BigEndian(counter, block++);
                HMACSHA256.HashData(key, counter, bytes);
                used = 0;
            }
            var value = BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(used));
            used += 8;
            return value;
        }

        protected override int Below(int count)
        {
            var excess = (ulong.MaxValue % (ulong)count + 1) % (ulong)count; // how many of the 2^64 values are left over after whole rounds of count
            while (true)
            {
                var value = Next();
                if (value <= ulong.MaxValue - excess) return (int)(value % (ulong)count);
            }
        }
    }
}
