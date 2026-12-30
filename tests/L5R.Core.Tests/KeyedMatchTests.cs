using static Support337;
using static RegressionAssertions;
using System.Text.Json;
using L5R.Core;

/// <summary>Issue #1717: online matches are dealt from a secret key with a cryptographic generator.</summary>
internal static class KeyedMatchTests
{
    private static readonly byte[] Key = [.. Enumerable.Range(0, 32).Select(n => (byte)n)];

    public static void Run(TestRunner runner)
    {
        (string Name, Action Test)[] tests = [
            ("The keyed deal equals the one an independent implementation makes of the same key (HKDF and HMAC-SHA256, written outside this engine)", KnownDeal),
            ("The same key gives the same match and another key another one; a match without a key is unchanged by any of this", KeysDecide),
            ("A keyed match, a mid-game shuffle included, replays exactly with its key and is refused without it or with another", Replays),
            ("The shared deal's values, commitments and key equal an independent implementation's, and every part of it changes the key", SharedDeal),
            ("A match between two players' own decks is dealt, sealed and replayed with its key, and each deck commitment fits only its own deck, player and game (issue #1759)", OwnDecks),
            ("The key and what is derived from it appear in no state, view or replay", KeyStaysSecret),
        ];
        runner.Run("keyed-match", tests);
    }

    private static void KnownDeal()
    {
        var players = MatchEngine.CreateKeyedMatch("starter", Key).State.Players;
        Eq(players[0].StrongholdId, "card-0004"); Eq(players[1].StrongholdId, "card-0048");
        Eq(string.Join(' ', players[0].Hand), "card-1147 card-0661 card-1715 card-0991 card-1512 card-0136"); Eq(string.Join(' ', players[1].Hand), "card-0946 card-0483 card-0158 card-0454 card-0849 card-0981");
    }

    private static void KeysDecide()
    {
        Eq(Json(MatchEngine.CreateKeyedMatch(PublishedContent.Scenario, Key).State), Json(MatchEngine.CreateKeyedMatch(PublishedContent.Scenario, Key).State), "the same key deals the same match");
        byte[] other = [.. Key]; other[31] ^= 1;
        Check(Deal(MatchEngine.CreateKeyedMatch("starter", Key)) != Deal(MatchEngine.CreateKeyedMatch("starter", other)), "one bit of the key changes the deal");
        Check(Deal(MatchEngine.CreateKeyedMatch("starter", Key)) != Deal(MatchEngine.CreateStarterMatch(0)), "a keyed match is not the match of its empty seed");
        foreach (var wrong in new[] { [], new byte[31], new byte[33] })
            Check(Refused(() => MatchEngine.CreateKeyedMatch("starter", wrong)), $"a key of {wrong.Length} bytes is refused");
    }

    private static void Replays()
    {
        var engine = MatchEngine.CreateKeyedMatch(MatchEngine.DeckSearchScenario, Key);
        var before = engine.State;
        var shizuka = before.Cards.Values.First(c => c.OwnerId == 0 && c.DefinitionId == "oracle-l5r-10292").Id;
        foreach (var move in new[] { new GameCommand("useAbility", 0, 0, shizuka, AbilityId: "shizuka-search"), new GameCommand("chooseSearchDeck", 0, 1, Choice: "Fate"), new GameCommand("selectSearchCard", 0, 2, Choice: "training-terrain"),
            new GameCommand("chooseSearchDiscard", 0, 3, TargetId: before.Players[0].Hand[0]) }) Check(engine.Execute(move).Accepted, move.Type);
        var deck = engine.State.Players[0].FateDeck;
        Check(!deck.SequenceEqual(before.Players[0].FateDeck.Where(deck.Contains)), "the search shuffled the deck");
        Check(engine.State.RngState > before.RngState, "from new blocks of the generator, never used ones");
        var replay = engine.ExportReplay();
        Eq(Json(MatchEngine.Replay(replay, Key).State), Json(engine.State), "the same position, generator included");
        Eq(Json(engine.Clone().State), Json(engine.State));
        Check(Refused(() => MatchEngine.Replay(replay)), "without its key the replay is refused");
        Check(Refused(() => MatchEngine.Replay(replay, new byte[32])), "the wrong key is refused");
    }

    private static void SharedDeal()
    {
        var device = Convert.ToBase64String([.. Enumerable.Range(0, 40).Select(n => (byte)n)]);
        var value = FairDeal.PlayerValue(device, "ABCDEFGH", 1);
        Eq(Convert.ToHexStringLower(value), "0a7e7e14f77dd6d6b4737dd6ba9c83ed64da554e13ffcc510a27be80d35cbb1c"); Eq(FairDeal.Commitment("ABCDEFGH", 1, value), "c3c568d856d81b74580ae6e192fb8f959b1baab86ff961145dbe7be8b68d0522");
        static byte[] Of(byte n) => [.. Enumerable.Repeat(n, 32)];
        static string Made(string room, string scenario, byte secret, byte first, byte second) => Convert.ToHexStringLower(FairDeal.MatchKey(room, scenario, Of(secret), [Of(first), Of(second)]));
        var key = Made("ABCDEFGH", "starter", 1, 2, 3);
        Eq(key, "a9705b2235fb8c873873ac56cd917a917afe0581333b690e46f8ed157b00fb4a");
        string[] others = [Made("ABCDEFGJ", "starter", 1, 2, 3), Made("ABCDEFGH", "lion-crane-v1", 1, 2, 3), Made("ABCDEFGH", "starter", 4, 2, 3), Made("ABCDEFGH", "starter", 1, 4, 3), Made("ABCDEFGH", "starter", 1, 2, 4), Made("ABCDEFGH", "starter", 1, 3, 2)];
        Eq(others.Append(key).Distinct().Count(), 7, "the room, the decks, each value and whose it is all matter");
        Check(!FairDeal.Opens(FairDeal.Commitment("ABCDEFGH", 0, value), "ABCDEFGH", 1, value), "one player's commitment cannot be passed off as the other's");
    }

    private static void OwnDecks()
    {
        Deck crane = CustomPractice.Preset("Crane"), lion = CustomPractice.Preset("Lion");
        var engine = MatchEngine.CreateKeyedMatch(Key, crane, lion);
        Check(Deal(engine) != Deal(MatchEngine.CreateKeyedMatch([.. Key.Reverse()], crane, lion)), "the key decides the deal");
        Check(engine.State.RngState != 0, "a later shuffle continues the generator instead of repeating the deal's");
        Check(engine.HasSeals, "the decks are sealed");
        var replay = engine.ExportReplay();
        Eq(Json(MatchEngine.Replay(replay, Key).State), Json(engine.State)); Check(Refused(() => MatchEngine.Replay(replay)), "without its key the replay is refused");
        Eq(Enumerable.Range(0, 16).Select(n => MatchEngine.CreateKeyedMatch([.. Enumerable.Repeat((byte)n, 32)], crane, crane).State.ActivePlayerId).Distinct().Count(), 2, "with equal Honor the key decides who goes first");
        byte[] salt = FairDeal.DeckSalt(Key, "ABCDEFGH", 0);
        string Of(string match, int player, Deck deck, byte[] s) => FairDeal.DeckCommitment(match, player, deck, s);
        Eq(new[] { Of("ABCDEFGH", 0, crane, salt), Of("ABCDEFGH", 0, lion, salt), Of("ABCDEFGH", 1, crane, salt), Of(FairDeal.MatchName("ABCDEFGH", 2), 0, crane, salt), Of("ABCDEFGH", 0, crane, FairDeal.DeckSalt(Key, "ABCDEFGH", 1)) }.Distinct().Count(), 5, "a deck's commitment fits one deck, player and game");
    }

    private static void KeyStaysSecret()
    {
        var engine = MatchEngine.CreateKeyedMatch("starter", Key);
        var everything = Json(engine.State) + Json(engine.GetView(0)) + Json(engine.GetView(1)) + Json(engine.ExportReplay());
        Check(!everything.Contains(Convert.ToBase64String(Key)) && !everything.Contains(Convert.ToHexString(Key), StringComparison.OrdinalIgnoreCase) && !everything.Contains("matchKey", StringComparison.OrdinalIgnoreCase), "no key anywhere");
        Eq(engine.ExportReplay().Seed, 0UL, "there is no seed to publish either");
    }

    private static string Deal(MatchEngine engine) => string.Join(' ', engine.State.Players.SelectMany(p => p.Hand.Concat(p.FateDeck).Concat(p.DynastyDeck)));
    private static string Json<T>(T value) => JsonSerializer.Serialize(value);
    private static bool Refused(Action work) { try { work(); return false; } catch (ArgumentException) { return true; } }
    private static void Check(bool ok, string? message = null) => Expect(ok, message ?? "Assertion failed");
    private static void Eq<T>(T actual, T expected, string? message = null) => Expect(EqualityComparer<T>.Default.Equals(actual, expected), $"{message}: {actual} is not {expected}");
}
