using System.Text.RegularExpressions;
using L5R.Core;
using static Batch336Support;

// Issue #1797 (Mendon, 2026-12-31; ruling R-128): "your performing Scout" names no card type, so a Follower with the keyword may perform it, as #1692 settled for Yojimbo. "Scout Personality" means a Personality.
internal static class KeywordPerformerTests
{
    private const string Enemy = "training-lion-samurai", Samurai = "training-crane-samurai", Shugenja = "training-shugenja";
    private static readonly string Survivor = Named("Kyuden Hida Survivor");
    private static string Named(string name) => CardCatalog.Cards.Values.First(c => c.Name == name && !c.Id.StartsWith("training")).Id;
    private static void Check(bool ok, string message) => Batch336Support.Check(ok, message);
    private static CardInstance Add(MatchState s, string def, int owner, Zone zone, bool bowed = false, int? province = null, string? parent = null) => Batch336Support.Add(s, def, owner, zone, bowed, province, parent);
    private static void Accept(MatchEngine e, GameCommand command) { var result = e.Execute(command); Check(result.Accepted, $"{command.AbilityId}: {result.Error}"); }

    public static void Run(TestRunner runner) => runner.Run("keyword-performers", [
        ("Kyuden Hida Survivor performs Disrupting Communication: he bows, not his Personality, and the enemy card bows", SurvivorDisrupts),
        ("every card that says \"performing [keyword]\" without \"Personality\" admits a Follower, and no other card does", EveryCardText),
        ("a Follower may perform each of them wherever a Personality with the keyword may", SameAsAPersonality),
        ("Falling Leaf Strike and The Sound of Thunder move the performer: a Follower performs them at the battle, not from home, and never leaves his unit", NoLoneMove),
        ("The Serpent's Deception compares his whole unit and he contributes Force while bowed", BowedFollowerContributes),
        ("a game recorded before rules revision 27 keeps Personalities only", OlderGamesAsPlayed),
    ]);

    private static CardInstance Give(CardInstance card, params string[] keywords) { foreach (var k in keywords) card.GrantedKeywords.Add(new(k, "test", GrantDuration.Permanent)); return card; }

    // Player 0 to act in a battle with a unit of one Follower there, and an enemy.
    private static (MatchState S, CardInstance Host, CardInstance Follower, CardInstance Foe) Battle(string follower)
    {
        var s = Table(Phase.Battle, 0); s.PriorityPlayerId = 0;
        var host = Add(s, Samurai, 0, Zone.Battlefield, province: 0);
        return (s, host, Add(s, follower, 0, Zone.Attached, province: 0, parent: host.Id), Add(s, Enemy, 1, Zone.Battlefield, province: 0));
    }

    private static void SurvivorDisrupts()
    {
        var (s, host, scout, foe) = Battle(Survivor);
        Add(s, Samurai, 1, Zone.Hand);
        var card = Add(s, Named("Disrupting Communication"), 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Check(!CanUse(e, 0, "p5-disrupting-communication", card.Id, host.Id), "his Personality is no Scout");
        Accept(e, Offer(e, 0, "p5-disrupting-communication", card.Id, foe.Id, scout.Id));
        Check(e.State.Cards[scout.Id].Bowed && !e.State.Cards[host.Id].Bowed && e.State.Cards[foe.Id].Bowed, "the Survivor bowed as the cost, his Personality did not, and the enemy card bowed");
    }

    private static void EveryCardText()
    {
        var printed = CardCatalog.Cards.Values.Where(c => c.Type == CardType.Follower && !c.Id.StartsWith("training")).SelectMany(c => c.Keywords ?? []).ToHashSet();
        var wrong = new List<string>(); var admitted = 0;
        foreach (var card in CardCatalog.Cards.Values.Where(c => !c.Id.StartsWith("training")))
            foreach (var id in card.Abilities ?? [])
            {
                if (!AbilityCatalog.All.TryGetValue(id, out var ability) || ability.RequiredKeywords is not { Length: > 0 } keywords || ability.Performer?.Contains("personality") != true || !keywords.All(printed.Contains)) continue;
                if (KeywordPerformers.AttachToThePerformer.Contains(id)) continue;
                // The printed words that name the performer; a card with two such actions names both.
                string[] Phrases(string lead) => Regex.Matches(card.Text ?? "", lead + @" (?:[a-z]+ )*" + Regex.Escape(keywords[0]) + @"\b( \w+)?").Select(m => m.Value).ToArray();
                var phrases = Phrases("performing") is { Length: > 0 } named ? named : Phrases("your"); // Strength in the Earth: "Target your unbowed Monk"
                var typed = phrases.Length == 0 || phrases.Any(p => p.Contains("Personalit"));
                if (ability.FollowerMayPerform) admitted++;
                if (ability.FollowerMayPerform == typed) wrong.Add($"{card.Name}, {id}: {string.Join(" | ", phrases)}");
            }
        Check(wrong.Count == 0, "the printed performer and KeywordPerformers disagree:\n" + string.Join("\n", wrong));
        Check(admitted > 40, $"only {admitted} abilities read");
    }

    private static void SameAsAPersonality()
    {
        var different = new List<string>(); var used = new List<string>(); var idle = new List<string>();
        foreach (var (id, ability) in AbilityCatalog.All.Where(a => a.Value.FollowerMayPerform))
        {
            var (s, host, follower, foe) = Battle(Survivor);
            var man = Add(s, Samurai, 0, Zone.Battlefield, province: 0);
            Give(follower, ability.RequiredKeywords!); Give(man, ability.RequiredKeywords!);
            foreach (var c in new[] { follower, man }) c.Modifiers.Add(new("test", "test", "Force", 9));
            foe.Modifiers.Add(new("test", "test", "Chi", -CardCatalog.Get(Enemy).Chi)); // no more Chi than a Follower has
            s.UnresolvedBattlefields.Add(1);
            Add(s, Named("Ring of Fire"), 0, Zone.Home); foreach (var kiho in new[] { "Chokehold", "Engulfing Flames" }) Add(s, Named(kiho), 0, Zone.FateDiscard);
            if (ability.Timing is not ("Battle" or "BattleOrOpen" or "Reaction")) { s.Phase = Phase.Action; s.CurrentBattleProvince = null; if (ability.Timing == "Limited") s.ActivePlayerId = 0; }
            var printed = CardCatalog.Cards.Values.First(c => c.Abilities?.Contains(id) == true && !c.Id.StartsWith("training"));
            var caster = Add(s, Shugenja, 0, Zone.Battlefield, province: 0);
            var card = printed.Type is CardType.Spell ? Add(s, printed.Id, 0, Zone.Attached, province: 0, parent: caster.Id) : id == EmperorP5Abilities.TsubuteDestroy ? Add(s, printed.Id, 0, Zone.Attached, province: 0, parent: man.Id) : Add(s, printed.Id, 0, Zone.Hand);
            if (id == "requesting-reinforcements-recruit") { var recruit = Add(s, Named("Moshi Madoka"), 0, Zone.Province, province: 2); recruit.FaceUp = true; s.Players[0].Provinces[2].CardId = recruit.Id; for (var i = 0; i < 6; i++) Add(s, CardCatalog.Cards.Values.First(c => c.Type == CardType.Holding && c.GoldProduction >= 4).Id, 0, Zone.Home); }
            if (id == "sentinel-spirit-watch") s.ActivePlayerId = 1;
            var engage = ability.Timing == "Reaction";
            if (engage) { s.Phase = Phase.BattleSelection; s.CurrentBattleProvince = null; s.UnresolvedBattlefields = [0]; }
            var e = MatchEngine.FromTestState(s);
            if (engage) { Accept(e, new GameCommand("selectBattle", 0, e.Version, Province: 0)); Eq(e.State.PendingChoice?.Type, "engageReaction", $"{id}: the engage window"); }
            bool personality = CanUse(e, 0, id, card.Id, man.Id), him = CanUse(e, 0, id, card.Id, follower.Id);
            if (personality != him) different.Add($"{id}: Personality {personality}, Follower {him}: {string.Join("; ", Options(e, 0, id, card.Id, follower.Id).Select(o => o.Reason).Distinct())}");
            (personality ? used : idle).Add(id);
        }
        Check(different.Count == 0, "a Follower is refused where a Personality is not:\n" + string.Join("\n", different));
        Check(idle.Count == 0, $"not usable here, so not tested: {string.Join(", ", idle)}");
    }

    private static void NoLoneMove()
    {
        foreach (var (name, id, keyword) in new[] { ("Falling Leaf Strike", "falling-leaf-strike", "Monk"), ("The Sound of Thunder", "sound-of-thunder-move", "Battle Maiden") })
        {
            var (s, host, follower, foe) = Battle(Survivor); Give(follower, keyword);
            foe.Modifiers.Add(new("test", "test", "Force", 9));
            var card = Add(s, Named(name), 0, Zone.Hand);
            var e = MatchEngine.FromTestState(s); var force = e.CardForceForTest(foe.Id);
            Accept(e, Offer(e, 0, id, card.Id, foe.Id, follower.Id));
            var after = e.State.Cards;
            Check(after[follower.Id].Zone == Zone.Attached && after[follower.Id].AttachedTo == host.Id && after[host.Id].Zone == Zone.Battlefield, $"{name}: he stays attached to his Personality");
            Eq(e.CardForceForTest(foe.Id), force - 3, $"{name}: the enemy has -3F");
            // From home a Personality with the keyword may perform it, because it brings him in. A Follower may not.
            var (t, away, scout, _) = Battle(Survivor); Give(scout, keyword); Give(away, keyword);
            away.Zone = Zone.Home; away.ProvinceIndex = null; scout.ProvinceIndex = null;
            Add(t, Samurai, 0, Zone.Battlefield, province: 0);
            var played = Add(t, Named(name), 0, Zone.Hand); var f = MatchEngine.FromTestState(t);
            Check(CanUse(f, 0, id, played.Id, away.Id) && !CanUse(f, 0, id, played.Id, scout.Id), $"{name}: from home, the Personality only");
        }
    }

    private static void BowedFollowerContributes()
    {
        var (s, host, follower, foe) = Battle(Survivor); Give(follower, "Monk"); follower.Bowed = true;
        host.Modifiers.Add(new("test", "test", "Force", 20)); // his unit's total Force is the higher one, his own is not
        var card = Add(s, Named("The Serpent's Deception"), 0, Zone.Hand);
        var e = MatchEngine.FromTestState(s);
        Accept(e, Offer(e, 0, "serpents-deception-move", card.Id, foe.Id, follower.Id));
        Check(e.State.Cards[foe.Id].Zone == Zone.Home && e.State.Cards[follower.Id].DeepRootsTurn == e.State.TurnNumber, "the enemy went home and he contributes Force while bowed");
    }

    private static void OlderGamesAsPlayed()
    {
        var (s, _, scout, _) = Battle(Survivor); s.RulesRevision = 26;
        var card = Add(s, Named("Disrupting Communication"), 0, Zone.Hand);
        Check(!CanUse(MatchEngine.FromTestState(s), 0, "p5-disrupting-communication", card.Id, scout.Id), "revision 26: Personalities only");
    }
}
