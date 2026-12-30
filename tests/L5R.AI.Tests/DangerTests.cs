using L5R.AI;
using L5R.Core;

// Issue #1740: how dangerous an opposing card is to the bot's own deck (TrainingOpponent.Danger.cs).
//   L5R_DANGER_REPORT=<file>  --filter danger-report   the pool decks' profiles, every Personality's and Holding's danger to each of them, and the timed abilities nothing can read
internal static class DangerTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static readonly string Pool = "src/L5R.Client/Content/preloaded-decks.json";
    internal static DeckProfile Of(Deck deck) { var d = CustomPractice.Resolve(deck); return DeckProfile.Of(d.Cards.SelectMany(c => Enumerable.Repeat(CardCatalog.Cards[c.Id], d.Count(c.Id)))); }

    private static DeckProfile Pooled(string name) => Of(DeckArchetypeTests.PoolDecks(Pool).First(p => p.Name == name).Deck);
    private static double Danger(string ability, DeckProfile deck) => TrainingOpponent.AbilityDanger(deck, BattlePolicyTests.Battle(4, 4, 5, true, null, [], enemyHand: 0).Players[0], CardCatalog.Cards.Values.First(c => c.Type == CardType.Personality), [ability]);

    public static readonly (string, Action)[] Tests =
    [
        ("Danger (issue #1740): bowing every attachment is a danger to a deck of attachments and hardly any to a deck without them; bowing a Personality is more of one to a deck that cannot straighten", () =>
        {
            var spells = Pooled("Phoenix Talons"); var bare = Pooled("Spider Conquer"); var stuck = Pooled("Crane Dominance");
            Check(Danger("nori-bow-attachments", spells) > 4 * Danger("nori-bow-attachments", bare), $"attachments: {Danger("nori-bow-attachments", spells):0.0} against {Danger("nori-bow-attachments", bare):0.0}");
            Check(Danger("training-bow-enemy", stuck) > 1.5 * Danger("training-bow-enemy", spells), $"few straighteners: {Danger("training-bow-enemy", stuck):0.0} against {Danger("training-bow-enemy", spells):0.0}");
        }),
        ("Danger (issue #1740): the enemy bowed is the one dangerous to this deck; the same position with another deck, or without the rule, bows the bigger body", () =>
        {
            var nori = new CardView("nori", CardCatalog.Cards.Values.First(c => c.Type == CardType.Personality && c.Abilities?.Contains("nori-bow-attachments") == true) with { Abilities = ["nori-bow-attachments"], Keywords = [] }, 1, Zone.Battlefield, true, false, 0, null, 2);
            var plain = CardCatalog.Cards.Values.First(c => c.Type == CardType.Personality && c.Force == 4 && (c.Abilities?.Length ?? 0) == 0 && c.Keywords?.Contains("Tactician") != true);
            var v = BattlePolicyTests.Battle(6, 4, 10, true, null, [nori], enemyHand: 5);
            v = v with { Players = [v.Players[0], v.Players[1] with { Army = [new CardView("enemy-main", plain, 1, Zone.Battlefield, true, false, 0, null, 4), nori] }] };
            string Bowed(DeckProfile deck, params string[] rules) => TrainingOpponent.Choose(v, [BattlePolicyTests.Pass(v), BattlePolicyTests.Use(v, "training-bow-at-battle", "own-main", null, ["enemy-main", "nori"])],
                new BotContext { Rules = new HashSet<string>(rules), UsePlannerTriage = false, Profile = deck }).Command?.TargetId ?? "none";
            Check(Bowed(Pooled("Phoenix Talons"), "hlDanger") == "nori", "a deck of Spells bows Nori: " + Bowed(Pooled("Phoenix Talons"), "hlDanger"));
            Check(Bowed(Pooled("Spider Conquer"), "hlDanger") == "enemy-main", "a deck with no attachments bows the Force 4: " + Bowed(Pooled("Spider Conquer"), "hlDanger"));
            Check(Bowed(Pooled("Phoenix Talons")) == "enemy-main", "without the rule nothing changes: " + Bowed(Pooled("Phoenix Talons")));
        }),
        ("Danger (issue #1740): an Attack takes the most dangerous card it destroys, never a bigger threat that survives it, and is not made when nothing would be destroyed", () =>
        {
            CardDefinition Body(int force) => CardCatalog.Cards.Values.First(c => c.Type == CardType.Personality && c.Force == force && (c.Abilities?.Length ?? 0) == 0 && c.Keywords?.Contains("Tactician") != true);
            CardView Foe(string id, int force, params string[] abilities) => new(id, Body(force) with { Abilities = abilities }, 1, Zone.Battlefield, true, false, 0, null, force);
            var v = BattlePolicyTests.Battle(6, 4, 10, true, null, [], enemyHand: 5);
            v = v with { Players = [v.Players[0], v.Players[1] with { Army = [Foe("threat", 6, "nori-bow-attachments"), Foe("big", 4), Foe("bower", 3, "training-bow-enemy")] }] };
            string Aimed(params string[] destroys) => TrainingOpponent.Choose(v, [BattlePolicyTests.Pass(v), BattlePolicyTests.Use(v, "asako-ume-attack", "own-main", null, ["threat", "big", "bower"]) with { Attack = new("Ranged", "own-main", DestroysTargets: destroys) }],
                new BotContext { Rules = new HashSet<string>(["hlDanger"]), Profile = Pooled("Phoenix Talons") }).Command is { Type: "useAbility" } c ? c.TargetId ?? "none" : "pass";
            Check(Aimed("big", "bower") == "bower", "of the two it destroys, the one that bows, not the bigger body or the threat that survives: " + Aimed("big", "bower"));
            Check(Aimed("threat", "big", "bower") == "threat", "the threat, once the Attack destroys it: " + Aimed("threat", "big", "bower"));
            Check(Aimed() == "pass", "nothing would be destroyed: " + Aimed());
            var empty = v with { Players = [v.Players[0], v.Players[1] with { Army = [] }] };
            string Undefended(params string[] rules) => TrainingOpponent.Choose(empty, [BattlePolicyTests.Pass(empty), BattlePolicyTests.Use(empty, "breath-heavens-attack", "own-main", null, []) with { Attack = new("Ranged", "own-main") }],
                new BotContext { Rules = new HashSet<string>(rules), Profile = Pooled("Phoenix Talons") }).Command?.Type ?? "none";
            Check(Undefended("hlDanger") == "pass", "Mendon's Q11: no Attack into an undefended battle, whatever else the card does: " + Undefended("hlDanger"));
        }),
        ("Danger (issue #1740): an unseen Dynasty card is a Personality about half the time before anything is seen, a little less often after a run of Personalities", () =>
        {
            var fresh = TrainingOpponent.UnseenPersonality(40, 0, 0); var many = TrainingOpponent.UnseenPersonality(40, 20, 16); var few = TrainingOpponent.UnseenPersonality(40, 20, 5);
            Check(Math.Abs(fresh - .51) < .01, $"fresh {fresh:0.00}"); Check(many < fresh - .02 && few > fresh + .02, $"after 16 of 20: {many:0.00}; after 5 of 20: {few:0.00}");
            Check(TrainingOpponent.UnseenPersonality(0, 3, 1) is > .4 and < .6, "an older view without the counts falls back to the ordinary share");
        }),
        ("Danger (issue #1740): the deck's profile is read from a redealt copy of the match and is the decklist's own", () =>
        {
            var decks = DeckArchetypeTests.PoolDecks(Pool).ToArray(); var game = MatchEngine.CreateCustomMatch(7, decks.First(d => d.Name == "Phoenix Talons").Deck, decks.First(d => d.Name == "Spider Conquer").Deck);
            foreach (var (seat, name) in new[] { (0, "Phoenix Talons"), (1, "Spider Conquer") })
            {
                var read = DeckProfile.Of(game.Sample(seat, 3), seat); var list = Pooled(name);
                Check(Math.Abs(read.Attachments - list.Attachments) < 1 && read.People.Length == list.People.Length && read.Archetype.Primary == list.Archetype.Primary, $"{name}: {read.Attachments:0.0}/{read.People.Length} against {list.Attachments:0.0}/{list.People.Length}");
            }
        })
    ];

    public static readonly (string, Action)[] Report =
    [
        ("danger-report (opt-in, set L5R_DANGER_REPORT)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_DANGER_REPORT") is not { Length: > 0 } output) { Console.WriteLine("  SKIP: set L5R_DANGER_REPORT"); return; }
            var lines = new List<string>(); var decks = DeckArchetypeTests.PoolDecks(Pool).Select(p => (p.Name, Deck: Of(p.Deck))).ToArray();
            foreach (var (name, d) in decks) lines.Add($"deck\t{name}\t{d.Attachments:0.0}\t{d.Followers:0.0}\t{d.Straighteners:0.0}\t{d.People.Length}\t{d.People.Average(p => p.Force):0.0}\t{d.Archetype.Primary}/{d.Archetype.Secondary}");
            foreach (var (name, list) in DeckArchetypeTests.PoolDecks(Pool))
            {
                var g = MatchEngine.CreateCustomMatch(1, list, list); var start = g.GetView(0).Players[0]; var dyn = g.State.Cards.Values.Where(c => c.OwnerId == 0 && c.Zone is Zone.DynastyDeck or Zone.Province).Where(c => c.OwnerId == 0).Select(c => CardCatalog.Cards[c.DefinitionId]).ToArray();
                lines.Add($"dynasty\t{name}\t{start.DynastyDeckStart}\t{dyn.Length}\t{dyn.Count(d => d.Type == CardType.Personality)}\t{dyn.Count(d => d.Type == CardType.Holding)}\t{dyn.Where(d => d.Type == CardType.Personality).Average(d => d.GoldCost + Math.Max(0, d.Force)):0.0}");
            }
            var self = MatchEngine.CreateCustomMatch(1, DeckArchetypeTests.PoolDecks(Pool).First().Deck, DeckArchetypeTests.PoolDecks(Pool).Last().Deck).GetView(0).Players[0];
            foreach (var c in CardCatalog.Cards.Values.Where(c => !c.ScenarioOnly && c.Type is CardType.Personality or CardType.Holding).DistinctBy(c => c.Id).OrderBy(c => c.Name, StringComparer.Ordinal))
            {
                var danger = decks.Select(d => (c.Type == CardType.Personality ? Math.Max(0, c.Force) : 0) + TrainingOpponent.AbilityDanger(d.Deck, self, c, c.Abilities ?? [])).ToArray();
                if (c.Type == CardType.Holding) lines.Add($"holding\t{c.Name}\t{decks.Average(d => TrainingOpponent.HoldingDanger(d.Deck, self, c)):0.0}\t{string.Join(" // ", (c.Abilities ?? []).Select(id => AbilityCatalog.All.GetValueOrDefault(id)?.Label))}");
                var unread = (c.Abilities ?? []).Where(id => AbilityCatalog.All.TryGetValue(id, out var a) && a.Timing is "Battle" or "BattleOrOpen" or "Open" or "Limited" or "Reaction" && EffectDescriptors.Of(id).Class == EffectClass.Unknown).ToArray();
                lines.Add($"card\t{c.Type}\t{c.Name}\t{c.GoldCost + Math.Max(0, c.Force)}\t{danger.Average():0.0}\t{danger.Min():0.0}\t{danger.Max():0.0}\t{string.Join(",", unread)}");
            }
            File.WriteAllLines(output, lines);
        }),
        ("danger-attacks (opt-in, set L5R_DANGER_ATTACKS=1): at every recorded step of a diagnosis game where an Attack is offered, hlDanger never aims it at a card the engine says survives", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_DANGER_ATTACKS") != "1") { Console.WriteLine("  SKIP: set L5R_DANGER_ATTACKS=1"); return; }
            int offers = 0, noKill = 0, made = 0, wastedBefore = 0, unknown = 0; var wasted = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.ForEach(HighlanderDecisions.GamesFrom(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, name =>
            {
                var game = HighlanderDecisions.Load(name, out var replay); DeckProfile? deck = null;
                for (var i = 0; i < replay.Commands.Length; i++)
                {
                    if (replay.Commands[i].PlayerId == 0 && game.Phase == Phase.Battle)
                    {
                        var v = game.GetView(0); var foes = v.Players.Single(p => p.Id == 1); var ids = foes.Home.Concat(foes.Army).Select(k => k.Id).ToHashSet();
                        foreach (var offer in game.QueryActions(0).Where(a => a.Enabled && a.Type == "useAbility" && a.Attack is not null && a.TargetIds?.Any(ids.Contains) == true && AbilityIntent.Of(a.Command?.AbilityId).IsAttack))
                        {
                            Interlocked.Increment(ref offers); deck ??= DeckProfile.Of(game.Sample(0, 0), 0);
                            if (offer.Attack!.DestroysTargets is null && offer.Attack.DestroysByGold is null) { Interlocked.Increment(ref unknown); continue; }
                            bool Dies(GameCommand c) => (offer.Attack!.DestroysByGold is { } g ? g.GetValueOrDefault(c.GoldAmount ?? 0) : offer.Attack.DestroysTargets)?.Contains(c.TargetId) == true;
                            GameCommand? Pick(params string[] rules)
                            {
                                var bot = BotContext.Contender(rules: [.. BotContext.TunedRules, .. rules]); bot.Profile = deck;
                                var pass = new ActionOption("pass", "Pass", true, null, new("pass", 0, v.Version));
                                return TrainingOpponent.Choose(v, [pass, offer], bot).Command is { Type: "useAbility" } c ? c : null;
                            }
                            if (!(offer.Attack.DestroysByGold?.Values.SelectMany(t => t) ?? offer.Attack.DestroysTargets!).Any(ids.Contains)) Interlocked.Increment(ref noKill);
                            if (Pick() is { } old && !Dies(old)) Interlocked.Increment(ref wastedBefore);
                            if (Pick("hlDanger") is not { } now) continue;
                            Interlocked.Increment(ref made); if (!Dies(now)) wasted.Add($"{name}@{i} {now.AbilityId}");
                            if (game.Clone().Execute(now) is { Accepted: false } no) wasted.Add($"REFUSED ({no.Error}; {now.GoldAmount} Gold from {now.SourceIds?.Length}; offered {offer.Command?.GoldAmount}, min {offer.Gold?.MinAmount}) {name}@{i} {now.AbilityId}");
                        }
                    }
                    if (!game.Execute(replay.Commands[i]).Accepted) break;
                }
            });
            Console.WriteLine($"  {offers} offers ({unknown} without a prediction), {noKill} where nothing dies; made {made}; aimed at a survivor: without the rule {wastedBefore}, with it {wasted.Count}");
            Check(wasted.IsEmpty, "an Attack at a survivor, or a refused one: " + wasted.FirstOrDefault());
            foreach (var g in wasted.GroupBy(w => w.Split(' ')[^1]).OrderByDescending(g => g.Count()).Take(12)) Console.WriteLine($"    {g.Count()} {g.Key} e.g. {g.First()}");
        }),
        ("danger-unseen (opt-in, set L5R_DANGER_UNSEEN=<file>): at each of Mendon's turns in the diagnosis games, the chance given to the opponent's face-down Province cards beside what they were", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_DANGER_UNSEEN") is not { Length: > 0 } output) { Console.WriteLine("  SKIP: set L5R_DANGER_UNSEEN"); return; }
            var lines = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.ForEach(HighlanderDecisions.GamesFrom(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, name =>
            {
                var game = HighlanderDecisions.Load(name, out var replay); var turn = -1;
                foreach (var c in replay.Commands)
                {
                    if (game.TurnNumber != turn && game.Phase == Phase.AttackDeclaration && game.GetView(0) is { ActivePlayerId: 0 } v)
                    {
                        turn = game.TurnNumber; var them = v.Players.Single(p => p.Id == 1); var (start, seen, people) = TrainingOpponent.SeenDynasty(them); var state = game.State;
                        var down = state.Cards.Values.Where(k => k.OwnerId == 1 && k.Zone == Zone.Province && !k.FaceUp).Select(k => CardCatalog.Cards[k.DefinitionId].Type == CardType.Personality).ToArray();
                        var left = down.Count(p => p) + state.Players[1].DynastyDeck.Count(id => CardCatalog.Cards[state.Cards[id].DefinitionId].Type == CardType.Personality);
                        lines.Add(string.Join("\t", name, turn, start, seen, people.Length, TrainingOpponent.UnseenPersonality(start, seen, people.Length).ToString("0.000"), down.Length, down.Count(p => p), left, start - seen));
                    }
                    if (!game.Execute(c).Accepted) break;
                }
            });
            File.WriteAllLines(output, lines.Order(StringComparer.Ordinal)); Console.WriteLine($"  {lines.Count} turns");
        }),
        ("danger-picks (opt-in, set L5R_DANGER_PICKS=<file>): the enemy card Mendon aimed a bow, a destroy or a send-home at in the diagnosis games, beside the pick with and without hlDanger; no search", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_DANGER_PICKS") is not { Length: > 0 } output) { Console.WriteLine("  SKIP: set L5R_DANGER_PICKS"); return; }
            var lines = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.ForEach(HighlanderDecisions.GamesFrom(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, name =>
            {
                var game = HighlanderDecisions.Load(name, out var replay); DeckProfile? deck = null;
                for (var i = 0; i < replay.Commands.Length; i++)
                {
                    var c = replay.Commands[i];
                    if (c.PlayerId == 0 && c.Type is "useAbility" or "playStrategy" && c.PlayerId == 0 && c.TargetId is { } his)
                    {
                        var v = game.GetView(0); var them = v.Players.Single(p => p.Id == 1); var foes = them.Home.Concat(them.Army).ToDictionary(k => k.Id);
                        var offer = game.QueryActions(0).FirstOrDefault(a => a.Enabled && a.Type == c.Type && a.Command?.CardId == c.CardId && a.Command?.AbilityId == c.AbilityId);
                        var open = offer?.TargetIds?.Where(foes.ContainsKey).ToArray() ?? [];
                        var ability = c.AbilityId; var intent = AbilityIntent.Of(ability);
                        if (offer is not null && open.Length > 1 && foes.ContainsKey(his) && ability is not null && (intent.Rank >= EffectRank.Bow || BattlePolicy.SendsHome(ability)))
                        {
                            deck ??= DeckProfile.Of(game.Sample(0, 0), 0);
                            string? Pick(params string[] rules)
                            {
                                var bot = BotContext.Contender(rules: [.. BotContext.TunedRules, .. rules]); bot.Profile = deck;
                                return TrainingOpponent.Choose(v, [offer with { Command = offer.Command! with { TargetId = null } }], bot).Command?.TargetId;
                            }
                            string Name(string? id) => id is not null && foes.TryGetValue(id, out var k) ? $"{k.Definition?.Name}/{k.Force}" : "-";
                            var before = Pick(); var after = Pick("hlDanger");
                            lines.Add(string.Join("\t", name, i, v.Phase, intent.Rank, intent.IsAttack, open.Length, ability, Name(his), Name(before), Name(after), before is null ? "-" : before == his ? "1" : "0", after is null ? "-" : after == his ? "1" : "0"));
                        }
                    }
                    if (!game.Execute(c).Accepted) break;
                }
            });
            File.WriteAllLines(output, lines.Order(StringComparer.Ordinal)); Console.WriteLine($"  {lines.Count} choices");
        })
    ];
}
