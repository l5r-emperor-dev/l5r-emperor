using L5R.Core;

// Issue #1309: the client greys a used printed ability on the card art and counts multi-use abilities ("1X"). The view must give the
// right count and limit, keep once-per-game and first-turn-only abilities grey for good, and say nothing about a face-down card.
internal static class AbilityUseViewTests
{
    public static void Run(TestRunner runner) => runner.Run("ability-use-view", [
        ("A twice-per-turn ability counts each use, is spent at the second and clears next turn", TwicePerTurnCounts),
        ("Border Keep: the first-turn refresh greys for good after the owner's first turn; the once-per-game refresh stays grey once used", BorderKeepPermanence),
        ("A face-down card shows no ability uses", FaceDownHidden),
        ("A Tactician's Tactical actions this turn show against his cap, in both seats", TacticianUses),
        ("Every extra-use source (Fires of War mark, Centering the Soul, Sycophant) raises the shown limit, so the box clears", ExtraUsesRaiseTheLimit),
        ("Issue #1364: a keyword from a live rule (Yayu's Cavalry on the other turn, the Emerald Armor's Imperial and Magistrate) reaches the view; printed, stored and face-down ones do not", LiveKeywords),
        ("Issue #1329: a face-up card's removed PRINTED keywords (a Clan alignment too) reach both seats in printed order; a keyword it never printed and a face-down card show none", RemovedPrintedKeywords),
    ]);

    private static void RemovedPrintedKeywords()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var card = Batch336Support.Add(s, Tomaru, 1, Zone.Home);
        var printed = CardCatalog.Get(Tomaru).Keywords!;
        Batch336Support.Check(View(s, 0, card.Id).RemovedPrintedKeywords is null, "nothing removed: nothing to cover");
        card.RemovedKeywords.AddRange(["Scout", "Mantis Clan", "Ninja"]); // Ninja is not printed on Tomaru
        var expected = printed.Where(k => k is "Scout" or "Mantis Clan").ToArray();
        foreach (var seat in new[] { 0, 1 })
            Batch336Support.Check(View(s, seat, card.Id).RemovedPrintedKeywords?.SequenceEqual(expected) == true,
                $"seat {seat}: {string.Join(", ", View(s, seat, card.Id).RemovedPrintedKeywords ?? [])}");
        card.FaceUp = false;
        Batch336Support.Check(View(s, 1, card.Id).RemovedPrintedKeywords is null, "a face-down card says nothing");
    }

    private static void LiveKeywords()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var yayuId = CardCatalog.Cards.Values.First(d => d.Effect == "cavalry-force-while-not-your-turn").Id;
        var yayu = Batch336Support.Add(s, yayuId, 1, Zone.Home);
        s.ActivePlayerId = 1;
        Batch336Support.Check(View(s, 0, yayu.Id).LiveKeywords is null, "Yayu on her own turn: no live keyword");
        s.ActivePlayerId = 0;
        foreach (var seat in new[] { 0, 1 })
            Batch336Support.Check(View(s, seat, yayu.Id).LiveKeywords?.SequenceEqual(["Cavalry"]) == true, $"seat {seat}: Yayu has Cavalry on the other player's turn: {string.Join(",", View(s, seat, yayu.Id).LiveKeywords ?? [])}");
        var wearer = Batch336Support.Add(s, Tomaru, 0, Zone.Home);
        Batch336Support.Add(s, PromoEmperorItemsAbilities.EmeraldArmor, 0, Zone.Attached, parent: wearer.Id);
        Batch336Support.Check(View(s, 0, wearer.Id).LiveKeywords?.SequenceEqual(["Imperial", "Magistrate"]) == true, "the Emerald Armor: " + string.Join(",", View(s, 0, wearer.Id).LiveKeywords ?? []));
        wearer.GrantedKeywords.Add(new("Imperial", "fixture", GrantDuration.Turn));
        Batch336Support.Check(View(s, 0, wearer.Id).LiveKeywords?.SequenceEqual(["Magistrate"]) == true, "a stored grant is shown from GrantedKeywords, not twice");
        Batch336Support.Check(!(View(s, 0, wearer.Id).LiveKeywords ?? []).Intersect(CardCatalog.Get(Tomaru).Keywords!).Any(), "a printed keyword is never live");
        yayu.FaceUp = false;
        Batch336Support.Check(MatchEngine.FromTestState(s).GetView(0).Players.SelectMany(p => p.Home).All(c => c.Id != yayu.Id || c.LiveKeywords is null), "a face-down card says nothing");
    }

    private const string Tomaru = "oracle-l5r-8893", BorderKeep = "oracle-l5r-1106";

    private static CardView View(MatchState s, int seat, string id) =>
        MatchEngine.FromTestState(s).GetView(seat).Players.SelectMany(p => p.Home).First(c => c.Id == id);

    private static AbilityUseView Use(MatchState s, string cardId, string key, int seat = 0) =>
        View(s, seat, cardId).AbilityUses?.FirstOrDefault(u => u.Key == key) ?? throw new Exception($"no use row for {key}");

    private static void TwicePerTurnCounts()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var card = Batch336Support.Add(s, Tomaru, 1, Zone.Home);
        var key = AbilityCatalog.All["tomaru-attack-3"].UsageKey ?? "tomaru-attack-3";
        var fresh = Use(s, card.Id, key);
        Batch336Support.Check(fresh is { Used: 0, Max: 2, Spent: false, Permanent: false }, $"unused: {fresh}");
        card.AbilityUses[key] = s.TurnNumber; card.AbilityUses["count:" + key] = s.TurnNumber * 1024 + 1;
        var once = Use(s, card.Id, key);
        Batch336Support.Check(once is { Used: 1, Max: 2, Spent: false }, $"after one use: {once}");
        card.AbilityUses["count:" + key] = s.TurnNumber * 1024 + 2;
        foreach (var seat in new[] { 0, 1 })
            Batch336Support.Check(Use(s, card.Id, key, seat) is { Used: 2, Max: 2, Spent: true, Permanent: false }, $"seat {seat} sees both uses spent");
        s.TurnNumber++;
        Batch336Support.Check(Use(s, card.Id, key) is { Used: 0, Spent: false }, "the next turn it is fresh");
    }

    private static void BorderKeepPermanence()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var keep = Batch336Support.Add(s, BorderKeep, 0, Zone.Home);
        var owner = s.Players[0];
        owner.TurnsTaken = 1;
        Batch336Support.Check(Use(s, keep.Id, "border-first") is { Spent: false, Permanent: false }, "available during the owner's first turn");
        Batch336Support.Check(Use(s, keep.Id, "border-game") is { Spent: false, Permanent: false }, "once-per-game refresh unused");
        s.ActivePlayerId = 1;
        Batch336Support.Check(Use(s, keep.Id, "border-first") is { Spent: true, Permanent: true }, "greyed once the owner's first turn has ended, though never used");
        keep.AbilityUses["border-game"] = s.TurnNumber;
        s.TurnNumber += 5; owner.TurnsTaken = 4; s.ActivePlayerId = 0;
        Batch336Support.Check(Use(s, keep.Id, "border-game") is { Used: 1, Spent: true, Permanent: true }, "the once-per-game refresh stays grey turns later");
    }

    private static void FaceDownHidden()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var card = Batch336Support.Add(s, Tomaru, 1, Zone.Home);
        card.FaceUp = false;
        foreach (var seat in new[] { 0, 1 })
        {
            var view = MatchEngine.FromTestState(s).GetView(seat).Players.SelectMany(p => p.Home).FirstOrDefault(c => c.Id == card.Id);
            Batch336Support.Check(view is null || view.AbilityUses is null && view.TacticalUses is null, $"seat {seat} learns nothing from a face-down card");
        }
    }

    private static void ExtraUsesRaiseTheLimit()
    {
        var s = Batch336Support.Table(Phase.Action, 0);
        var political = CardCatalog.PlayableFromDecks.First(d => d.Type == CardType.Personality && AbilityRegionCards.Groups(d.Abilities ?? []) is [var g]
            && AbilityCatalog.All[g.Ids[0]] is { UsesPerTurn: 1, OncePerGame: false } a && (a.ActionKeywords ?? []).Contains("Political"));
        var card = Batch336Support.Add(s, political.Id, 0, Zone.Home);
        var key = AbilityRegionCards.Groups(political.Abilities!)[0].Key;
        card.AbilityUses[key] = s.TurnNumber;
        Batch336Support.Check(Use(s, card.Id, key) is { Used: 1, Max: 1, Spent: true }, "one use spends a once-per-turn ability");
        foreach (var (mark, value, source) in new[] {
            (MatchEngine.SecondUseKey, s.TurnNumber, "The Fires of War / additional-time mark"),
            ("p3:additional-use", s.TurnNumber * 1024 + 1, "Centering the Soul"),
            (WlItemsMiscFollowerAbilities.SycophantsMark, s.TurnNumber, "Sycophant (Political)") })
        {
            card.AbilityUses[mark] = value;
            var view = Use(s, card.Id, key);
            Batch336Support.Check(view is { Max: 2, Spent: false }, $"{source} gives a second use: {view}");
            card.AbilityUses.Remove(mark);
        }
    }

    private static void TacticianUses()
    {
        var def = CardCatalog.PlayableFromDecks.First(d => d.Type == CardType.Personality && (d.Keywords ?? []).Contains("Tactician"));
        var s = Batch336Support.Table(Phase.Battle, 0);
        var card = Batch336Support.Add(s, def.Id, 0, Zone.Home);
        Batch336Support.Check(View(s, 0, card.Id).TacticalUses is { Used: 0, Cap: 1 }, "an unused Tactician");
        s.P1.TacticalActions[$"{card.Id}|{s.TurnNumber}"] = 1;
        foreach (var seat in new[] { 0, 1 })
            Batch336Support.Check(View(s, seat, card.Id).TacticalUses is { Used: 1, Cap: 1 }, $"seat {seat} sees his Tactical action used");
        s.TurnNumber++;
        Batch336Support.Check(View(s, 0, card.Id).TacticalUses is { Used: 0 }, "fresh next turn");
    }
}

// Issue #1309: every printed ability the client greys must have its box on the scan, or a used ability would silently show nothing.
// A newly wired card fails here until tools/content/ability_regions/build.py has located it (or overrides.json supplies the box).
internal static class AbilityRegionCoverageTests
{
    public static void Run(TestRunner runner) => runner.Run("ability-region-coverage", [
        ("Every marked printed ability and printed Tactician has a box in ability-regions.json", EveryAbilityHasABox),
        ("Issue #1442: every printed Clan keyword has a box, so a Personality that loses its Clan alignment is not still shown with it", EveryClanKeywordHasABox),
        ("Issue #1442: the 21 Personalities given their Clan keyword in #1440 lose it with their alignment, and the client is told and can cover it", ClanKeywordGoesWithTheAlignment),
    ]);

    private static System.Text.Json.JsonElement Regions()
    {
        var path = Path.Combine(Batch336Support.RepoRoot(), "src", "L5R.Client", "Content", "ability-regions.json");
        return System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("cards");
    }

    private static bool HasKeywordBox(System.Text.Json.JsonElement cards, CardDefinition card, string keyword) =>
        card.ArtworkKey is { } art && cards.TryGetProperty(art[(art.LastIndexOf('/') + 1)..], out var entry)
        && entry.TryGetProperty("kw", out var boxes) && boxes.TryGetProperty(keyword, out _);

    // The OCR may miss an ordinary keyword (that card just keeps showing it), but a Clan keyword is lost by whole effects (Discovering a Conspiracy, Red Crane Dojo).
    private static void EveryClanKeywordHasABox()
    {
        var cards = Regions();
        var missing = AbilityRegionCards.Rows().Where(row => row.Card.Type == CardType.Personality)
            .SelectMany(row => (row.Card.Keywords ?? []).Where(k => k.EndsWith(" Clan", StringComparison.Ordinal) && !HasKeywordBox(cards, row.Card, k))
                .Select(k => $"{row.Card.Name} ({row.Card.Id}): {k}")).ToList();
        Batch336Support.Check(missing.Count == 0, "Clan keywords without a box; run python tools/content/ability_regions/build.py --cards <ids>:\n" + string.Join("\n", missing.Take(20)));
    }

    private static readonly string[] ClanKeywordAddedIn1440 = [
        "oracle-l5r-10861", "oracle-l5r-10581", "oracle-l5r-10869", "oracle-l5r-1736", "oracle-l5r-10660", "oracle-l5r-10575", "oracle-l5r-10832",
        "oracle-l5r-10862", "oracle-l5r-10242", "oracle-l5r-10835", "oracle-l5r-10576", "oracle-l5r-10663", "oracle-l5r-5290", "oracle-l5r-10887",
        "oracle-l5r-10865", "oracle-l5r-10082", "oracle-l5r-10633", "oracle-l5r-9821", "oracle-l5r-8591", "oracle-l5r-10621", "oracle-l5r-10890"];

    private static void ClanKeywordGoesWithTheAlignment()
    {
        var cards = Regions();
        foreach (var id in ClanKeywordAddedIn1440)
        {
            var def = CardCatalog.Get(id);
            var clanKeyword = $"{def.Clan} Clan";
            var s = Batch336Support.Table(Phase.Action, 0);
            var card = Batch336Support.Add(s, id, 0, Zone.Home);
            var e = MatchEngine.FromTestState(s);
            Batch336Support.Check(e.HasKeyword(card.Id, clanKeyword) && !e.HasKeyword(card.Id, "Unaligned"), $"{def.Name}: {clanKeyword} before");
            e.RemoveClanAlignmentsForTest(card.Id);
            Batch336Support.Check(!e.HasKeyword(card.Id, clanKeyword) && e.HasKeyword(card.Id, "Unaligned"), $"{def.Name}: loses {clanKeyword} with the alignment");
            foreach (var seat in new[] { 0, 1 })
            {
                var view = e.GetView(seat).Players.SelectMany(p => p.Home).First(c => c.Id == card.Id);
                Batch336Support.Check(view.RemovedPrintedKeywords?.Contains(clanKeyword) == true, $"{def.Name}: seat {seat} is told {clanKeyword} is gone");
            }
            Batch336Support.Check(HasKeywordBox(cards, def, clanKeyword), $"{def.Name}: the art has a box to cover {clanKeyword}");
        }
    }

    private static void EveryAbilityHasABox()
    {
        var path = Path.Combine(Batch336Support.RepoRoot(), "src", "L5R.Client", "Content", "ability-regions.json");
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var cards = doc.RootElement.GetProperty("cards");
        var missing = new List<string>();
        foreach (var row in AbilityRegionCards.Rows())
        {
            var file = row.Card.ArtworkKey is { } art ? art[(art.LastIndexOf('/') + 1)..] : "";
            if (!cards.TryGetProperty(file, out var entry)) { missing.Add($"{row.Card.Name} ({row.Card.Id}): no entry"); continue; }
            var keys = entry.GetProperty("a").EnumerateArray().Select(a => a.GetProperty("k").GetString()).ToHashSet();
            missing.AddRange(row.Groups.Where(g => !keys.Contains(g.Key)).Select(g => $"{row.Card.Name} ({row.Card.Id}): {g.Key}"));
            if (row.PrintedTactician && !entry.TryGetProperty("t", out _)) missing.Add($"{row.Card.Name} ({row.Card.Id}): Tactician keyword");
        }
        Batch336Support.Check(missing.Count == 0, "missing boxes; run python tools/content/ability_regions/build.py:\n" + string.Join("\n", missing.Take(20)));
    }
}
