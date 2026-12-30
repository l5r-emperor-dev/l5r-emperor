using System.Collections.Concurrent;
using System.Text.Json;
using L5R.Core;

// Issue #1695 (Highlander stage 6): Mendon's recorded attack declarations in the diagnosis games (never the held-out fifth), one JSON line each: what the board offered, whether he sent
// anyone, and what the attack brought. The thresholds of hlWhy are read from these. Opt-in; it replays every game and asks no bot.
//   L5R_ATTACK_RECORDS=<file.jsonl>  dotnet run -c Release --project tests/L5R.AI.Tests -- --filter attack-records
//   L5R_ATTACK_ARMS=<spec>  (as L5R_HL_AGREE) also asks each arm the same declaration, with a new memory, and prints how often it attacks where he does
//   L5R_ATTACK_SEAT=1  the bot's seat in those games instead of his: "Mendon" in the printed line is then the bot that played (issue #1770: where a counter-attack threatens most)
internal static class AttackRecords
{
    private static readonly (string Label, Func<L5R.AI.BotContext> Make)[] Arms = Environment.GetEnvironmentVariable("L5R_ATTACK_ARMS") is { Length: > 0 } spec ? HighlanderDecisions.ArmsFrom(spec) : [];

    private static readonly int Seat = Environment.GetEnvironmentVariable("L5R_ATTACK_SEAT") == "1" ? 1 : 0;

    public static readonly (string, Action)[] Tests =
    [
        ("attack-records: Mendon's attack declarations with the board they were made on (opt-in, set L5R_ATTACK_RECORDS; see AttackRecords.cs)", () =>
        {
            if (Environment.GetEnvironmentVariable("L5R_ATTACK_RECORDS") is not { Length: > 0 } output) { Console.WriteLine("  SKIP: set L5R_ATTACK_RECORDS"); return; }
            var lines = new ConcurrentBag<string>();
            Parallel.ForEach(HighlanderDecisions.GamesFrom(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, name => { foreach (var line in Of(name)) lines.Add(line); });
            File.WriteAllLines(output, lines.Order(StringComparer.Ordinal));
            Console.WriteLine($"  {lines.Count} attack declarations");
            var rows = lines.Select(l => JsonDocument.Parse(l).RootElement).Where(r => r.GetProperty("myForces").GetArrayLength() > 0).ToArray();
            foreach (var (label, _) in Arms)
            {
                bool His(JsonElement r) => r.GetProperty("sent").GetInt32() > 0; bool Its(JsonElement r) => r.GetProperty("arm " + label).GetBoolean();
                Console.WriteLine($"  {label,-10} agrees {rows.Count(r => His(r) == Its(r))} of {rows.Length}; attacks {rows.Count(Its)}, Mendon {rows.Count(His)}; attacks where he does not {rows.Count(r => Its(r) && !His(r))}, not where he does {rows.Count(r => !Its(r) && His(r))}");
            }
        })
    ];

    private static IEnumerable<string> Of(string name)
    {
        var game = HighlanderDecisions.Load(name, out var replay); var found = new List<Dictionary<string, object?>>(); Dictionary<string, object?>? open = null; var openTurn = -1;
        void Close()
        {
            if (open is null) return;
            var v = game.GetView(Seat); var a = v.Players.Single(p => p.Id == Seat); var b = v.Players.Single(p => p.Id != Seat);
            open["took"] = (int)open["theirProvinces"]! - b.Provinces.Count(p => !p.Destroyed);
            open["lostUnits"] = (int)open["myUnits"]! - Units(a).Length; open["killedUnits"] = (int)open["theirUnits"]! - Units(b).Length;
            found.Add(open); open = null;
        }
        for (var i = 0; i < replay.Commands.Length; i++)
        {
            var c = replay.Commands[i];
            if (open is not null && (game.TurnNumber != openTurn || game.Phase >= Phase.Dynasty)) Close();
            if (c.PlayerId == Seat && game.Phase == Phase.AttackDeclaration && game.QueryActions(Seat).Any(x => x.Enabled && x.Type == "declareAttack") && c.Type is "declareAttack" or "pass" && game.Phase == Phase.AttackDeclaration)
            {
                var v = game.GetView(Seat); var me = v.Players.Single(p => p.Id == Seat); var them = v.Players.Single(p => p.Id != Seat);
                var mine = Units(me).Where(u => !u.Bowed && !u.MayNotAttack).Select(u => Force(me, u)).Where(f => f > 0).OrderDescending().ToArray();
                var theirs = Units(them).Where(u => !u.Bowed).Select(u => Force(them, u)).OrderDescending().ToArray();
                openTurn = v.TurnNumber; var asked = game;
                open = new()
                {
                    ["game"] = name,
                    ["i"] = i,
                    ["turn"] = v.TurnNumber,
                    ["declared"] = c.Type == "declareAttack",
                    ["sent"] = 0,
                    ["at"] = 0,
                    ["infantryStep"] = 0,
                    ["myHonor"] = me.Honor,
                    ["theirHonor"] = them.Honor,
                    ["myProvinces"] = me.Provinces.Count(p => !p.Destroyed),
                    ["theirProvinces"] = them.Provinces.Count(p => !p.Destroyed),
                    ["myForces"] = mine,
                    ["theirForces"] = theirs,
                    ["myUnits"] = Units(me).Length,
                    ["theirUnits"] = Units(them).Length,
                    ["theirAll"] = Units(them).Sum(u => Force(them, u, true)),
                    ["myHand"] = me.HandCount,
                    ["theirHand"] = them.HandCount,
                    ["strengths"] = them.Provinces.Where(p => !p.Destroyed).Select(p => p.Strength).Order().ToArray(),
                    ["myStrengths"] = me.Provinces.Where(p => !p.Destroyed).Select(p => p.Strength).Order().ToArray(),
                    ["myFaceUp"] = me.Provinces.Count(p => !p.Destroyed && p.Card?.Definition?.Type == CardType.Personality),
                    ["theirFaceUp"] = them.Provinces.Count(p => !p.Destroyed && p.Card?.Definition?.Type == CardType.Personality)
                };
                if (mine.Length > 0) foreach (var (label, make) in Arms)
                {
                    var bot = make(); bot.Sampler = s => asked.Sample(Seat, s);
                    open["arm " + label] = HumanReplayCompare.Ask(game, Seat, bot, roundTrip: false)?.Type == "declareAttack";
                    open["plan " + label] = bot.PlanLog.LastOrDefault() ?? "";
                }
            }
            if (open is not null && c is { PlayerId: var by, Type: "attack", Assignments: { Count: > 0 } sent } && by == Seat)
            {
                open["sent"] = (int)open["sent"]! + sent.Count; open["at"] = Math.Max((int)open["at"]!, sent.Values.Distinct().Count());
                if (game.Phase == Phase.InfantryDeclaration) open["infantryStep"] = sent.Count;
            }
            if (!game.Execute(c).Accepted) break;
        }
        Close();
        foreach (var r in found) { r["won"] = game.WinnerId == Seat; yield return JsonSerializer.Serialize(r); }
    }

    private static CardView[] Units(PlayerView p) => [.. p.Home.Concat(p.Army).Where(c => c.Definition?.Type == CardType.Personality)];
    private static int Force(PlayerView p, CardView unit, bool bowed = false) => p.Home.Concat(p.Army).Where(c => (c.Id == unit.Id || c.AttachedTo == unit.Id)
        && (bowed || !c.Bowed) && c.Definition?.Type is CardType.Personality or CardType.Follower && (c.Id == unit.Id || c.AttachedTo == unit.Id)).Sum(c => Math.Max(0, c.Force));
}
