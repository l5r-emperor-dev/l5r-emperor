using System.Text.RegularExpressions;
using L5R.Core;
using static RegressionAssertions;

// Issue #1587 (Mendon): Traveling Market's "Bow: Produce 3 Gold" did nothing. Oracle of the Void's record for its Promotional-Emperor printing has no text and no production, so
// vanilla-wave-1 published it as a blank Holding producing 0 Gold. It is now holding-wave-1587, with its scan's text and 3 Gold; and every published Holding is swept so a
// Holding never ships blank and its printed "Produce N Gold" is what the engine produces.
internal static class TravelingMarketTests
{
    private const string Market = "oracle-l5r-10571";

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static void Eq<T>(T actual, T expected, string message = "Values differ") => Batch336Support.Eq(actual, expected, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null) => Batch336Support.Add(s, def, owner, zone, bowed, province);
    private static MatchState Table(Phase phase, int actor = 0) => Batch336Support.Table(phase, actor);

    public static void Run(TestRunner runner) => runner.Run("traveling-market", [
        ("Traveling Market: its scan's text, 3 Gold production, Kharmic and Market, in holding-wave-1587 and no longer in vanilla-wave-1", PublishedShape),
        ("Traveling Market: bowing it produces 3 Gold, and alone it pays for a 3 Gold Holding", ProducesThree),
        ("Traveling Market: the Kharmic action (Limited, 2 Gold) is offered for it face-up in your province and refills the province face-up", KharmicAction),
        ("Every published Holding: none ships blank, and a printed \"Bow this card: Produce N Gold\" is N in the catalogue and in play", EveryHoldingProduces),
        ("Kharmic (issue #1591): an unlimited player ability, once for each time a Kharmic card is in a province -- the discarded card is never offered again, the Kharmic card refilling its place is", KharmicOncePerCard),
    ]);

    // Mendon (issue #1591): "Limited" on the reminder text is the player's ability, which is unlimited; what limits it is the card -- once it is discarded it cannot be discarded from the
    // discard pile, so in effect each Kharmic card is discarded at most once for each time it is in a province. The same turn, a second Kharmic card that refills the province may go too.
    private static void KharmicOncePerCard()
    {
        var s = Table(Phase.Action);
        s.Cards[s.Players[0].StrongholdId].DefinitionId = "oracle-l5r-1218";
        var first = s.Cards[s.Players[0].Provinces[0].CardId!]; first.DefinitionId = Market; first.FaceUp = true;
        var next = Add(s, Market, 0, Zone.DynastyDeck); s.Players[0].DynastyDeck.Remove(next.Id); s.Players[0].DynastyDeck.Insert(0, next.Id); // the refill is a second Traveling Market
        var e = MatchEngine.FromTestState(s);
        bool Offered(MatchEngine engine, string id) => engine.QueryActions(0).Any(a => a.Enabled && a.Command?.AbilityId == "kharmic-discard" && (a.TargetIds?.Contains(id) ?? a.Command.TargetId == id));
        GameCommand Discard(MatchEngine engine, string id) => engine.QueryActions(0).First(a => a.Enabled && a.Command?.AbilityId == "kharmic-discard").Command! with { TargetId = id };
        Accept(e, Discard(e, first.Id));
        Check(e.State.Cards[first.Id].Zone == Zone.DynastyDiscard, "the first Market was discarded: " + e.State.Cards[first.Id].Zone);
        e = Batch336Support.Edit(e, st => st.PriorityPlayerId = 0); // the other player passed: his priority again
        Eq(e.State.Players[0].Provinces[0].CardId, next.Id, "the second Market refilled the province");
        Check(e.State.Cards[next.Id].FaceUp, "face-up");
        Check(!Offered(e, first.Id), "the discarded Market is not offered again");
        Check(Offered(e, next.Id), "the Market refilling the province is offered the same turn (the ability is unlimited)");
        Accept(e, Discard(e, next.Id));
        Check(e.State.Cards[next.Id].Zone == Zone.DynastyDiscard, "and discarded in turn");
    }

    private static void PublishedShape()
    {
        var d = CardCatalog.Get(Market);
        Check(d.Name == "Traveling Market" && d.Type == CardType.Holding && d.GoldCost == 3 && d.GoldProduction == 3, $"{d.Name} {d.Type} {d.GoldCost}/{d.GoldProduction}");
        Check((d.Keywords ?? []).SequenceEqual(["Kharmic", "Market"]), "keywords " + string.Join(",", d.Keywords ?? []));
        Eq(d.Text, "(Limited, :g2:: Discard a Kharmic card from your Province and refill it face-up.)\nBow this card: Produce 3 Gold.", "the scan's wording");
        Check(d.Effect == "none" && d.Abilities is { Length: 0 } && !d.ScenarioOnly, "the Kharmic action is the keyword's own; playable");
        Check(PublishedContent.VanillaWave1.Cards.All(c => c.Id != Market), "no longer a vanilla card");
        var pinned = File.ReadAllLines(Path.Combine(Batch336Support.RepoRoot(), "tests/L5R.Core.Tests/PublishedWaves/holding-wave-1587.txt")).Where(l => l.Length > 0);
        Check(pinned.SequenceEqual([Market]), "holding-wave-1587 pins exactly Traveling Market");
    }

    private static void ProducesThree()
    {
        var s = Table(Phase.Dynasty);
        var market = Add(s, Market, 0, Zone.Home);
        foreach (var card in s.Cards.Values.Where(c => c.OwnerId == 0 && c.Id != market.Id && CardCatalog.Get(c.DefinitionId).GoldProduction > 0)) card.Bowed = true;
        var bought = Add(s, Market, 0, Zone.Province, province: 0); s.Players[0].Provinces[0].CardId = bought.Id;
        var e = MatchEngine.FromTestState(s);
        Eq(e.GoldProduced(market.Id, 0), 3, "Traveling Market produces 3");
        Eq(e.QuotePurchaseForTest(0, bought.Id), 3, "a Traveling Market costs 3");
        Check(e.PaymentOptions(0, 3, new PaymentSubject(bought, PaymentKind.Recruit)).Any(o => o.SourceIds.SequenceEqual([market.Id])), "it alone is offered to pay 3 Gold");
        Accept(e, new("purchase", 0, e.Version, CardId: bought.Id, SourceIds: [market.Id]));
        Eq(e.State.Cards[bought.Id].Zone, Zone.Home, "the bought Holding entered play");
        Check(e.State.Cards[market.Id].Bowed, "Traveling Market bowed to pay");
    }

    private static void KharmicAction()
    {
        var s = Table(Phase.Action);
        s.Cards[s.Players[0].StrongholdId].DefinitionId = "oracle-l5r-1218"; // a published Stronghold: the universal player actions are not offered with a scenario one
        var market = s.Cards[s.Players[0].Provinces[0].CardId!]; market.DefinitionId = Market; market.FaceUp = true; // the province's own card becomes a face-up Traveling Market
        var e = MatchEngine.FromTestState(s);
        var option = e.QueryActions(0).FirstOrDefault(a => a.Enabled && a.Command?.AbilityId == "kharmic-discard" && (a.TargetIds?.Contains(market.Id) ?? a.Command.TargetId == market.Id));
        Check(option is not null, "the Kharmic action is not offered for Traveling Market: " + string.Join("; ", e.QueryActions(0).Where(a => a.Label.Contains("Kharmic", StringComparison.Ordinal)).Select(a => $"{a.Label} [{a.Enabled}] {a.Reason} targets={string.Join(",", a.TargetIds ?? [])} cmd={a.Command?.TargetId}")));
        Eq(option!.Gold?.Cost, 2, "it costs 2 Gold");
        Accept(e, option.Command! with { TargetId = market.Id });
        Check(e.State.Cards[market.Id].Zone != Zone.Province, "Traveling Market was discarded: " + e.State.Cards[market.Id].Zone);
        var refill = e.State.Players[0].Provinces[0].CardId;
        Check(refill is not null && refill != market.Id && e.State.Cards[refill].FaceUp, "the province was refilled face-up");
    }

    // Only an unconditional production ("Produce N Gold." -- not "..., or 3 Gold if you are a Crane Clan player", nor "plus 1 for each ..."): those are each card's own tests.
    private static readonly Regex Produce = new(@"Bow this card: Produce (\d+) Gold\.", RegexOptions.Compiled);

    private static void EveryHoldingProduces()
    {
        var holdings = CardCatalog.Cards.Values.Where(c => c.Type == CardType.Holding && !c.ScenarioOnly && c.Id.StartsWith("oracle-l5r-", StringComparison.Ordinal)).ToArray();
        Check(holdings.Length > 100, "the published Holdings were found: " + holdings.Length);
        var blank = holdings.Where(h => string.IsNullOrWhiteSpace(h.Text)).Select(h => $"{h.Name} ({h.Id})").ToArray();
        Check(blank.Length == 0, "Holdings published without their text: " + string.Join(", ", blank));
        var wrong = new List<string>();
        foreach (var h in holdings)
        {
            if (Produce.Match(h.Text) is not { Success: true } m) continue;
            var printed = int.Parse(m.Groups[1].Value);
            if (h.GoldProduction != printed) { wrong.Add($"{h.Name} ({h.Id}): prints {printed}, catalogue {h.GoldProduction}"); continue; }
            var s = Table(Phase.Action);
            var card = Add(s, h.Id, 0, Zone.Home);
            var produced = MatchEngine.FromTestState(s).GoldProduced(card.Id, 0);
            if (produced != printed) wrong.Add($"{h.Name} ({h.Id}): prints {printed}, produces {produced} in play");
        }
        Check(wrong.Count == 0, "Holdings whose printed Gold differs: " + string.Join("; ", wrong));
    }
}
