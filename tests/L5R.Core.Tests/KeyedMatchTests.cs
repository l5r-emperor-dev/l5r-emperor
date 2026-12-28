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
