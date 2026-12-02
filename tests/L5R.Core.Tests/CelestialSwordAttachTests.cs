using L5R.Core;
using System.Text.RegularExpressions;

// Issue #1434 (Mendon): every Celestial Sword ("Will only attach to a <Clan> Clan Personality") attaches to every Personality of that Clan, printed or granted, unless the Personality says it will
// not attach Items or Weapons. Togashi Kasuru and Togashi Tsukagi print "Dragon Clan" but the data held it only as their Clan, so the Sword of the Dragon offered neither (20 Personalities had that gap).
// Checked through the engine's own equip offer: the Personalities the Sword's equip action lists as targets.
internal static class CelestialSwordAttachTests
{
    private static void Check(bool ok, string message = "Assertion failed") => Batch336Support.Check(ok, message);
    private static void Eq<T>(T actual, T expected, string message = "Values differ") => Batch336Support.Eq(actual, expected, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone) => Batch336Support.Add(s, def, owner, zone);
    private static MatchState Table(Phase phase, int actor) => Batch336Support.Table(phase, actor);

    public static void Run(TestRunner runner)
    {
        runner.Run("celestial-sword-attach",
        [
            ("Celestial Swords: each attaches to every Personality aligned with its Clan (printed keyword or Clan alignment alone), never to another Clan's, and never to one that will not attach Items or Weapons", EverySwordEveryClanPersonality),
            ("Celestial Sword of the Dragon: Togashi Kasuru and Togashi Tsukagi (\"Dragon Clan\" printed, held as their Clan) are offered beside Togashi Rikyou", MendonsTogashi),
            ("Celestial Swords: a granted Clan keyword lets a Personality of another Clan take the Sword; a Personality whose Clan alignment was removed cannot; one that will not attach Items still cannot when granted", GrantedAndRemovedClan),
            ("Ring search destination: the Sword of the Dragon's found Ring is offered into play or into the hand, each answer naming the shown Ring", SearchDestinationNamesTheRing),
        ]);
    }

    private static readonly Regex RefusesItems = new(@"Will not attach (cards|[^.]*\b(Items|Weapons)\b)", RegexOptions.IgnoreCase); // "Will not attach Items", "... Followers or Items", Longtooth's "Will not attach cards"

    private static CardDefinition[] Swords() => CardCatalog.PlayableFromDecks
        .Where(d => d.Name.StartsWith("Celestial Sword of the ", StringComparison.Ordinal) && d.AttachRequiresKeyword is { } k && k.EndsWith(" Clan", StringComparison.Ordinal)).OrderBy(d => d.Id, StringComparer.Ordinal).ToArray();

    private static string[] Clans(CardDefinition d) => (d.Clans ?? [d.Clan]).Where(c => c is not null and not "Unaligned").ToArray();

    /// <summary>The Personalities the Sword's equip action offers, with every Personality in <paramref name="defs"/> at its owner's home and the Sword in hand during the Action phase.</summary>
    private static Dictionary<string, string> Offered(string swordId, IEnumerable<string> defs, Action<MatchState, Dictionary<string, CardInstance>>? edit = null)
    {
        var s = Table(Phase.Action, 0);
        var sword = Add(s, swordId, 0, Zone.Hand);
        var placed = defs.Distinct().ToDictionary(d => d, d => Add(s, d, 0, Zone.Home));
        edit?.Invoke(s, placed);
        var e = MatchEngine.FromTestState(s);
        var targets = e.QueryActions(0).Where(a => a.Type == "equip" && a.CardId == sword.Id).SelectMany(a => a.TargetIds ?? []).ToHashSet();
        Check(targets.Count > 0, $"{swordId} offered no equip target at all");
        return placed.Where(p => targets.Contains(p.Value.Id)).ToDictionary(p => p.Key, p => p.Value.Id);
    }

    private static void EverySwordEveryClanPersonality()
    {
        var personalities = CardCatalog.PlayableFromDecks.Where(d => d.Type == CardType.Personality).ToArray();
        Check(Swords().Length >= 8, "every Clan's Celestial Sword is in the catalogue: " + string.Join(", ", Swords().Select(s => s.Name)));
        foreach (var sword in Swords())
        {
            var clan = sword.AttachRequiresKeyword![..^" Clan".Length];
            var own = personalities.Where(p => Clans(p).Contains(clan)).ToArray();
            var others = personalities.Where(p => Clans(p).Length > 0 && !Clans(p).Contains(clan) && !(p.Keywords ?? []).Contains(sword.AttachRequiresKeyword)).Take(12).ToArray();
            Check(own.Length > 0, $"{sword.Name}: no {clan} Clan Personality in the catalogue");
            var offered = Offered(sword.Id, own.Concat(others).Select(p => p.Id));
            var refused = own.Where(p => RefusesItems.IsMatch(p.Text ?? "")).Select(p => p.Id).ToHashSet();
            var missing = own.Where(p => !refused.Contains(p.Id) && !offered.ContainsKey(p.Id)).Select(p => p.Name).ToArray();
            Check(missing.Length == 0, $"{sword.Name} refuses {clan} Clan Personalities: {string.Join(", ", missing)}");
            var wrong = refused.Where(offered.ContainsKey).Concat(others.Select(p => p.Id).Where(offered.ContainsKey)).ToArray();
            Check(wrong.Length == 0, $"{sword.Name} offered a Personality that may not take it: {string.Join(", ", wrong.Select(id => CardCatalog.Get(id).Name))}");
        }
    }

    private const string DragonSword = "oracle-l5r-10112", Kasuru = "oracle-l5r-9821", Tsukagi = "oracle-l5r-8591", Rikyou = "oracle-l5r-8568";

    private static void MendonsTogashi()
    {
        var offered = Offered(DragonSword, [Kasuru, Tsukagi, Rikyou]);
        Check(offered.Count == 3, "all three Togashi are offered: " + string.Join(", ", offered.Keys.Select(id => CardCatalog.Get(id).Name)));
    }

    private const string CrabSamurai = "oracle-l5r-3079" /* Hida Bushotsu */, Chiisai = "oracle-l5r-9803";

    private static void GrantedAndRemovedClan()
    {
        Check(Clans(CardCatalog.Get(CrabSamurai)).SequenceEqual(["Crab"]) && Clans(CardCatalog.Get(Chiisai)).SequenceEqual(["Crab"]), "fixtures: two Crab Clan Personalities");
        // Granted "Dragon Clan": a Crab Personality may take the Sword of the Dragon; Chiisai ("Will not attach Items") still may not.
        var granted = Offered(DragonSword, [CrabSamurai, Chiisai, Rikyou], (_, placed) =>
        {
            foreach (var id in new[] { CrabSamurai, Chiisai }) placed[id].GrantedKeywords.Add(new("Dragon Clan", "test-grant", GrantDuration.Permanent));
        });
        Check(granted.ContainsKey(CrabSamurai), "a Personality granted Dragon Clan takes the Sword of the Dragon");
        Check(!granted.ContainsKey(Chiisai), "Chiisai, granted Dragon Clan, still will not attach Items");
        // Without the grant neither Crab Personality may take it.
        var plain = Offered(DragonSword, [CrabSamurai, Rikyou]);
        Check(!plain.ContainsKey(CrabSamurai), "a Crab Personality does not take the Sword of the Dragon");
        // An alignment removed (Discovering a Conspiracy: "permanently remove his Clan Alignment keywords") takes the Clan Sword away with it.
        var removed = Offered(DragonSword, [Kasuru, Rikyou], (_, placed) => { placed[Kasuru].RemovedClanAffiliations.Add("Dragon"); placed[Kasuru].RemovedKeywords.Add("Dragon Clan"); });
        Check(!removed.ContainsKey(Kasuru) && removed.ContainsKey(Rikyou), "Kasuru without his Clan alignment is not a Dragon Clan Personality");
    }

    private const string RingOfWater = "oracle-l5r-6339";

    private static void SearchDestinationNamesTheRing()
    {
        var s = Table(Phase.Action, 0);
        var sword = Add(s, DragonSword, 0, Zone.Hand);
        var kasuru = Add(s, Kasuru, 0, Zone.Home);
        var ring = Add(s, RingOfWater, 0, Zone.FateDiscard);
        var e = MatchEngine.FromTestState(s);
        var equip = e.QueryActions(0).First(a => a.Enabled && a.Type == "equip" && a.CardId == sword.Id && a.TargetIds?.Contains(kasuru.Id) == true);
        Accept(e, equip.Command! with { TargetId = kasuru.Id });
        for (var i = 0; i < 6 && e.State.PendingChoice?.Type != "searchDestination"; i++)
        {
            var step = e.QueryActions(0).FirstOrDefault(a => a.Enabled && a.Type is "selectSearchCard" && a.Command?.Choice == RingOfWater)
                ?? e.QueryActions(0).FirstOrDefault(a => a.Enabled && a.Type is "declineReaction" or "passSearch" && e.State.PendingChoice?.Type != "searchDiscard");
            if (step is null) break;
            Accept(e, step.Command!);
        }
        Eq(e.State.PendingChoice?.Type, "searchDestination", "the found Ring waits for its destination");
        var answers = e.QueryActions(0).Where(a => a.Type == "chooseSearchDestination").ToArray();
        Check(answers.Length == 2 && answers.All(a => a.Enabled && a.DecisionCandidateIds is [var id] && id == ring.Id), "into play and into the hand, each naming the Ring: " + string.Join(" | ", answers.Select(a => a.Label)));
        Accept(e, answers.Single(a => a.Command!.Choice == "hand").Command!);
        Check(e.State.Cards[ring.Id].Zone == Zone.Hand && e.State.PendingChoice is null, "into the hand, and nothing is left waiting");
    }

    private static void Accept(MatchEngine e, GameCommand c)
    {
        var r = e.Execute(c with { ExpectedVersion = e.Version });
        Check(r.Accepted, $"{c.Type} refused: {r.Error}");
    }
}
