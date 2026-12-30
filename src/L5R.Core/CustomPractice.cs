using System.Text.Json;

namespace L5R.Core;

public sealed record PracticeDeckReview(int Dynasty, int Fate, string Clan, string? StrongholdId, string[] Issues)
{
    public bool Ready => Issues.Length == 0;
}

/// <summary>Authoritative setup checks; the client supplies deck intentions, never support flags.</summary>
public static class CustomPractice
{
    public const string Scenario = "custom-practice-v1";
    /// <summary>Largest Dynasty + Fate card count a Practice deck may have (a resource bound; see <see cref="Review"/>).</summary>
    public const int MaxDeckCards = 242;
    private sealed record PoolCard(string Id, string Name, string[] Types, string[] DeckTypes, string[] Keywords);
    private sealed record Pool(PoolCard[] Cards);
    private static readonly Lazy<DeckCardInfo[]> PoolCards = new(() =>
    {
        using var stream = typeof(CustomPractice).Assembly.GetManifestResourceStream("L5R.DeckPool.json")!;
        var pool = JsonSerializer.Deserialize<Pool>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        // Eternal Victory Dojo (issue #486): the strategy-copy rule; Stone of Remembrance (issue #829): zero cards toward the minimum.
        return pool.Cards.Select(c =>
        {
            var def = CardCatalog.Cards.GetValueOrDefault(c.Id);
            return new DeckCardInfo(c.Id, c.Name, c.Types, c.DeckTypes, def?.Keywords?.ToArray() ?? c.Keywords,
                def is { ScenarioOnly: false } && c.Id.StartsWith("oracle-l5r-", StringComparison.Ordinal), def?.CreatedOnly ?? false,
                FateMinimumReduction: def is null ? 0 : DeckWorkshop.FateMinimumReductionOf(def),
                StrategyCopyRule: def is not null && DeckWorkshop.StrategyCopyRuleOf(def), BattleStrategy: def is not null && DeckWorkshop.BattleStrategyOf(def), CountsTowardMinimum: def is null || DeckWorkshop.CountsTowardMinimumOf(def));
        }).ToArray();
    });
    public static DeckWorkshop Workshop() => new(PoolCards.Value);
    public static Deck Preset(string clan)
    {
        var preset = PublishedContent.Snapshot.Decks.Single(d => d.Clan == clan);
        var ids = new[] { preset.StrongholdId, "oracle-l5r-1106", "oracle-l5r-679" }.Concat(preset.Dynasty).Concat(preset.Fate);
        return new("Emperor", ids.GroupBy(id => id).Select(g =>
        {
            var c = CardCatalog.Get(g.Key); return new DeckEntry(Experienced.DeckName(c.Name, c.Keywords ?? []), g.Count());
        }).ToArray());
    }
    public static PracticeDeckReview Review(Deck deck)
    {
        try
        {
            var draft = Resolve(deck);
            var basic = draft.Review();
            var issues = basic.Warnings.ToList();
            if (basic.Unimplemented > 0)
            {
                issues.RemoveAll(x => x.Contains("selected card types are not yet implemented", StringComparison.Ordinal));
                issues.Add("Not implemented: " + string.Join(", ", draft.Cards.Where(c => !c.Implemented).Select(c => c.DeckName)) + ".");
            }
            foreach (var c in draft.Cards.Where(c => c.SetupSlot.Length == 0))
                if (c.Families.Count(f => f is "Dynasty" or "Fate") != 1) issues.Add($"{c.DeckName}: deck placement is not supported.");
            // Resource bound, not an assertion about tournament deck-size rules. Two decks plus setup cards must fit the fixed opaque
            // card-id pool (MatchEngine.OpaqueCardIds, 2000): 2 x 242 deck cards + 2 Strongholds, 2 Border Keeps and the Bamboo Harvesters = 489, so setup can never run out of ids (issue #611).
            if ((long)basic.Dynasty + basic.Fate > MaxDeckCards) issues.Add($"This build supports at most {MaxDeckCards} cards in a Practice deck.");
            var stronghold = draft.Cards.FirstOrDefault(c => c.SetupSlot == "Stronghold");
            var definition = stronghold is null ? null : CardCatalog.Cards.GetValueOrDefault(stronghold.Id);
            return new(basic.Dynasty, basic.Fate, definition?.Clan ?? "Unaligned", stronghold?.Id, issues.ToArray());
        }
        catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException or OverflowException)
        { return new(0, 0, "Unaligned", null, [e.Message]); }
    }
    internal static DeckWorkshop Resolve(Deck deck)
    {
        if (deck is null || deck.Entries is null || deck.Entries.Length > 10000 || deck.Entries.Any(e => e is null || string.IsNullOrWhiteSpace(e.Name) || e.Count is <= 0 or > 999))
            throw new ArgumentException("Invalid deck entries or quantities.");
        var draft = Workshop(); draft.Load(DeckFormat.Write(deck)); return draft;
    }
    internal static Deck CopyDeck(Deck deck) => new(deck.Legality, deck.Entries.Select(e => e with { }).ToArray());
}

public sealed partial class MatchEngine
{
    private Deck[]? _customDecks;
    public static MatchEngine CreateCustomMatch(ulong seed, Deck yourDeck, Deck opponentDeck) => CreateCustom(seed, yourDeck, opponentDeck, null);
    private static MatchEngine CreateCustom(ulong seed, Deck yourDeck, Deck opponentDeck, byte[]? matchKey)
    {
        Deck[] supplied = [yourDeck, opponentDeck];
        for (var i = 0; i < 2; i++)
        {
            var review = CustomPractice.Review(supplied[i]);
            if (!review.Ready) throw new ArgumentException($"{(i == 0 ? "Your deck" : "Opponent's deck")}: {string.Join("\n", review.Issues)}");
        }
        var decks = supplied.Select(CustomPractice.CopyDeck).ToArray();
        var drafts = decks.Select(CustomPractice.Resolve).ToArray();
        var state = new MatchState { Players = [new() { Id = 0 }, new() { Id = 1 }] };
        var random = OpenRandom(seed, matchKey); var nextId = 0; var ids = OpaqueCardIds(seed, matchKey);
        CardInstance Add(int owner, string id, Zone zone, bool faceUp = false, bool bowed = false)
        {
            _ = CardCatalog.Get(id);
            var card = new CardInstance { Id = ids[nextId++], DefinitionId = id, OwnerId = owner, Zone = zone, FaceUp = faceUp, Bowed = bowed };
            state.Cards.Add(card.Id, card); return card;
        }
        foreach (var player in state.Players)
        {
            var draft = drafts[player.Id];
            var stronghold = CardCatalog.Get(draft.Cards.Single(c => c.SetupSlot == "Stronghold").Id);
            player.Clan = stronghold.Clan; player.Name = stronghold.Clan; player.Honor = stronghold.StartingHonor;
            player.StrongholdId = Add(player.Id, stronghold.Id, Zone.Stronghold, true).Id;
            Add(player.Id, draft.Cards.Single(c => c.SetupSlot == "Border Keep").Id, Zone.Home, true);
            foreach (var c in draft.Cards.Where(c => c.SetupSlot.Length == 0).OrderBy(c => c.Id, StringComparer.Ordinal))
                for (var n = 0; n < draft.Count(c.Id); n++)
                {
                    var dynasty = c.Families.Contains("Dynasty");
                    var id = Add(player.Id, c.Id, dynasty ? Zone.DynastyDeck : Zone.FateDeck).Id;
                    (dynasty ? player.DynastyDeck : player.FateDeck).Add(id);
                }
            random.Shuffle(player.DynastyDeck); random.Shuffle(player.FateDeck);
            player.Provinces = Enumerable.Range(0, 4).Select(i => new ProvinceState { Index = i, Strength = stronghold.ProvinceStrength, PrintedStrength = stronghold.ProvinceStrength }).ToList();
        }
        if (matchKey is not null) state.RngState = random.State; // later shuffles go on from here; practice has always started them afresh, and its replays depend on that
        // Same starting-Honor ordering as the published setup; seeded tie break.
        state.ActivePlayerId = FirstPlayerAtSetup(state, matchKey is null ? (int)(seed % 2) : KeyedCoin(matchKey)); ApplyFootholdStartHonor(state); ApplyImperialSetup(state); // Foothold of the Mad (issue #766, Foothold.cs); Journey's End Keep's Favor (issue #771, Wave771.cs): counts as 39 here, then 0
        var second = 1 - state.ActivePlayerId;
        Add(second, drafts[second].Cards.Single(c => c.SetupSlot == "Bamboo Harvesters").Id, Zone.Home, true, true);
        OrderCardsById(state);
        var engine = new MatchEngine(state, seed, CustomPractice.Scenario, matchKey) { _customDecks = decks };
        foreach (var player in state.Players)
        {
            foreach (var province in player.Provinces) engine.Refill(player, province);
            for (var n = 0; n < 6; n++) engine.Draw(player);
        }
        engine.Emit("customSetup", $"{state.Players[state.ActivePlayerId].Clan} goes first; {state.Players[second].Clan} starts with bowed Bamboo Harvesters.");
        engine.StartTurn(); return engine;
    }
}
