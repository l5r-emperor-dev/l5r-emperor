using L5R.AI;
using L5R.Core;

// Issue #1658 (Mendon): "Bots may 'see' the proclaim option but should not choose to pay full price unless there is an associated benefit." A 0 Personal Honor Clan Personality's Proclaim
// gains nothing unless Doji Hakuseki is in play, so every level buys him with the Clan discount; a Personality with Personal Honor, or the same one beside Hakuseki, is still bought at full
// price to be proclaimed (the first purchase of the turn, issue #642).
internal static class ZeroHonorRecruitTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static CardInstance Put(MatchState s, string def, int owner, Zone zone)
    {
        var c = new CardInstance { Id = "zh-" + s.Cards.Count, DefinitionId = def, OwnerId = owner, Zone = zone, FaceUp = true };
        s.Cards[c.Id] = c;
        return c;
    }

    // A playable 0 Personal Honor, non-Unique Crane Personality the engine quotes both at full price with Proclaim and with the Clan discount, flagging the Proclaim as gaining nothing.
    private static readonly Lazy<string> Zero = new(() => CardCatalog.PlayableFromDecks
        .Where(d => d.Type == CardType.Personality && d.PersonalHonor == 0 && d.HonorRequirement is null or <= 10 && !(d.Keywords ?? []).Contains("Unique")
            && (d.Keywords ?? []).Any(k => k.Contains("Crane", StringComparison.OrdinalIgnoreCase)))
        .OrderBy(d => d.Id, StringComparer.Ordinal)
        .First(d => Buys(Shop(d.Id, false), d.Id) is var b && b.Any(a => a.Quote is { ClanDiscount: false, ProclaimEligible: true, ProclaimGainsNothing: true }) && b.Any(a => a.Quote is { ClanDiscount: true })).Id);

    // Crane player 0 in the Dynasty Phase, Honor 10, with plenty of Gold and `card` face up in the first province; nothing bought yet this turn.
    private static MatchEngine Shop(string card, bool hakuseki)
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        s.Players[0].Clan = "Crane"; s.Players[0].Honor = 10;
        for (var i = 0; i < 12; i++) Put(s, "training-marketplace", 0, Zone.Home);
        if (hakuseki) Put(s, CardCatalog.Cards.Values.First(d => d.Effect == "w740-hakuseki").Id, 0, Zone.Home);
        var id = s.Players[0].Provinces[0].CardId!; s.Cards[id].DefinitionId = card; s.Cards[id].FaceUp = true;
        return MatchEngine.FromTestState(s);
    }

    private static ActionOption[] Buys(MatchEngine e, string definitionId) =>
        e.QueryActions(0).Where(a => a.Enabled && a.Type == "purchase" && a.CardId is { } id && e.State.Cards[id].DefinitionId == definitionId).ToArray();

    // Each level chooses among that card's own purchase variants.
    private static void Expect(string card, bool hakuseki, bool discount, string what)
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
        {
            var e = Shop(card, hakuseki);
            var offered = Buys(e, card);
            Check(offered.Any(a => a.Quote is { ClanDiscount: true }) && offered.Any(a => a.Quote is { ClanDiscount: false, ProclaimEligible: true }), $"{what}: both variants are offered");
            var chosen = TrainingOpponent.Choose(e.GetView(0), offered, level.NewMemory()).Command;
            Check(chosen is { Type: "purchase" }, $"{level.Label()}, {what}: bought him ({chosen?.Type})");
            Check(chosen!.ClanDiscount == discount, $"{level.Label()}, {what}: expected {(discount ? "the Clan discount" : "full price with Proclaim")}, chose {(chosen.ClanDiscount ? "the discount" : "full price")}");
        }
    }

    public static readonly (string, Action)[] Tests =
    [
        ("A 0 Personal Honor Personality, first purchase of the turn: every level buys him with the Clan discount", () => Expect(Zero.Value, false, true, "0 Personal Honor")),
        ("Control: a Personality with Personal Honor, first purchase of the turn, is bought at full price to be proclaimed", () => Expect("training-crane-samurai", false, false, "Personal Honor 2")),
        ("With Doji Hakuseki in play the 0 Personal Honor Proclaim gains 1 Honor, so he is bought at full price to be proclaimed", () => Expect(Zero.Value, true, false, "0 Personal Honor beside Hakuseki")),
    ];
}
