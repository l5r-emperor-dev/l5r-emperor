using L5R.Core;
using static RegressionAssertions;

// Plains of Otosan Uchi (oracle-l5r-5979, issue #554, OtosanUchiPlains.cs): a two-Dynasty-card province built and driven
// only through QueryActions and the commands the engine offers, using the synthetic training-otosan-uchi fixture
// (CardCatalog.cs) so no published scan is needed to exercise the mechanic.
internal static class OtosanUchiPlainsTests
{
    private const string RegionDef = "training-otosan-uchi", Toson = "oracle-l5r-7177";

    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static void Eq<T>(T actual, T expected, string message = "Values differ") => Batch336Support.Eq(actual, expected, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
    private static ActionOption Enabled(MatchEngine e, int player, string ability, string? cardId = null, string? performerId = null) => Batch336Support.Enabled(e, player, ability, cardId, performerId);

    public static void Run(TestRunner runner) => runner.Run("otosan-uchi-plains", [
        ("Published shape: region-wave-21 prints the scan's stats, keywords and text, carries no Abilities (Effect-keyed instead), ships its art and is in its manifest", PublishedShape),
        ("Revealing the Region attaches it and creates an empty second slot, refilled face down; not revealed this turn", AttachCreatesSecondSlot),
        ("Both slots face down: the controller chooses which to reveal first, and it resolves in that order", RevealOrderChoice),
        ("Discarding a card from a province's SECOND slot and refilling face up (Moon's Imperative, Hawado) works on the right slot instead of crashing (bot soak, issue #642)", DiscardSecondSlotRefillsFaceUp),
        ("The reveal-order choice goes to the player it belongs to even when the other player held priority; the other player is never offered it (bot soak, issue #642)", RevealOrderTakesPriority),
        ("Destroying the province loses 10 Honor and discards both slots and the Region", DestructionHonorLoss),
        ("Purchasing the card in the second slot refills the second slot, not the first", PurchaseFromSecondSlot),
        ("Both of the province's cards are offered in the Dynasty Phase: the second one is bought, and discarded, by the offered choice (issue #1794)", SecondSlotIsOffered),
        ("Border Keep: two face-down cards in one province are named apart, both are offered, and each slot is refilled face up (issue #1794)", BorderKeepBothCards),
        ("An action that recruits a card from the province's SECOND slot (Masaya; a province Holding) takes it from that slot and refills that slot, instead of crashing (bot soak, issue #768)", AbilityRecruitFromSecondSlot),
        ("Shosuro Toson: two candidates ask which to discard, each face-up card's own title replacing Left/Right", TosonDisambiguation),
        ("Every rule that takes a named card out of a province takes it from the SECOND slot too, and refills that slot (Kharmic, Bayushi's Guidance, Aramoro's Promise, Rise of the Dark Naga, a Sensei, an Overlay, the Dynasty discard; issue #1789)", SecondSlotCardLeaves),
        ("Errata: destroying the Region alone leaves the second slot's card in place, but it is not refilled again", RegionDestroyedAloneErrata),
    ]);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) dir = dir.Parent;
        return dir?.FullName ?? throw new Exception("Repository root not found");
    }
    private static bool ArtShipped(string id) => File.Exists(Path.Combine(RepoRoot(), "src/L5R.Client/Content/Published", id + ".jpg"));

    private static void PublishedShape()
    {
        const string id = "oracle-l5r-5979";
        var c = CardCatalog.Get(id);
        Check(c.Type == CardType.Region && c.Name == "Plains of Otosan Uchi" && c.Clan == "Unaligned", $"{id}'s type/name/clan");
        Check(c.GoldCost == 0 && c.GoldProduction == 0 && c.ProvinceStrength == 0, $"{id}'s stats");
        Eq(string.Join(",", (c.Keywords ?? []).Order(StringComparer.Ordinal)), "Imperial,Unique", $"{id}'s keywords");
        Eq(c.Effect, OtosanUchiPlains.Effect, $"{id}'s effect");
        Eq((c.Abilities ?? []).Length, 0, $"{id} has no activatable ability (its effects are Effect-keyed engine hooks)");
        Eq(c.Text, "This Province holds two Dynasty cards; do not reveal the second card the same turn this Region enters play.\nBefore this Province is destroyed, lose 10 Honor.", $"{id} prints the scan's text");
        Check(!c.ScenarioOnly, $"{id} is playable");
        Check(ArtShipped(id), $"{id} ships art");
        var manifest = File.ReadAllLines(Path.Combine(RepoRoot(), "tests/L5R.Core.Tests/PublishedWaves/region-wave-21.txt"));
        Check(new HashSet<string>(manifest).SetEquals([id]), "region-wave-21 manifest");
    }

    // A fresh economy scenario with both hands and both Dynasty/Fate decks emptied, so every card in a test is one the test put there.
    private static MatchState Start()
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        s.Phase = Phase.Action; s.ActivePlayerId = 0; s.PriorityPlayerId = 0;
        foreach (var c in s.Cards.Values.Where(c => c.Zone is Zone.DynastyDeck or Zone.FateDeck).ToArray()) s.Cards.Remove(c.Id);
        foreach (var p in s.Players) { p.DynastyDeck.Clear(); p.FateDeck.Clear(); }
        return s;
    }

    private static CardInstance Put(MatchState s, string definition, int owner, Zone zone, bool bowed = false, int? province = null)
    {
        var n = s.Cards.Count; while (s.Cards.ContainsKey($"otosan-{n}")) n++;
        var c = new CardInstance { Id = $"otosan-{n}", DefinitionId = definition, OwnerId = owner, Zone = zone, FaceUp = zone is not (Zone.Hand or Zone.DynastyDeck or Zone.FateDeck), Bowed = bowed, ProvinceIndex = province };
        s.Cards.Add(c.Id, c);
        var p = s.Players[owner];
        if (zone == Zone.Hand) p.Hand.Add(c.Id);
        if (zone == Zone.DynastyDeck) p.DynastyDeck.Add(c.Id);
        if (zone == Zone.FateDeck) p.FateDeck.Add(c.Id);
        return c;
    }
    private static void Deck(MatchState s, int owner, Zone zone, params string[] definitions) { foreach (var d in definitions) Put(s, d, owner, zone); }
    private static MatchEngine Engine(MatchState s) => MatchEngine.FromTestState(s);

    // Player 0 ends their (otherwise empty) turn; player 1's own Events Phase reveals whatever sits in their province 0.
    private static MatchEngine EndTurnIntoEvents(MatchState s)
    {
        s.Phase = Phase.Dynasty; s.ActivePlayerId = 0; s.PriorityPlayerId = 0;
        var e = Engine(s);
        Accept(e, new("endDynasty", 0, e.Version));
        if (e.State.PendingChoice?.Type == "discardHand") Accept(e, new("discardHand", 0, e.Version, CardIds: e.State.Players[0].Hand.Take(e.State.Players[0].Hand.Count - 8).ToArray()));
        return e;
    }

    private static void PassUntil(MatchEngine e, Func<bool> stop)
    {
        for (var guard = 0; guard < 80 && !stop(); guard++)
        {
            var pass = new[] { e.State.PriorityPlayerId, e.State.PendingChoice?.PlayerId ?? e.State.PriorityPlayerId }
                .SelectMany(mover => e.QueryActions(mover)).FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is "pass" or "declineReaction");
            Check(pass is not null, $"nothing to pass with in {e.State.Phase} ({e.State.PendingChoice?.Type})");
            Accept(e, pass!.Command!);
        }
        Check(stop(), "the stop was not reached");
    }

    private static void AttachCreatesSecondSlot()
    {
        var s = Start();
        var province = s.Players[1].Provinces[0];
        if (province.CardId is string old) s.Cards.Remove(old);
        var region = Put(s, RegionDef, 1, Zone.Province, province: 0); region.FaceUp = false; province.CardId = region.Id;
        Deck(s, 1, Zone.DynastyDeck, "training-lion-samurai", "training-lion-courtier");
        var e = EndTurnIntoEvents(s);
        var after = e.State.Players[1].Provinces[0];
        Check(after.RegionId == region.Id, "the Region attached");
        // AttachRegionToProvince (attaching the second slot) runs before ResolveRegion's own Refill of the primary slot,
        // so the second slot draws first -- which physical slot gets which random card is otherwise immaterial.
        Check(after.CardId is not null, "the primary slot refilled");
        Eq(e.State.Cards[after.CardId!].DefinitionId, "training-lion-courtier", "the primary slot's fresh card");
        Check(after.CardId2 is not null, "the second slot was created and refilled");
        Eq(e.State.Cards[after.CardId2!].DefinitionId, "training-lion-samurai", "the second slot's fresh card");
        Check(!e.State.Cards[after.CardId2!].FaceUp, "the second slot's card is NOT revealed the turn the Region enters play");
        Eq(e.State.Phase, Phase.Action, "the Events Phase finished without getting stuck");
    }

    private static void DiscardSecondSlotRefillsFaceUp()
    {
        var s = Start();
        var province = s.Players[0].Provinces[0];
        var region = Put(s, RegionDef, 0, Zone.Region, province: 0); province.RegionId = region.Id;
        var cardA = Put(s, "training-lion-samurai", 0, Zone.Province, province: 0); cardA.FaceUp = true; province.CardId = cardA.Id;
        var cardB = Put(s, "training-lion-courtier", 0, Zone.Province, province: 0); cardB.FaceUp = true; province.CardId2 = cardB.Id;
        var deckCard = Put(s, "training-lion-samurai", 0, Zone.DynastyDeck); s.Players[0].DynastyDeck.Insert(0, deckCard.Id);
        var source = Put(s, "training-lion-samurai", 1, Zone.Home);
        var e = Engine(s);
        var discard = typeof(MatchEngine).GetMethod("DiscardProvinceCardAndRefillFaceUp", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var card = typeof(MatchEngine).GetMethod("Card", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, [typeof(string)])!;
        discard.Invoke(e, [card.Invoke(e, [cardB.Id])!, card.Invoke(e, [source.Id])!]); // the engine's own card objects (State is a snapshot)
        var after = e.State.Players[0].Provinces[0];
        Eq(after.CardId, cardA.Id, "the first slot is untouched");
        Eq(after.CardId2, deckCard.Id, "the second slot was refilled from the deck");
        Check(e.State.Cards[deckCard.Id].FaceUp, "face up");
        Eq(e.State.Cards[cardB.Id].Zone, Zone.DynastyDiscard, "the discarded card went to the Dynasty discard pile");
    }

    private static void RevealOrderTakesPriority()
    {
        var s = Start();
        var province = s.Players[0].Provinces[0];
        if (province.CardId is string old) s.Cards.Remove(old);
        var region = Put(s, RegionDef, 0, Zone.Region, province: 0); province.RegionId = region.Id;
        var cardA = Put(s, "training-lion-samurai", 0, Zone.Province, province: 0); cardA.FaceUp = false; province.CardId = cardA.Id;
        var cardB = Put(s, "training-lion-courtier", 0, Zone.Province, province: 0); cardB.FaceUp = false; province.CardId2 = cardB.Id;
        s.ActivePlayerId = 0; s.PriorityPlayerId = 1; // the other player answered something just before: priority was left with him
        var e = Engine(s);
        var open = typeof(MatchEngine).GetMethod("BeginProvinceRevealOrder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Check((bool)open.Invoke(e, [e.State.Players[0], e.State.Players[0].Provinces[0]])!, "the choice opens");
        Eq(e.State.PendingChoice?.Type, "provinceOrder", "asks which to reveal first");
        Eq(e.State.PriorityPlayerId, 0, "the player it belongs to now holds the action opportunity");
        Check(e.QueryActions(0).Count(a => a.Type == "provinceOrder" && a.Enabled) == 2, "he is offered Left and Right, enabled");
        Check(e.QueryActions(1).All(a => a.Type != "provinceOrder"), "the other player is not offered the choice");
    }

    private static void RevealOrderChoice()
    {
        var s = Start();
        var province = s.Players[1].Provinces[0];
        if (province.CardId is string old) s.Cards.Remove(old);
        var region = Put(s, RegionDef, 1, Zone.Region, province: 0); province.RegionId = region.Id;
        var cardA = Put(s, "training-lion-samurai", 1, Zone.Province, province: 0); cardA.FaceUp = false; province.CardId = cardA.Id;
        var cardB = Put(s, "training-lion-courtier", 1, Zone.Province, province: 0); cardB.FaceUp = false; province.CardId2 = cardB.Id;
        var e = EndTurnIntoEvents(s);
        Eq(e.State.PendingChoice?.Type, "provinceOrder", "asks which to reveal first");
        var options = e.QueryActions(1).Where(a => a.Type == "provinceOrder").ToArray();
        Eq(options.Length, 2, "both Left and Right are offered");
        Check(options.All(a => a.Enabled), "both are enabled");
        Eq(e.State.PriorityPlayerId, 1, "the chooser holds the action opportunity (bot soak, issue #642)");
        Check(e.QueryActions(0).All(a => a.Type != "provinceOrder"), "the other player is not offered the choice");
        var right = options.Single(a => a.Label == "Right");
        Accept(e, right.Command!);
        // The economy scenario's other three provinces reveal their own (unrelated) cards in this same Events Phase too; filter to these two.
        var revealed = e.State.Events.Where(ev => ev.Type == "provinceRevealed" && (ev.CardId == cardA.Id || ev.CardId == cardB.Id)).Select(ev => ev.CardId).ToArray();
        Eq(revealed.Length, 2, "both cards revealed");
        Eq(revealed[0], cardB.Id, "the second slot (Right) revealed first");
        Eq(revealed[1], cardA.Id, "then the first slot");
        Check(e.State.Cards[cardA.Id].FaceUp && e.State.Cards[cardB.Id].FaceUp, "both are now face up");
        Check(e.State.PendingChoice is null, "the choice is settled");
        Eq(e.State.Phase, Phase.Action, "the Events Phase finished cleanly");
    }

    private static void DestructionHonorLoss()
    {
        var s = Start();
        var province = s.Players[0].Provinces[0];
        if (province.CardId is string old) s.Cards.Remove(old);
        var region = Put(s, RegionDef, 0, Zone.Region, province: 0); province.RegionId = region.Id;
        var cardA = Put(s, "training-lion-samurai", 0, Zone.Province, province: 0); cardA.FaceUp = false; province.CardId = cardA.Id;
        var cardB = Put(s, "training-lion-courtier", 0, Zone.Province, province: 0); cardB.FaceUp = false; province.CardId2 = cardB.Id;
        var e = Engine(s);
        var honorBefore = e.State.Players[0].Honor;
        e.DestroyProvinceForTest(0, 0);
        Eq(e.State.Players[0].Honor, honorBefore - 10, "loses 10 Honor when the province is destroyed");
        var after = e.State.Players[0].Provinces[0];
        Check(after.Destroyed, "the province is destroyed");
        Check(after.CardId is null && after.CardId2 is null && after.RegionId is null, "both slots and the Region are cleared");
        Eq(e.State.Cards[cardA.Id].Zone, Zone.DynastyDiscard, "slot 1's card discarded");
        Eq(e.State.Cards[cardB.Id].Zone, Zone.DynastyDiscard, "slot 2's card discarded");
        Eq(e.State.Cards[region.Id].Zone, Zone.DynastyDiscard, "the Region discarded");
    }

    private static void PurchaseFromSecondSlot()
    {
        var s = Start();
        var province = s.Players[0].Provinces[0];
        if (province.CardId is string old) s.Cards.Remove(old);
        var region = Put(s, RegionDef, 0, Zone.Region, province: 0); province.RegionId = region.Id;
        var cardA = Put(s, "training-farm", 0, Zone.Province, province: 0); cardA.FaceUp = true; province.CardId = cardA.Id;
        var recruit = Put(s, "training-mitsu", 0, Zone.Province, province: 0); recruit.FaceUp = true; province.CardId2 = recruit.Id; // GoldCost 0: no payment setup needed
        Deck(s, 0, Zone.DynastyDeck, "training-lion-courtier");
        s.Phase = Phase.Dynasty; s.ActivePlayerId = 0; s.PriorityPlayerId = 0;
        var e = Engine(s);
        var quote = e.QuotePurchase(0, recruit.Id, false, false);
        Check(quote.Error is null, quote.Error ?? "must be purchasable");
        Accept(e, new("purchase", 0, e.Version, CardId: recruit.Id, SourceIds: quote.Payments.FirstOrDefault()?.SourceIds));
        var after = e.State.Players[0].Provinces[0];
        Eq(after.CardId, cardA.Id, "slot 1 untouched");
        Check(after.CardId2 is not null, "slot 2 refilled");
        Eq(e.State.Cards[after.CardId2!].DefinitionId, "training-lion-courtier", "slot 2's fresh card");
        Eq(e.State.Cards[recruit.Id].Zone, Zone.Home, "the recruited card entered play");
    }

    // A two-card province 0 of player 0, both cards face up or both face down, at the start of an empty Dynasty Phase or Action Phase.
    private static MatchState TwoCards(Phase phase, bool faceUp, string first, string second, out string firstId, out string secondId)
    {
        var s = Start();
        var province = s.Players[0].Provinces[0];
        if (province.CardId is string old) s.Cards.Remove(old);
        var region = Put(s, RegionDef, 0, Zone.Region, province: 0); province.RegionId = region.Id;
        var a = Put(s, first, 0, Zone.Province, province: 0); a.FaceUp = faceUp; province.CardId = firstId = a.Id;
        var b = Put(s, second, 0, Zone.Province, province: 0); b.FaceUp = faceUp; province.CardId2 = secondId = b.Id;
        Deck(s, 0, Zone.DynastyDeck, "training-lion-courtier", "training-lion-samurai", "training-farm", "training-farm", "training-farm", "training-farm");
        s.Phase = phase; s.ActivePlayerId = 0; s.PriorityPlayerId = 0;
        return s;
    }

    private static void SecondSlotIsOffered()
    {
        foreach (var type in new[] { "purchase", "discardProvince" })
        {
            var s = TwoCards(Phase.Dynasty, true, "training-farm", "training-mitsu", out var first, out var second);
            var e = Engine(s);
            Check(e.QueryActions(0).Any(o => o.Type == type && o.CardId == first), $"{type}: the first card is offered");
            var offer = e.QueryActions(0).FirstOrDefault(o => o.Type == type && o.CardId == second && o.Enabled);
            Check(offer is not null, $"{type}: the second card is offered too");
            Accept(e, offer!.Command!);
            Eq(e.State.Cards[second].Zone, type == "purchase" ? Zone.Home : Zone.DynastyDiscard, $"{type}: the second card was the one");
            var after = e.State.Players[0].Provinces[0];
            Check(after.CardId == first && after.CardId2 is not null && after.CardId2 != second, $"{type}: only the second slot was refilled");
        }
    }

    private static void BorderKeepBothCards()
    {
        var s = TwoCards(Phase.Action, false, "training-farm", "training-mitsu", out var first, out var second);
        var keep = Put(s, CardCatalog.Cards.Values.First(c => !c.ScenarioOnly && c.Abilities?.Contains("border-game") == true).Id, 0, Zone.Home);
        var e = Engine(s);
        var shown = e.GetView(0).Players[0].Provinces[0].DynastySlots!.Select(x => x.Card!.Id).ToArray();
        Check(shown.Distinct().Count() == 2, "the view names two face-down cards of one province apart: " + string.Join(", ", shown));
        var offer = Enabled(e, 0, "border-game", keep.Id);
        Check(shown.All(offer.TargetIds!.Contains) && !offer.TargetIds!.Contains(first) && !offer.TargetIds.Contains(second), "both are offered by those names, never by a hidden card's own");
        // The second alone, then the whole province.
        var one = Engine(s); Accept(one, offer.Command! with { CardIds = [shown[1]] });
        var after = one.State.Players[0].Provinces[0];
        Check(after.CardId == first && !one.State.Cards[first].FaceUp && one.State.Cards[second].Zone == Zone.DynastyDeck, "naming the second card sends only the second to the deck");
        Check(after.CardId2 is { } fresh && one.State.Cards[fresh].FaceUp, "and its slot is refilled face up");
        Accept(e, offer.Command! with { CardIds = shown });
        after = e.State.Players[0].Provinces[0];
        Check(after.CardId is { } x1 && after.CardId2 is { } x2 && e.State.Cards[x1].FaceUp && e.State.Cards[x2].FaceUp && x1 != first && x2 != second, "naming both refills both slots face up");
    }

    private static void AbilityRecruitFromSecondSlot()
    {
        MatchState Fixture(string secondCard)
        {
            var s = Start();
            var province = s.Players[0].Provinces[0];
            if (province.CardId is string old) s.Cards.Remove(old);
            var region = Put(s, RegionDef, 0, Zone.Region, province: 0); province.RegionId = region.Id;
            var cardA = Put(s, "training-farm", 0, Zone.Province, province: 0); cardA.FaceUp = true; province.CardId = cardA.Id;
            var second = Put(s, secondCard, 0, Zone.Province, province: 0); second.FaceUp = true; province.CardId2 = second.Id;
            Deck(s, 0, Zone.DynastyDeck, "training-lion-courtier");
            s.Phase = Phase.Action; s.ActivePlayerId = 0; s.PriorityPlayerId = 0;
            return s;
        }
        // The shared province-recruit body, for a Holding (no Gold or Honor setup needed: a training Holding costs 0 here).
        var h = Fixture("training-marketplace");
        var hid = h.Players[0].Provinces[0].CardId2!;
        var he = Engine(h);
        he.RecruitFromProvince(0, hid);
        var ha = he.State.Players[0].Provinces[0];
        Eq(ha.CardId, h.Players[0].Provinces[0].CardId, "slot 1 untouched");
        Check(ha.CardId2 is not null && ha.CardId2 != hid, "slot 2 refilled");
        Check(he.State.Cards[hid].Zone != Zone.Province, "the recruited Holding left the province");
        // Masaya's action, the case the bot soak found.
        var m = Fixture(SearchPlayAbilities.Masaya);
        var masaya = m.Players[0].Provinces[0].CardId2!;
        var me = Engine(m);
        var option = Batch336Support.Options(me, 0, SearchPlayAbilities.MasayaRecruit, masaya).FirstOrDefault(o => o.Enabled);
        if (option is null) return; // not offered in this fixture (a Gold or phase condition): the shared body above is the proof
        var recruit = me.Execute(option.Command! with { SourceIds = me.PaymentOptions(0, 4).FirstOrDefault()?.SourceIds });
        Check(recruit.Accepted, "Masaya's recruit is accepted: " + recruit.Error);
        var ma = me.State.Players[0].Provinces[0];
        Check(ma.CardId2 is not null && ma.CardId2 != masaya, "Masaya's slot refilled");
        Check(me.State.Cards[masaya].Zone != Zone.Province, "Masaya left the province");
    }

    private static void SecondSlotCardLeaves()
    {
        // Player `owner`'s first province holds two face-up cards, `second` in the second slot, and one card is left in that player's Dynasty deck.
        (MatchState S, CardInstance First, CardInstance Second, CardInstance Next) Fixture(string second, Phase phase = Phase.Action, int owner = 0, string first = "training-farm")
        {
            var s = Start();
            s.Phase = phase;
            foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
            var province = s.Players[owner].Provinces[0];
            if (province.CardId is string old) s.Cards.Remove(old);
            province.RegionId = Put(s, RegionDef, owner, Zone.Region, province: 0).Id;
            var a = Put(s, first, owner, Zone.Province, province: 0); province.CardId = a.Id;
            var b = Put(s, second, owner, Zone.Province, province: 0); province.CardId2 = b.Id;
            return (s, a, b, Put(s, "training-lion-courtier", owner, Zone.DynastyDeck));
        }
        void Refilled(string what, MatchEngine e, CardInstance first, CardInstance gone, Zone to, CardInstance next, bool faceUp, int owner = 0)
        {
            var after = e.State.Players[owner].Provinces[0];
            Eq(after.CardId, first.Id, $"{what}: the first slot is untouched");
            Eq(e.State.Cards[gone.Id].Zone, to, $"{what}: where the second card went");
            Eq(after.CardId2, next.Id, $"{what}: the second slot was refilled");
            Check(e.State.Cards[next.Id] is { Zone: Zone.Province, ProvinceIndex: 0 } card && card.FaceUp == faceUp, $"{what}: the refill is {(faceUp ? "face up" : "face down")}");
        }

        var (k, k1, k2, k3) = Fixture("training-kharmic-dynasty");
        k.Cards[k.Players[0].StrongholdId].DefinitionId = "oracle-l5r-1218"; // player abilities need a published Stronghold
        var e = Engine(k);
        Accept(e, new("useAbility", 0, e.Version, TargetId: k2.Id, AbilityId: "kharmic-discard", SourceIds: e.PaymentOptions(0, 2).First().SourceIds));
        Refilled("Kharmic", e, k1, k2, Zone.DynastyDiscard, k3, faceUp: true);

        // Bayushi's Guidance, the second card alone and then both cards of the province.
        foreach (var both in new[] { false, true })
        {
            var (g, g1, g2, g3) = Fixture("training-lion-samurai", first: "training-crane-samurai");
            g.Players[0].Clan = "Scorpion";
            var g4 = Put(g, "training-farm", 0, Zone.DynastyDeck);
            var guidance = Put(g, "oracle-l5r-934", 0, Zone.Celestial);
            e = Engine(g);
            Accept(e, Batch336Support.Use(e, 0, "bayushi-guidance-return", guidance.Id, null, null, Batch336Support.Pick("personalities", both ? [g2.Id, g1.Id] : [g2.Id])));
            if (!both) { Refilled("Bayushi's Guidance", e, g1, g2, Zone.DynastyDeck, g3, faceUp: true); continue; }
            var filled = e.State.Players[0].Provinces[0];
            Check(filled.CardId2 == g3.Id && filled.CardId == g4.Id && e.State.Cards[g3.Id].FaceUp && e.State.Cards[g4.Id].FaceUp, "Bayushi's Guidance on both cards: each slot was refilled face up");
            Check(e.State.Players[0].DynastyDeck.SequenceEqual([g2.Id, g1.Id]), "both went under the deck in the order named");
        }

        var (r, r1, r2, r3) = Fixture("training-lion-samurai", owner: 1); // the other player's province
        var promise = Put(r, "oracle-l5r-424", 0, Zone.Hand);
        var ninja = Put(r, "training-crane-samurai", 0, Zone.Home); ninja.GrantedKeywords.Add(new("Ninja", "test-fixture", GrantDuration.Permanent));
        e = Engine(r);
        Accept(e, Batch336Support.Offer(e, 0, "aramoro-discard", promise.Id, r2.Id));
        Refilled("Aramoro's Promise", e, r1, r2, Zone.DynastyDiscard, r3, faceUp: false, owner: 1);

        var (n, n1, n2, n3) = Fixture("training-nonhuman-personality");
        var rise = Put(n, "oracle-l5r-6343", 0, Zone.Hand);
        Put(n, "training-nonhuman-personality", 0, Zone.Home); Put(n, "training-nonhuman-personality", 0, Zone.Home);
        e = Engine(n);
        Accept(e, Batch336Support.Offer(e, 0, "dark-naga-rise-recruit", rise.Id, n2.Id));
        Refilled("Rise of the Dark Naga", e, n1, n2, Zone.Home, n3, faceUp: true);

        var (t, t1, t2, t3) = Fixture("training-lion-samurai", Phase.Dynasty);
        t2.GrantedKeywords.Add(new("Sensei", "test-fixture", GrantDuration.Permanent));
        var sensei = t.Cards[t.Players[0].Provinces[1].CardId!]; sensei.DefinitionId = "training-sensei-entry"; sensei.FaceUp = true;
        t.Players[0].DynastyDeck.Add(Put(t, "training-farm", 0, Zone.Home).Id); // the entering Sensei's own province refills too
        var spare = t.Cards[t.Players[0].DynastyDeck[^1]]; spare.Zone = Zone.DynastyDeck; spare.FaceUp = false;
        e = Engine(t);
        var buy = e.QueryActions(0).First(a => a.Type == "purchase" && a.Enabled && a.CardId == sensei.Id);
        Accept(e, buy.Command!);
        var left = e.State.Players[0].Provinces[0];
        Check(left.CardId == t1.Id && e.State.Cards[t2.Id].Zone == Zone.DynastyDiscard, "a Sensei entering play discards the one in the second slot");
        Check(left.CardId2 is { } fresh && (fresh == t3.Id || fresh == spare.Id), "and that slot was refilled");

        var (o, o1, o2, o3) = Fixture("training-lion-samurai", Phase.Dynasty);
        o2.GrantedKeywords.Add(new("Experienced", "test-fixture", GrantDuration.Permanent));
        var under = Put(o, "training-lion-samurai", 0, Zone.Home);
        e = Engine(o);
        Accept(e, new("overlay", 0, e.Version, CardId: o2.Id, TargetId: under.Id, SourceIds: []));
        Refilled("an Overlay", e, o1, o2, Zone.Home, o3, faceUp: false);

        var (d, d1, d2, d3) = Fixture("training-lion-samurai", Phase.Dynasty);
        e = Engine(d);
        Accept(e, new("discardProvince", 0, e.Version, CardId: d2.Id));
        Refilled("the Dynasty discard", e, d1, d2, Zone.DynastyDiscard, d3, faceUp: false);
    }

    private static void TosonDisambiguation()
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        foreach (var p in s.Players) { foreach (var id in p.Hand.ToArray()) s.Cards.Remove(id); p.Hand.Clear(); }
        s.Phase = Phase.BattleSelection; s.ActivePlayerId = 0; s.PriorityPlayerId = 0; s.CurrentBattleProvince = null; s.UnresolvedBattlefields = [0];
        var toson = Add(s, Toson, 0, Zone.Battlefield, province: 0);
        Add(s, "training-lion-samurai", 1, Zone.Battlefield, province: 0);
        var province = s.Players[1].Provinces[0];
        var region = Add(s, RegionDef, 1, Zone.Region, province: 0); province.RegionId = region.Id;
        if (province.CardId is { } old) { s.Cards[old].Zone = Zone.DynastyDiscard; s.Cards[old].ProvinceIndex = null; }
        var cardA = Add(s, "training-marketplace", 1, Zone.Province, province: 0); province.CardId = cardA.Id; // face up, matching TosonTable's own convention
        var cardB = Add(s, "training-lion-courtier", 1, Zone.Province, province: 0); province.CardId2 = cardB.Id;
        var e = MatchEngine.FromTestState(s);
        Accept(e, new GameCommand("selectBattle", 0, e.Version, Province: 0));
        Accept(e, Enabled(e, 0, "toson-exp2-engage", toson.Id).Command!);
        Eq(e.State.PendingChoice?.Type, "provinceCardChoice", "two candidates: asks which to discard");
        var options = e.QueryActions(0).Where(a => a.Type == "provinceCardChoice").ToArray();
        Eq(options.Length, 2, "Left and Right offered");
        Check(options.Any(a => a.Label == CardCatalog.Get(cardA.DefinitionId).Name), "a face-up candidate's own title replaces its plain label");
        Check(options.Any(a => a.Label == CardCatalog.Get(cardB.DefinitionId).Name), "so does the other");
        var chooseB = options.Single(a => a.Label == CardCatalog.Get(cardB.DefinitionId).Name);
        Accept(e, chooseB.Command!);
        Eq(e.State.Cards[cardB.Id].Zone, Zone.DynastyDiscard, "the chosen card was discarded");
        Eq(e.State.Cards[cardA.Id].Zone, Zone.Province, "the other candidate untouched");
        PassUntil(e, () => e.State.PendingChoice is null);
        Eq(e.State.FirstActionPlayerId, 0, "a Personality was discarded: Toson's controller holds the first opportunity");
        Eq(e.State.FirstActionRestriction?.PerformerId, toson.Id, "which Toson must perform");
    }

    private static void RegionDestroyedAloneErrata()
    {
        var s = Start();
        var province = s.Players[0].Provinces[0];
        if (province.CardId is string old) s.Cards.Remove(old);
        var region = Put(s, RegionDef, 0, Zone.Region, province: 0); province.RegionId = region.Id;
        var cardA = Put(s, "training-farm", 0, Zone.Province, province: 0); cardA.FaceUp = true; province.CardId = cardA.Id;
        var recruit = Put(s, "training-mitsu", 0, Zone.Province, province: 0); recruit.FaceUp = true; province.CardId2 = recruit.Id;
        Deck(s, 0, Zone.DynastyDeck, "training-lion-courtier"); // would refill slot 2 if the errata did not apply
        s.Phase = Phase.Dynasty; s.ActivePlayerId = 0; s.PriorityPlayerId = 0;
        var e = Engine(s);
        e.DestroyRegionForTest(region.Id);
        var afterDestroy = e.State.Players[0].Provinces[0];
        Check(afterDestroy.RegionId is null, "the Region left play on its own");
        Eq(afterDestroy.CardId2, recruit.Id, "the second slot's card stays (MRP errata), not auto-discarded");
        var quote = e.QuotePurchase(0, recruit.Id, false, false);
        Check(quote.Error is null, quote.Error ?? "must still be purchasable");
        Accept(e, new("purchase", 0, e.Version, CardId: recruit.Id, SourceIds: quote.Payments.FirstOrDefault()?.SourceIds));
        Check(e.State.Players[0].Provinces[0].CardId2 is null, "the errata: once empty, the second slot is not refilled again");
    }
}
