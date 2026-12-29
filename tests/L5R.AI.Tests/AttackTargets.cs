using System.Collections.Concurrent;
using System.Text.Json;
using L5R.Core;

// Issue #1698: which Provinces Mendon attacks in the diagnosis games (never the held-out fifth). One JSON line per maneuver step of his own attacks (Infantry, then Cavalry): every standing
// Province with its card and the defenders placed there, the units he could send and where he sent them; the last step of an attack also carries how each Province and unit ended. Opt-in; asks no bot.
//   L5R_ATTACK_TARGETS=<file.jsonl>  dotnet run -c Release --project tests/L5R.AI.Tests -- --filter attack-targets
//   L5R_ATTACK_ARMS=<spec>  (as L5R_HL_AGREE) also asks each arm the steps where he sent units and the Provinces differ in kind of card
internal static class AttackTargets
{
    private static readonly (string Label, Func<L5R.AI.BotContext> Make)[] Arms = Environment.GetEnvironmentVariable("L5R_ATTACK_ARMS") is { Length: > 0 } spec ? HighlanderDecisions.ArmsFrom(spec) : [];

    public static readonly (string, Action)[] Tests =
    [
        ("attack-targets: the Provinces Mendon attacks, with their cards and defenders (opt-in, set L5R_ATTACK_TARGETS; see AttackTargets.cs)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_ATTACK_TARGETS") is not { Length: > 0 } output) { Console.WriteLine("  SKIP: set L5R_ATTACK_TARGETS"); return; }
            var lines = new ConcurrentBag<string>();
            Parallel.ForEach(HighlanderDecisions.GamesFrom(), new ParallelOptions { MaxDegreeOfParallelism = 3 }, name => { foreach (var line in Of(name)) lines.Add(line); });
            File.WriteAllLines(output, lines.Order(StringComparer.Ordinal));
            Console.WriteLine($"  {lines.Count} maneuver steps");
        })
    ];

    private static IEnumerable<string> Of(string name)
    {
        var game = HighlanderDecisions.Load(name, out var replay); var steps = new List<Dictionary<string, object?>>(); var from = 0; var turn = -1;
        void Close()
        {
            if (from == steps.Count) return;
            var v = game.GetView(0); var me = v.Players.Single(p => p.Id == 0); var them = v.Players.Single(p => p.Id == 1);
            string[] Alive(PlayerView p) => [.. Units(p).Select(u => u.Id)];
            for (; from < steps.Count; from++)
            {
                steps[from]["razed"] = them.Provinces.Where(p => p.Destroyed).Select(p => p.Index).ToArray();
                steps[from]["mineAlive"] = Alive(me); steps[from]["theirsAlive"] = Alive(them);
            }
        }
        var planning = new Dictionary<string, (int Turn, L5R.AI.BotContext Bot, string Said)>();
        for (var i = 0; i < replay.Commands.Length; i++)
        {
            var c = replay.Commands[i];
            // the arm plans its attack where he declared his, as it would in play; the maneuver steps are asked of the same bot
            if (c is { PlayerId: 0, Type: "declareAttack" }) foreach (var (label, make) in Arms)
            {
                var at = game; var bot = make(); bot.Sampler = s => at.Sample(0, s);
                planning[label] = (game.TurnNumber, bot, HumanReplayCompare.Ask(game, 0, bot, roundTrip: false)?.Type ?? "none");
            }
            if (from < steps.Count && (game.TurnNumber != turn || game.Phase >= Phase.Dynasty)) Close();
            // the defence as it stood when the fighting began, on the attack's steps
            if (from < steps.Count && game.Phase is Phase.BattleSelection or Phase.Battle && !steps[^1].ContainsKey("final"))
            {
                var v = game.GetView(0); var me = v.Players.Single(p => p.Id == 0); var them = v.Players.Single(p => p.Id == 1);
                steps[^1]["final"] = new { mine = me.Army.Where(IsUnit).Select(u => Unit(me, u)).ToArray(), theirs = them.Army.Where(IsUnit).Select(u => Unit(them, u)).ToArray() };
            }
            if (c.PlayerId == 0 && c.Type is "attack" or "pass" or "passAllBattles" && c.PlayerId == 0 && game.ActivePlayerIndexIs0() && game.Phase is Phase.InfantryDeclaration or Phase.CavalryDeclaration
                && game.QueryActions(0).FirstOrDefault(a => a.Enabled && a.Type == "attack") is { } offer)
            {
                var v = game.GetView(0); var me = v.Players.Single(p => p.Id == 0); var them = v.Players.Single(p => p.Id == 1); turn = v.TurnNumber;
                steps.Add(new()
                {
                    ["game"] = name,
                    ["i"] = i,
                    ["turn"] = v.TurnNumber,
                    ["step"] = v.Phase.ToString(),
                    ["myProvinces"] = me.Provinces.Count(p => !p.Destroyed),
                    ["provinces"] = them.Provinces.Where(p => !p.Destroyed).Select(p => Prov(p)).ToArray(),
                    ["myRow"] = me.Provinces.Where(p => !p.Destroyed).Select(p => Prov(p)).ToArray(),
                    ["theirGold"] = them.Home.Append(them.Stronghold).Sum(h => h?.Definition?.GoldProduction ?? 0),
                    ["offered"] = Units(me).Where(u => offer.TargetIds is null || offer.TargetIds.Contains(u.Id)).Select(u => Unit(me, u)).ToArray(),
                    ["mine"] = Units(me).Select(u => Unit(me, u)).ToArray(),
                    ["theirs"] = Units(them).Select(u => Unit(them, u)).ToArray(),
                    ["myHonor"] = me.Honor,
                    ["theirHonor"] = them.Honor,
                    ["myHand"] = me.HandCount,
                    ["theirHand"] = them.HandCount,
                    ["sent"] = c.Type == "attack" ? c.Assignments ?? [] : []
                });
                var standing = them.Provinces.Where(p => !p.Destroyed).ToArray(); var shown = standing.Count(p => p.Card is { FaceUp: true, Definition.Type: CardType.Personality }); var asked = game;
                if (c.Assignments is { Count: > 0 } && standing.Length > 1 && (shown > 0 && shown < standing.Length || v.Phase == Phase.CavalryDeclaration)) foreach (var (label, make) in Arms)
                {
                    var planned = planning.TryGetValue(label, out var plan) && plan.Turn == v.TurnNumber; var bot = planned ? plan.Bot : make(); bot.Sampler = s => asked.Sample(0, s); steps[^1]["said " + label] = planned ? plan.Said : ""; var answer = HumanReplayCompare.Ask(game, 0, bot, roundTrip: false);
                    steps[^1]["arm " + label] = answer?.Type == "attack" ? answer.Assignments ?? [] : new Dictionary<string, int>();
                    steps[^1]["why " + label] = bot.PlanLog.Concat(bot.LookLog).ToArray(); // the search's values, for reading a miss
                }
            }
            if (!game.Execute(c).Accepted) break;
        }
        Close();
        foreach (var s in steps) { s["won"] = game.WinnerId == 0; yield return JsonSerializer.Serialize(s); }
    }

    private static bool ActivePlayerIndexIs0(this MatchEngine game) => game.GetView(0).ActivePlayerId == 0;
    private static bool IsUnit(CardView c) => c.Definition?.Type == CardType.Personality;
    private static CardView[] Units(PlayerView p) => [.. p.Home.Concat(p.Army).Where(IsUnit)];
    private static object Prov(ProvinceView p) => new
    {
        index = p.Index,
        strength = p.Strength,
        cards = (p.DynastySlots?.Select(s => s.Card) ?? [p.Card]).OfType<CardView>().Select(k => k.Definition is { } d && k.FaceUp
            ? new { kind = d.Type.ToString(), name = d.Name, force = d.Force, chi = d.Chi, cost = d.GoldCost, gold = d.GoldProduction, text = d.Abilities?.Length ?? 0 } : new { kind = "FaceDown", name = "", force = 0, chi = 0, cost = 0, gold = 0, text = 0 }).ToArray()
    };
    private static object Unit(PlayerView p, CardView u)
    {
        var all = p.Home.Concat(p.Army).ToArray(); var riders = all.Where(c => c.AttachedTo == u.Id && c.Definition?.Type == CardType.Follower);
        bool Horse(CardView c) => c.Definition?.Keywords?.Contains("Cavalry") == true || c.GrantedKeywords?.Any(k => k.Keyword == "Cavalry") == true;
        return new
        {
            id = u.Id,
            name = u.Definition!.Name,
            cost = u.Definition.GoldCost,
            bowed = u.Bowed,
            at = u.ProvinceIndex,
            cavalry = Horse(u) && riders.All(Horse),
            force = (u.Bowed ? 0 : Math.Max(0, u.Force)) + riders.Where(c => !c.Bowed).Sum(c => Math.Max(0, c.Force))
        };
    }
}
