using L5R.AI;
using L5R.Core;

// Issue #1374 (Mendon): every bot discards a Loyal Personality it cannot recruit (Yoritomo Sachina in a Crab player's province), after buying what it will buy.
internal static class LoyalDiscardTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static readonly CardDefinition Sachina = CardCatalog.Get("oracle-l5r-9623"); // Yoritomo Sachina - exp
    private static readonly CardView Loyal = new("sachina", Sachina, 0, Zone.Province, true, false, null, null, Sachina.Force);
    private static readonly CardDefinition HoldingDef = CardCatalog.Cards.Values.First(d => d.Type == CardType.Holding && d.GoldProduction >= 2);
    private static readonly CardDefinition PersonDef = BattlePolicyTests.Person();
    private static readonly CardView Body = new("buy-p", PersonDef with { GoldCost = 3 }, 0, Zone.Province, true, false, null, null, PersonDef.Force);

    private static MatchView Table(Phase phase, string clan, params CardView[] row)
    {
        var view = MatchEngine.CreateStarterMatch().GetView(0);
        // Gold enough to afford her: without the Loyal rule the bots' own scoring keeps an affordable Personality in the province.
        var home = Enumerable.Range(0, 8).Select(i => new CardView("h" + i, HoldingDef, 0, Zone.Home, true, false, null, null, 0)).ToArray();
        var me = view.Players[0] with { Clan = clan, Honor = 10, Home = home, Army = [], Hand = [], HandCount = 0, Provinces = row.Select((c, i) => new ProvinceView(i, 5, false, c, null)).ToArray() };
        return view with { Phase = phase, ActivePlayerId = 0, PriorityPlayerId = 0, PendingChoice = null, TurnNumber = 8, FavorPlayerId = null, Players = [me, view.Players[1] with { Honor = 10 }] };
    }

    private static ActionOption Buy(CardView card, string? refusal = null) =>
        new("purchase", "Purchase " + card.Id, refusal is null, refusal, refusal is null ? new GameCommand("purchase", 0, 0, CardId: card.Id) : null, card.Id,
            Quote: new PurchaseQuote(card.Id, 3, false, false, false, refusal, refusal is null ? [new PaymentOption(["gold-source"], 3, 3, 0)] : []));
    private static ActionOption Discard(CardView card) => new("discardProvince", "Discard " + card.Id, true, null, null, card.Id);
    private static readonly ActionOption End = new("endDynasty", "End Dynasty", true, null, null);

    private static void Expect(MatchView view, ActionOption[] offered, string type, string? cardId, string why)
    {
        foreach (var level in new[] { BotLevel.Easy, BotLevel.Moderate, BotLevel.Hard })
        {
            var command = TrainingOpponent.Choose(view, offered, level.NewMemory()).Command;
            Check(command?.Type == type && (cardId is null || command.CardId == cardId), $"{level.Label()}: {why} — chose {command?.Type ?? "nothing"} {command?.CardId}");
        }
    }

    public static readonly (string, Action)[] Tests =
    [
        ("Sachina is Loyal and a Mantis Personality: the catalogue card the rule is about", () =>
            Check((Sachina.Keywords ?? []).Contains("Loyal") && Sachina.Clan == "Mantis" && Sachina.Type == CardType.Personality, $"{Sachina.Name}: {Sachina.Clan}, {string.Join(", ", Sachina.Keywords ?? [])}")),
        ("the engine refuses Sachina to a Crab player for Loyal: every level discards her rather than end the Dynasty Phase", () =>
            Expect(Table(Phase.Dynasty, "Crab", Loyal), [Buy(Loyal, MatchEngine.LoyalRecruitRefusal), Discard(Loyal), End], "discardProvince", Loyal.Id, "an unrecruitable Loyal Personality")),
        ("a Personality the bot can buy comes first: the discard waits until buying is done", () =>
            Expect(Table(Phase.Dynasty, "Crab", Loyal, Body), [Buy(Loyal, MatchEngine.LoyalRecruitRefusal), Buy(Body), Discard(Loyal), Discard(Body), End], "purchase", Body.Id, "a recruitable Personality")),
        ("after a discard no purchase is listed: the card's Loyal keyword and Mantis alignment against the Crab bot decide", () =>
            Expect(Table(Phase.DynastyDiscard, "Crab", Loyal), [Discard(Loyal), End], "discardProvince", Loyal.Id, "Loyal to another Clan")),
        ("the control: a Mantis bot can recruit Sachina, so the Loyal rule does not discard her", () =>
            Expect(Table(Phase.Dynasty, "Mantis", Loyal), [Buy(Loyal), Discard(Loyal), End], "purchase", Loyal.Id, "his own Clan")),
    ];
}
